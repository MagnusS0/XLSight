using System.Text;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Markdown;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Tables;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

/// <summary>
/// Reads the main document part event by event and drives the Markdown writer. The reader never
/// recurses: all nesting is in a table of one mode for each open element, so a conversion can
/// return to its caller after any event.
/// </summary>
/// <remarks>
/// <para>
/// The mode of an element decides how its children are read. An element that the current slice does
/// not render (lists, notes and drawings are later slices) gets the skip mode,
/// and the OOXML reader hides its whole subtree.
/// </para>
/// <para>
/// Tables are read by role. A table, a row and a cell have a role that does not depend on their mode, because a content control or a
/// custom XML element around a row or a cell has the mode of its parent. The reader reports each table, row and cell to the
/// <see cref="TableWriter"/>, which decides how the table is written (MD-TBL-01 to MD-TBL-09). The paragraphs of a cell go to the
/// table writer, and the paragraphs of the body, and of an unwrapped layout table, go to the block writer. The properties of a row
/// and of a cell come first in their elements, so the reader makes a cell ready when its first block arrives.
/// </para>
/// <para>
/// The reader resolves the paragraph style and the run properties lazily, when the first run
/// content arrives, because <c>w:pPr</c> and <c>w:rPr</c> come before the content. A <c>w:pStyle</c> that
/// follows the first run of its paragraph does not apply to that paragraph.
/// </para>
/// <para>
/// The reader shows the accepted view of tracked changes (MD-SPC-04), content controls (MD-SPC-02,
/// MD-SPC-03), fields (MD-SPC-05, MD-SPC-07), links (MD-LNK-01 to MD-LNK-07) and bookmark anchors. Every piece of run content
/// reaches the paragraph buffer through <see cref="Accepts"/>, which is the one place that decides whether text is
/// shown. The code that belongs to one feature is in <c>BodyReader.Paragraphs.cs</c>
/// (paragraph ends and merged paragraphs) and <c>BodyReader.Inline.cs</c> (fields, links, controls and anchors).
/// </para>
/// </remarks>
internal sealed partial class BodyReader : IDisposable
{
    private const RunToggles EmphasisMask = RunToggles.Bold | RunToggles.Italic | RunToggles.Strike;

    // The most stories that can be open at once, not counting the body. The body is story 0 and the stories above it are 1 to
    // MaxStoryDepth, so the tables that a story selects (marker slots, recorder scratch) have MaxStoryDepth + 1 entries.
    private const int MaxStoryDepth = 8;

    // Bits of the per-depth flags: what an element must undo when it ends.
    private const byte FlagPlaceholder = 1;
    private const byte FlagCheckbox = 2;
    private const byte FlagLink = 8;
    private const byte FlagContainer = 16;

    // FlagRowDeleted (32) and FlagRowWrapped (64) are in BodyReader.Tables.cs.
    private const byte FlagStory = 128;

    private OoxmlReader _reader = null!;
    private readonly StyleTable _styles;
    private RelationshipTable _relationships = null!;
    private readonly MarkdownBlockWriter _writer;
    private readonly InlineBuffer _buffer;
    private readonly TextCleaner _cleaner;

    // The recorder of the conversion. A probe of a notes part reports nothing, so _recorder is null while the probe runs.
    private readonly DeviationRecorder? _outputRecorder;
    private DeviationRecorder? _recorder;
    private readonly Mode[] _modes = new Mode[OoxmlReader.MaxElementDepth + 1];

    // For a content control: the mode that its content has, which is the mode of the control's parent.
    private readonly Mode[] _contentModes = new Mode[OoxmlReader.MaxElementDepth + 1];

    private readonly byte[] _depthFlags = new byte[OoxmlReader.MaxElementDepth + 1];
    private readonly int[] _fieldIndexes = new int[OoxmlReader.MaxElementDepth + 1];

    private readonly ListNumbering _numbering;

    // The state of the current paragraph and run. A story frame saves and restores these two values (ParagraphContext.cs).
    private ParagraphContext _para;
    private RunContext _run;

    // The marker of a list item or of a numbered heading, for each story depth. A slot is created on first use,
    // because the numbering code reuses one marker for every paragraph (see ListNumbering.Resolve).
    private ListItemMarker?[]? _markers;

    // The story that is read: 0 is the body. A story selects the marker slot. A later slice reads other stories.
    private const int BodyStory = 0;

    // Recorder state for the current paragraph. This field and the other recorder scratch fields point into the set of the current story (RecorderScratch.cs).
    private TextInsertions? _insertions;

    // The number of open ruby base elements.
    private int _rubyBaseDepth;

    // The document has a code style, so a w:tab leaves a mark that a code block turns into a TAB (MD-BLK-12). Prose ignores the mark.
    private readonly bool _trackTabs;
    private bool _tabPending;

    /// <summary>Creates a body reader.</summary>
    public BodyReader(
        StyleTable styles,
        ListNumbering numbering,
        MarkdownBlockWriter writer,
        InlineBuffer buffer,
        TextCleaner cleaner,
        DocxLimits limits,
        DeviationRecorder? recorder,
        NoteTable? notes = null,
        DrawingPartSource? drawingParts = null)
    {
        _drawingParts = drawingParts;
        _styles = styles;
        _trackTabs = styles.HasCodeStyle;
        _numbering = numbering;
        _writer = writer;
        _buffer = buffer;
        _cleaner = cleaner;
        _outputRecorder = recorder;
        _recorder = recorder;
        _notes = notes;
        _maxLinkTargets = limits.MaxLinkTargets;
        _para.Reset();
        _run.Reset();
        _tables =new TableWriter(writer, limits, recorder);
        _destination = System.Buffers.ArrayPool<byte>.Shared.Rent(InlineBuffer.MaxDestinationBytes);
        if (recorder is not null)
        {
            _chainFeatures = [];
            _scratches = new RecorderScratch?[MaxStoryDepth + 1];
            UseScratch(BodyStory);
        }
    }

    // Whether the reader has met a w:body element.
    private bool _bodySeen;

    /// <summary>Binds the reader to the main document part. See <see cref="Bind(OoxmlReader, RelationshipTable, StoryRoot, bool)"/>.</summary>
    /// <param name="reader">The OOXML reader of the part. Its owner has already pointed it at the part.</param>
    /// <param name="relationships">The relationships of the part.</param>
    public void Bind(OoxmlReader reader, RelationshipTable relationships) => Bind(reader, relationships, StoryRoot.Document, probe: false);

    /// <summary>
    /// Binds the reader to a part: it reads the part from its first event, and the relationships of the part give the targets
    /// of its links. The styles, the numbering counters, the output and the buffers stay. The state that belongs to one part is
    /// reset, so a bound reader behaves like a new reader over the same part. Bind only after the reader has read the end of the
    /// previous part, which writes the held paragraphs, or after a probe that <see cref="AbandonProbe"/> ended.
    /// </summary>
    /// <param name="reader">The OOXML reader of the part. Its owner has already pointed it at the part.</param>
    /// <param name="relationships">The relationships of the part.</param>
    /// <param name="root">The kind of part. A notes part has the root element <c>w:footnotes</c> or <c>w:endnotes</c>.</param>
    /// <param name="probe">
    /// <see langword="true"/> to find out which notes have visible content: the reader writes no output, steps no counter, reports nothing
    /// to the recorder and adds a record to the note table for each note that shows something. Only a notes part can be probed.
    /// </param>
    public void Bind(OoxmlReader reader, RelationshipTable relationships, StoryRoot root, bool probe)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(relationships);
        if (probe && (root == StoryRoot.Document || _notes is null))
        {
            throw new InvalidOperationException("Only a notes part can be probed, and the reader needs a note table for it.");
        }

        _reader = reader;
        _relationships = relationships;
        _root = root;
        _probe = probe;
        _probePass = probe;
        _recorder = probe ? null : _outputRecorder;
        _probeContent = false;
        _noteRole = NoteRole.None;
        _noteOrdinal = 0;
        _buffer.Clear();
        Ended = false;
        _bodySeen = false;
        _heldParagraphs = false;
        _mergesEarlierParagraphs = false;
        _pendingAnchors.Clear();
        _pendingCheckbox = -1;
        _controlTop = 0;
        _rowTop = 0;
        _cellPending = false;
        _cellCovered = false;
        _checkboxDepth = 0;
        _placeholderDepth = 0;
        _rubyBaseDepth = 0;
        _wrappedRows = 0;
        _deletedRows = 0;
        _drawing = DrawingState.Closed;
        _mathDepth = -1;
        _mathFallback = false;
        _mathDisplay = false;
        _mathBlockLevel = false;
        _fieldLinkOpen = false;
        _fields.Reset();
        _para.Reset();
        _run.Reset();
        ResetStories();
    }

    /// <summary>
    /// Ends a probe that a limit error stopped. The note that was open has an unfinished classification, so it counts as having content:
    /// its record exists, and pass 2 meets the same limit at the same place.
    /// </summary>
    public void AbandonProbe()
    {
        if (_noteRole == NoteRole.Classify)
        {
            AddProbedNote();
        }

        // A story that was open leaves a stash and open frames behind. The next Bind resets the frames.
        DisposeStashes();
    }

    /// <summary>Gets a value indicating whether the output gate refused a unit, so reading stopped.</summary>
    public bool Stopped { get; private set; }

    /// <summary>Gets a value indicating whether the part has no more events.</summary>
    public bool Ended { get; private set; }

    /// <summary>Handles the next event of the part.</summary>
    /// <exception cref="DocSightException">The part is damaged or exceeds a limit.</exception>
    public void Step()
    {
        if (!_reader.Read())
        {
            if (!Ended && !Stopped)
            {
                FlushHeldParagraphs();
            }

            Ended = true;
            return;
        }

        if (Stopped)
        {
            return;
        }

        switch (_reader.Kind)
        {
            case OoxmlEventKind.Start:
                OnStart();
                break;
            case OoxmlEventKind.End:
                OnEnd();
                break;
            case OoxmlEventKind.Text:
                OnText();
                break;
        }

        if (!_probe)
        {
            Stopped |= _tables.Stopped;
        }
    }

    /// <summary>Returns the pooled arrays.</summary>
    public void Dispose()
    {
        _tables.Dispose();
        _fields.Dispose();
        _linkTargets?.Dispose();
        _linkTargets = null;
        DisposeStashes();
        _chart?.Dispose();
        _math?.Dispose();
        _mathText?.Dispose();
        if (_drawingText is not null)
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(_drawingText);
            _drawingText = null;
        }

        byte[] destination = _destination;
        _destination = [];
        if (destination.Length > 0)
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(destination);
        }
    }

    private void OnStart()
    {
        int depth = _reader.Depth;
        Mode parent = depth == 0 ? Mode.Top : _modes[depth - 1];
        Mode mode = Mode.Skip;
        _depthFlags[depth] = 0;
        _roles[depth] = 0;
        if (parent == Mode.Drawing)
        {
            mode = ClassifyDrawingChild(depth);
        }
        else if (parent == Mode.Math)
        {
            mode = ClassifyMathChild();
        }
        else if (parent != Mode.Skip)
        {
            if (_reader.Namespace == NsClass.W)
            {
                mode = Classify(parent, _reader.LocalName, depth);
            }
            else if (_reader.Namespace == NsClass.W14)
            {
                mode = ClassifyW14(parent, _reader.LocalName);
            }
            else if (_reader.Namespace == NsClass.M)
            {
                mode = ClassifyMath(parent, _reader.LocalName, depth);
            }
        }

        _modes[depth] = mode;
        EnterMode(mode, parent, depth);
    }

    // Starts what an element of the given mode needs: a paragraph, a run, a table, a field.
    private void EnterMode(Mode mode, Mode parent, int depth)
    {
        switch (mode)
        {
            case Mode.Skip:
                _reader.SkipChildren();
                break;
            case Mode.Paragraph:
                BeginParagraph();
                break;
            case Mode.Run:
                _run.Begin();
                break;
            case Mode.Text or Mode.InstrText:
                _cleaner.Reset();
                break;
            case Mode.Hyperlink:
                BeginHyperlink(depth);
                break;
            case Mode.SimpleField:
                BeginSimpleField(depth);
                break;
            case Mode.FieldChar:
                ApplyFieldChar();
                break;
            case Mode.Control:
                _controls[_controlTop++] = default;
                break;
            case Mode.CheckBox:
                _legacyChecked = -1;
                _legacyDefault = false;
                break;
            case Mode.Grid:
                _gridColumns = 0;
                break;
            case Mode.Inline when parent == Mode.Ruby:
                _rubyBaseDepth++;
                break;
        }

        BeginRole(depth);
    }

    private void OnEnd()
    {
        int depth = _reader.Depth;
        byte flags = _depthFlags[depth];
        if ((flags & FlagStory) != 0)
        {
            // The end of a story does its own held flush and anchor clearing, in the order that the story needs.
            LeaveStory(depth);
            return;
        }

        if (flags != 0)
        {
            EndFlaggedElement(flags);
        }

        EndRole(depth, flags);

        switch (_modes[depth])
        {
            case Mode.Paragraph:
                FinishParagraph();
                break;
            case Mode.Note:
                EndNote();
                break;
            case Mode.Grid:
                Tables?.SetGrid(_gridColumns);
                break;
            case Mode.SimpleField:
                EndSimpleField(depth);
                break;
            case Mode.Control:
                _controlTop--;
                break;
            case Mode.CheckBox:
                EmitLegacyCheckbox();
                break;
            case Mode.Drawing when depth == _drawing.RootDepth:
                EndDrawing();
                break;
            case Mode.Math or Mode.MathText:
                EndMathElement(depth);
                break;
            case Mode.Inline when depth > 0 && _modes[depth - 1] == Mode.Ruby:
                _rubyBaseDepth--;
                break;
        }

        if (_heldParagraphs && depth < _heldDepth)
        {
            // The container of the held paragraph ends, so no paragraph follows it in its container.
            FlushHeldParagraphs();
        }

        if ((flags & FlagContainer) != 0)
        {
            _pendingAnchors.Clear();
        }
    }

    private void OnText()
    {
        if (_reader.Depth == 0)
        {
            return;
        }

        Mode parent = _modes[_reader.Depth - 1];
        if (parent == Mode.InstrText)
        {
            _fields.AppendInstruction(_cleaner.Clean(_reader.Text, _reader.IsCData));
        }
        else if (parent == Mode.MathText)
        {
            OnMathText();
        }
        else if (parent == Mode.Text)
        {
            ReadOnlySpan<byte> cleaned = _cleaner.Clean(_reader.Text, _reader.IsCData);
            if (Accepts(cleaned))
            {
                AppendVisible(cleaned);
            }
        }
    }

    // Decides the mode of a start element from its parent's mode, and applies the element's own effect when it has one.
    private Mode Classify(Mode parent, ReadOnlySpan<byte> local, int depth)
    {
        switch (parent)
        {
            case Mode.Top or Mode.Root or Mode.NotesRoot or Mode.Note or Mode.Blocks or Mode.Table or Mode.Row or Mode.RowProperties:
                return ClassifyStructure(parent, local, depth);
            case Mode.Grid:
                if (Is(local, "gridCol"u8))
                {
                    _gridColumns++;
                }

                return Mode.Skip;
            case Mode.CellProperties:
                ApplyCellProperty(local);
                return Mode.Skip;
            case Mode.NumberingProperties:
                ReadNumberingProperty(local);
                return Mode.Skip;
            case Mode.Paragraph or Mode.Inline or Mode.Hyperlink or Mode.SimpleField:
                return parent == Mode.Paragraph && Is(local, "pPr"u8) ? Mode.ParagraphProperties : ClassifyInline(local, depth);
            case Mode.Run:
                return ClassifyRunChild(local);
            case Mode.Ruby:
                return Is(local, "rubyBase"u8) ? Mode.Inline : Mode.Skip;
            case Mode.RunProperties:
                ApplyRunProperty(local);
                return Mode.Skip;
            case Mode.ParagraphProperties or Mode.ParagraphMarkProperties:
                return ClassifyParagraphProperty(parent, local);
            case Mode.Control:
                return ClassifyControl(local, depth);
            case Mode.ControlProperties:
                if (Is(local, "showingPlcHdr"u8))
                {
                    _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> shows);
                    _controls[_controlTop - 1].Placeholder = OoxmlValues.IsOn(shows);
                }

                return Mode.Skip;
            case Mode.FieldChar:
                return Is(local, "ffData"u8) ? Mode.FormField : Mode.Skip;
            case Mode.FormField:
                return Is(local, "checkBox"u8) ? Mode.CheckBox : Mode.Skip;
            case Mode.CheckBox:
                ApplyLegacyCheckboxProperty(local);
                return Mode.Skip;
            default:
                return Mode.Skip;
        }
    }

    // The block structure: the document, the body, tables, rows and cells.
    private Mode ClassifyStructure(Mode parent, ReadOnlySpan<byte> local, int depth)
    {
        switch (parent)
        {
            case Mode.Top:
                return ClassifyRoot(local);
            case Mode.NotesRoot:
                return ClassifyNote(local, depth);
            case Mode.Root:
                // The schema allows one body. A document with more reads the first and skips the others (MD-DOC-09).
                if (!Is(local, "body"u8) || _bodySeen)
                {
                    return Mode.Skip;
                }

                _bodySeen = true;
                _depthFlags[depth] |= FlagContainer;
                return Mode.Blocks;
            case Mode.Blocks or Mode.Note:
                return ClassifyBlockChild(local, depth);
            case Mode.Table:
                return ClassifyTableChild(local, depth);
            case Mode.Row:
                return ClassifyRowChild(local, depth);
            default:
                ApplyRowProperty(local);
                return Mode.Skip;
        }
    }

    // A child of the body or of a cell.
    private Mode ClassifyBlockChild(ReadOnlySpan<byte> local, int depth)
    {
        if (Is(local, "p"u8))
        {
            return CellContentSkipped() ? Mode.Skip : Mode.Paragraph;
        }

        if (Is(local, "tbl"u8))
        {
            if (CellContentSkipped())
            {
                return Mode.Skip;
            }

            _roles[depth] = RoleTable;
            return Mode.Table;
        }

        if (Is(local, "tcPr"u8) && depth > 0 && _roles[depth - 1] == RoleCell)
        {
            return Mode.CellProperties;
        }

        return Wrapper(local, Mode.Blocks, depth, allowTracked: true);
    }

    private Mode ClassifyParagraphProperty(Mode parent, ReadOnlySpan<byte> local)
    {
        if (parent == Mode.ParagraphMarkProperties)
        {
            // Only a tracked deletion of the paragraph mark counts. A moved, inserted or changed mark does not (MD-SPC-04).
            if (Is(local, "del"u8))
            {
                _para.MarkDeleted = true;
            }

            return Mode.Skip;
        }

        if (Is(local, "rPr"u8))
        {
            return Mode.ParagraphMarkProperties;
        }

        if (Is(local, "numPr"u8))
        {
            return Mode.NumberingProperties;
        }

        ApplyParagraphProperty(local);
        return Mode.Skip;
    }

    private Mode ClassifyControl(ReadOnlySpan<byte> local, int depth)
    {
        if (Is(local, "sdtPr"u8))
        {
            return Mode.ControlProperties;
        }

        return Is(local, "sdtContent"u8) ? StartControlContent(depth) : Mode.Skip;
    }

    // The elements of the Word 2010 namespace that a content control uses for a check box.
    private Mode ClassifyW14(Mode parent, ReadOnlySpan<byte> local)
    {
        if (parent == Mode.ControlProperties && Is(local, "checkbox"u8))
        {
            _controls[_controlTop - 1].HasCheckbox = true;
            return Mode.Checkbox14;
        }

        if (parent == Mode.Checkbox14 && Is(local, "checked"u8))
        {
            if (!_reader.TryGetAttribute(NsClass.W14, "val"u8, out ReadOnlySpan<byte> value))
            {
                _reader.TryGetWordAttribute("val"u8, out value);
            }

            _controls[_controlTop - 1].Checked = OoxmlValues.IsOn(value);
        }
        else if (parent == Mode.Checkbox14 && (Is(local, "checkedState"u8) || Is(local, "uncheckedState"u8)))
        {
            // A state without a usable w14:val keeps the default symbol of its state.
            int glyph = _reader.TryGetAttribute(NsClass.W14, "val"u8, out ReadOnlySpan<byte> code)
                && int.TryParse(code, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out int parsed)
                && parsed > 0
                ? parsed
                : 0;
            if (Is(local, "checkedState"u8))
            {
                _controls[_controlTop - 1].CheckedGlyph = glyph;
            }
            else
            {
                _controls[_controlTop - 1].UncheckedGlyph = glyph;
            }
        }

        return Mode.Skip;
    }

    private Mode ClassifyInline(ReadOnlySpan<byte> local, int depth)
    {
        if (Is(local, "r"u8))
        {
            return Mode.Run;
        }

        if (Is(local, "hyperlink"u8))
        {
            return Mode.Hyperlink;
        }

        if (Is(local, "fldSimple"u8))
        {
            return Mode.SimpleField;
        }

        if (Is(local, "smartTag"u8) || Is(local, "bdo"u8) || Is(local, "dir"u8))
        {
            return Mode.Inline;
        }

        if (Is(local, "bookmarkStart"u8))
        {
            AddAnchor(inParagraph: true);
            return Mode.Skip;
        }

        return Wrapper(local, Mode.Inline, depth, allowTracked: true);
    }

    // The elements that pass their content through to the mode of their parent. A tracked insertion is
    // kept, and a tracked deletion is skipped (MD-SPC-04). Other markup does nothing.
    private Mode Wrapper(ReadOnlySpan<byte> local, Mode transparentMode, int depth, bool allowTracked)
    {
        if (Is(local, "sdt"u8))
        {
            _contentModes[depth] = transparentMode;
            return Mode.Control;
        }

        if (Is(local, "customXml"u8) || (allowTracked && (Is(local, "ins"u8) || Is(local, "moveTo"u8))))
        {
            return transparentMode;
        }

        if (Is(local, "bookmarkStart"u8))
        {
            AddAnchor(inParagraph: false);
        }

        return Mode.Skip;
    }

    private Mode ClassifyRunChild(ReadOnlySpan<byte> local)
    {
        switch (local.Length)
        {
            case 1 when local[0] == (byte)'t':
                return Mode.Text;
            case 2 when Is(local, "br"u8):
                ApplyBreak();
                return Mode.Skip;
            case 2 when Is(local, "cr"u8):
                AppendBreak();
                return Mode.Skip;
            case 3 when Is(local, "tab"u8):
            case 4 when Is(local, "ptab"u8):
                _tabPending = _trackTabs;
                EmitRunText(" "u8);
                _tabPending = false;
                return Mode.Skip;
            case 3 when Is(local, "sym"u8):
                ApplySymbol();
                return Mode.Skip;
            case 4 when Is(local, "ruby"u8):
                return Mode.Ruby;
            case 3 when Is(local, "rPr"u8):
                return Mode.RunProperties;
            case 7 when Is(local, "fldChar"u8):
                return Mode.FieldChar;
            case 9 when Is(local, "instrText"u8):
                return Mode.InstrText;
            case 13 when Is(local, "noBreakHyphen"u8):
                ApplyNoBreakHyphen();
                return Mode.Skip;
            case 7 when Is(local, "drawing"u8):
            case 4 when Is(local, "pict"u8):
            case 6 when Is(local, "object"u8):
                _sawTextBox &= ~(1 << _storyTop);
                BeginDrawing();
                return Mode.Drawing;
            default:
                if (Is(local, "footnoteReference"u8))
                {
                    ApplyNoteReference(endnote: false);
                }
                else if (Is(local, "endnoteReference"u8))
                {
                    ApplyNoteReference(endnote: true);
                }

                return Mode.Skip;
        }
    }

    // A drawing is read down to the text boxes in it. Every element that the reader reports is a step on the way (DrawingML shapes and
    // groups, VML shapes and text boxes), and a text box content element starts a story. A few elements say what the drawing is: the
    // alt text, the picture, a chart, an object (BodyReader.Drawings.cs). The drawing writes when it ends.
    private Mode ClassifyDrawingChild(int depth)
    {
        if (_reader.Namespace == NsClass.W && Is(_reader.LocalName, "txbxContent"u8))
        {
            // Mark the drawing, so that a picture that sits beside a text box can be left out of the output (MD-SPC-11).
            _sawTextBox |= 1 << _storyTop;
            return EnterStory();
        }

        if (_drawing.RootDepth >= 0 && !SawTextBox)
        {
            ReadDrawingElement();
        }

        return Mode.Drawing;
    }

    private void ApplyRunProperty(ReadOnlySpan<byte> local)
    {
        _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> value);
        if (Is(local, "b"u8))
        {
            _run.Direct = _run.Direct.With(RunToggles.Bold, OoxmlValues.IsOn(value));
        }
        else if (Is(local, "i"u8))
        {
            _run.Direct = _run.Direct.With(RunToggles.Italic, OoxmlValues.IsOn(value));
        }
        else if (Is(local, "strike"u8) || Is(local, "dstrike"u8))
        {
            _run.Direct = _run.Direct.WithStrike(OoxmlValues.IsOn(value));
        }
        else if (Is(local, "vanish"u8))
        {
            _run.Direct = _run.Direct.With(RunToggles.Vanish, OoxmlValues.IsOn(value));
        }
        else if (Is(local, "rStyle"u8))
        {
            _run.CharacterStyle = _styles.TryFind(value, out int index) ? index : -1;
        }
    }

    private void ApplyParagraphProperty(ReadOnlySpan<byte> local)
    {
        if (Is(local, "pStyle"u8))
        {
            _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> value);
            _para.Style = _styles.TryFind(value, out int index) ? index : -1;
        }
        else if (Is(local, "outlineLvl"u8))
        {
            _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> value);
            _para.DirectOutlineLevel = OoxmlValues.TryParseOutlineAsHeadingLevel(value, out int level) ? level : -1;
        }
    }

    private void ApplyBreak()
    {
        _reader.TryGetWordAttribute("type"u8, out ReadOnlySpan<byte> type);
        if (type.IsEmpty || type.SequenceEqual("textWrapping"u8))
        {
            AppendBreak();
        }
        else if (type.SequenceEqual("page"u8) || type.SequenceEqual("column"u8))
        {
            // A page or column break is layout. It only keeps the words on both sides apart (MD-BLK-09).
            if (Accepts(default) && _buffer.TextLength > 0 && !IsAsciiWhiteSpace(_buffer.Text[^1]))
            {
                AppendVisible(" "u8);
            }
        }
    }

    private void ApplySymbol()
    {
        _reader.TryGetWordAttribute("font"u8, out ReadOnlySpan<byte> font);
        _reader.TryGetWordAttribute("char"u8, out ReadOnlySpan<byte> code);
        if (!SymbolMap.TryMap(font, code, out Rune rune))
        {
            return;
        }

        Span<byte> utf8 = stackalloc byte[4];
        ReadOnlySpan<byte> text = utf8[..rune.EncodeToUtf8(utf8)];
        if (!Accepts(text))
        {
            return;
        }

        if (_recorder is not null)
        {
            // A letter or digit fuses with the words around it, so it is reported with them. Other symbols are reported alone.
            if (Rune.IsLetterOrDigit(rune))
            {
                _insertions!.Add(_buffer.TextLength, text.Length, "MD-INL-08");
            }
            else
            {
                _recorder.Added("MD-INL-08", text);
            }
        }

        AppendVisible(text, addedByDocSight: true);
    }

    private void ApplyNoBreakHyphen()
    {
        if (!Accepts(default))
        {
            return;
        }

        _insertions?.Add(_buffer.TextLength, 1, "MD-INL-06");
        AppendVisible("-"u8, addedByDocSight: true);
    }

    private void EnsureParagraph()
    {
        if (_para.Resolved)
        {
            return;
        }

        _para.Resolved = true;
        _para.Base = _styles.ParagraphBase(_para.Style);
        _para.HeadingLevel = _styles.HeadingLevel(_para.Style, _para.DirectOutlineLevel);
        ResolveNumbering();
    }

    private void EnsureRun()
    {
        if (_run.Resolved)
        {
            return;
        }

        EnsureParagraph();
        _run.Resolved = true;
        _run.Value = _styles.ResolveRun(_para.Base, _run.CharacterStyle, in _run.Direct);
    }

    // Tests whether content of the current run is shown, and reports the reason when it is not. The report text is the
    // words that are dropped, or empty for content that has no words. This is the only gate between run content and the paragraph buffer.
    private bool Accepts(ReadOnlySpan<byte> text)
    {
        if (!IsShown(text))
        {
            return false;
        }

        if (_probe)
        {
            ProbeShownText(text);
            return false;
        }

        return true;
    }

    // Tests whether content of the current run is shown, and reports the reason when it is not. A probe reads the same rules.
    private bool IsShown(ReadOnlySpan<byte> text, bool blockLevel = false)
    {
        if (!blockLevel)
        {
            EnsureRun();
        }
        if (_hiddenStories > 0)
        {
            // The anchor of an open story is not shown, so nothing in the story is (2.4 of the design).
            RecordDropped(SuppressedRule(), text);
            return false;
        }

        if (!blockLevel && _run.Value.IsHidden)
        {
            RecordDropped("MD-DOC-05", text);
            return false;
        }

        if (_deletedRows > 0)
        {
            DroppedSink?.Dropped("MD-SPC-04", text);
            return false;
        }

        if (_checkboxDepth > 0)
        {
            // The check box writes its own state, so the glyph of the control is not shown (MD-SPC-03).
            _checkboxGlyph?.Append(Encoding.UTF8.GetString(text));
            CountGlyph(text);
            return false;
        }

        if (_fields.InInstruction)
        {
            return false;
        }

        return true;
    }

    private void EmitRunText(ReadOnlySpan<byte> cleaned)
    {
        if (Accepts(cleaned))
        {
            AppendVisible(cleaned);
        }
    }

    // The only path that adds text to the paragraph buffer. The caller has checked that the run is shown. Alt text has no emphasis.
    private void AppendVisible(ReadOnlySpan<byte> cleaned, bool addedByDocSight = false, AltKind alt = AltKind.None)
    {
        if (_para.MarkerReport is not null)
        {
            CollectSnippet(cleaned);
        }

        if (HeadingLabel is not null && HasNonWhiteSpace(cleaned))
        {
            AppendHeadingLabel();
        }

        RunToggles style = alt != AltKind.None ? RunToggles.None : (_para.HeadingLevel > 0 ? _run.Value.BeyondParagraphStyle : _run.Value.Effective) & EmphasisMask;
        if (_recorder is not null && HasNonWhiteSpace(cleaned))
        {
            _para.Visible = true;
            _recorder.VisibleText();

            // Two breaks in a row between words: anydoc writes a line with only a backslash, which splits the paragraph (MD-BLK-08).
            if (_para.BreakRun >= 2 && _para.TextBeforeBreaks)
            {
                _para.BreakSplits++;
            }

            _para.BreakRun = 0;
            _para.TextBeforeBreaks = true;
        }
        else
        {
            // White space between two spans of dropped text keeps their words apart in the report.
            _recorder?.Gap();
        }

        if (_rubyBaseDepth > 0 && !cleaned.IsEmpty)
        {
            // anydoc drops the run that holds the ruby element, so the base text is text that DocSight adds (MD-SPC-06).
            _insertions?.Add(_buffer.TextLength, cleaned.Length, "MD-SPC-06");
        }

        OpenPlaceholderMarker(cleaned);
        SeparateAltText(cleaned, alt, addedByDocSight);
        StoreText(cleaned, style);
    }

    // Stores the text in the paragraph buffer, and writes a piece when the buffer is full. A space that a w:tab left gets a mark.
    private void StoreText(ReadOnlySpan<byte> cleaned, RunToggles style)
    {
        while (!cleaned.IsEmpty)
        {
            int at = _buffer.TextLength;
            int stored = _buffer.AppendText(cleaned, style, out bool itemCapReached);
            if (_tabPending && stored == 1)
            {
                _buffer.MarkTab(at);
            }

            cleaned = cleaned[stored..];
            if (!cleaned.IsEmpty && !Overflow(itemCapReached))
            {
                return;
            }
        }
    }

    private void AppendBreak()
    {
        if (!Accepts(default))
        {
            return;
        }

        _para.BreakRun++;
        _recorder?.Gap();

        while (!_buffer.AppendBreak())
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    private static bool HasNonWhiteSpace(ReadOnlySpan<byte> text)
    {
        int position = 0;
        while (position < text.Length)
        {
            Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                return true;
            }

            position += consumed;
        }

        return false;
    }

    private static bool IsAsciiWhiteSpace(byte value) => value is (byte)' ' or (byte)'\t';

    private static bool Is(ReadOnlySpan<byte> local, ReadOnlySpan<byte> name) => local.SequenceEqual(name);

    private enum Mode : byte
    {
        // Not a real mode: the parent of the root element.
        Top,
        Skip,
        Root,
        Blocks,
        Table,
        Row,
        RowProperties,
        Paragraph,
        Inline,
        Hyperlink,
        SimpleField,
        Run,
        Ruby,
        RunProperties,
        ParagraphProperties,
        ParagraphMarkProperties,
        Text,
        InstrText,
        FieldChar,
        FormField,
        CheckBox,
        Control,
        ControlProperties,
        Checkbox14,
        Grid,
        CellProperties,
        NumberingProperties,

        // A drawing, a picture or an object, and everything below it that can lead to a text box.
        Drawing,

        // An equation (m:oMath) and everything inside it. An m:t inside an equation has its own mode, because its text is read.
        Math,
        MathText,

        // An m:oMathPara. Only a direct m:oMath child is read.
        MathPara,

        // The root of a footnotes or endnotes part, and a note in it. The children of a note are read as blocks.
        NotesRoot,
        Note,
    }
}
