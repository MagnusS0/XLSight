using System.Globalization;
using System.Text;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Markdown;
using DocSight.Internal.Styles;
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
/// not render (tables, lists, fields, links, notes and drawings are later slices) gets the skip mode,
/// and the OOXML reader hides its whole subtree. The text of table cells, content controls and
/// fields still reaches the output as ordinary paragraph text.
/// </para>
/// <para>
/// The reader resolves the paragraph style and the run properties lazily, when the first run
/// content arrives, because <c>w:pPr</c> and <c>w:rPr</c> come before the content. A <c>w:pStyle</c> that
/// follows the first run of its paragraph does not apply to that paragraph.
/// </para>
/// </remarks>
internal sealed class BodyReader
{
    private const RunToggles EmphasisMask = RunToggles.Bold | RunToggles.Italic | RunToggles.Strike;

    private readonly OoxmlReader _reader;
    private readonly StyleTable _styles;
    private readonly MarkdownBlockWriter _writer;
    private readonly InlineBuffer _buffer;
    private readonly TextCleaner _cleaner;
    private readonly DeviationRecorder? _recorder;
    private readonly Mode[] _modes = new Mode[OoxmlReader.MaxElementDepth + 1];

    // For a content control: the mode that its content has, which is the mode of the control's parent.
    private readonly Mode[] _contentModes = new Mode[OoxmlReader.MaxElementDepth + 1];

    // Tables have no rendering of their own yet, so their paragraphs are written as plain paragraphs.
    private int _tableDepth;

    private int _paragraphStyle = -1;
    private int _directOutlineLevel = -1;
    private bool _paragraphResolved;
    private RunToggles _paragraphBase;
    private int _headingLevel;

    private int _characterStyle = -1;
    private DirectRunProperties _direct;
    private bool _runResolved;
    private ResolvedRunProperties _run;

    // Recorder state for the current paragraph.
    private bool _paragraphVisible;
    private TextInsertions? _insertions;

    /// <summary>Creates a body reader.</summary>
    public BodyReader(
        OoxmlReader reader,
        StyleTable styles,
        MarkdownBlockWriter writer,
        InlineBuffer buffer,
        TextCleaner cleaner,
        DeviationRecorder? recorder)
    {
        _reader = reader;
        _styles = styles;
        _writer = writer;
        _buffer = buffer;
        _cleaner = cleaner;
        _recorder = recorder;
        if (recorder is not null)
        {
            _insertions = new TextInsertions();
        }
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
    }

    private void OnStart()
    {
        int depth = _reader.Depth;
        Mode parent = depth == 0 ? Mode.Top : _modes[depth - 1];
        Mode mode = Mode.Skip;
        if (_reader.Namespace == NsClass.W && parent != Mode.Skip)
        {
            mode = Classify(parent, _reader.LocalName, depth);
        }

        _modes[depth] = mode;
        switch (mode)
        {
            case Mode.Skip:
                _reader.SkipChildren();
                break;
            case Mode.Paragraph:
                BeginParagraph();
                break;
            case Mode.Run:
                _characterStyle = -1;
                _direct = default;
                _runResolved = false;
                break;
            case Mode.Table:
                if (parent is Mode.Blocks)
                {
                    _writer.EnterTable();
                    _tableDepth++;
                }

                break;
            case Mode.Text:
                _cleaner.Reset();
                break;
        }
    }

    private void OnEnd()
    {
        switch (_modes[_reader.Depth])
        {
            case Mode.Paragraph:
                FinishParagraph();
                break;
            case Mode.Table when _reader.Depth == 0 || _modes[_reader.Depth - 1] is Mode.Blocks:
                _writer.ExitTable();
                _tableDepth--;
                break;
        }
    }

    private void OnText()
    {
        if (_reader.Depth == 0 || _modes[_reader.Depth - 1] != Mode.Text)
        {
            return;
        }

        EnsureRun();
        if (_run.IsHidden)
        {
            if (_recorder is not null)
            {
                _recorder.Dropped("MD-DOC-05", _cleaner.Clean(_reader.Text, _reader.IsCData));
            }

            return;
        }

        AppendVisible(_cleaner.Clean(_reader.Text, _reader.IsCData));
    }

    // Decides the mode of a start element from its parent's mode, and applies the element's own effect when it has one.
    private Mode Classify(Mode parent, ReadOnlySpan<byte> local, int depth)
    {
        switch (parent)
        {
            case Mode.Top:
                return Is(local, "document"u8) ? Mode.Root : Mode.Skip;
            case Mode.Root:
                return Is(local, "body"u8) ? Mode.Blocks : Mode.Skip;
            case Mode.Blocks:
                if (Is(local, "p"u8))
                {
                    return Mode.Paragraph;
                }

                if (Is(local, "tbl"u8))
                {
                    return Mode.Table;
                }

                return Wrapper(local, Mode.Blocks, depth, allowTracked: true);
            case Mode.Table:
                return Is(local, "tr"u8) ? Mode.Row : Wrapper(local, Mode.Table, depth, allowTracked: false);
            case Mode.Row:
                return Is(local, "tc"u8) ? Mode.Blocks : Wrapper(local, Mode.Row, depth, allowTracked: false);
            case Mode.Paragraph:
                if (Is(local, "pPr"u8))
                {
                    return Mode.ParagraphProperties;
                }

                return ClassifyInline(local, depth);
            case Mode.Inline:
                return ClassifyInline(local, depth);
            case Mode.Run:
                return ClassifyRunChild(local);
            case Mode.Ruby:
                return Is(local, "rubyBase"u8) ? Mode.Inline : Mode.Skip;
            case Mode.RunProperties:
                ApplyRunProperty(local);
                return Mode.Skip;
            case Mode.ParagraphProperties:
                ApplyParagraphProperty(local);
                return Mode.Skip;
            case Mode.Control:
                return Is(local, "sdtContent"u8) ? _contentModes[depth - 1] : Mode.Skip;
            default:
                return Mode.Skip;
        }
    }

    private Mode ClassifyInline(ReadOnlySpan<byte> local, int depth)
    {
        if (Is(local, "r"u8))
        {
            return Mode.Run;
        }

        if (Is(local, "hyperlink"u8) || Is(local, "fldSimple"u8) || Is(local, "smartTag"u8) || Is(local, "bdo"u8) || Is(local, "dir"u8))
        {
            return Mode.Inline;
        }

        return Wrapper(local, Mode.Inline, depth, allowTracked: true);
    }

    // The elements that pass their content through to the mode of their parent. A tracked insertion is
    // kept, a tracked deletion is skipped (MD-SPC-04 is completed in a later slice).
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
                EmitRunText(" "u8);
                return Mode.Skip;
            case 3 when Is(local, "sym"u8):
                ApplySymbol();
                return Mode.Skip;
            case 4 when Is(local, "ruby"u8):
                return Mode.Ruby;
            case 3 when Is(local, "rPr"u8):
                return Mode.RunProperties;
            case 13 when Is(local, "noBreakHyphen"u8):
                ApplyNoBreakHyphen();
                return Mode.Skip;
            default:
                return Mode.Skip;
        }
    }

    private void ApplyRunProperty(ReadOnlySpan<byte> local)
    {
        _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> value);
        if (Is(local, "b"u8))
        {
            _direct = _direct.With(RunToggles.Bold, OoxmlValues.IsOn(value));
        }
        else if (Is(local, "i"u8))
        {
            _direct = _direct.With(RunToggles.Italic, OoxmlValues.IsOn(value));
        }
        else if (Is(local, "strike"u8) || Is(local, "dstrike"u8))
        {
            _direct = _direct.WithStrike(OoxmlValues.IsOn(value));
        }
        else if (Is(local, "vanish"u8))
        {
            _direct = _direct.With(RunToggles.Vanish, OoxmlValues.IsOn(value));
        }
        else if (Is(local, "rStyle"u8))
        {
            _characterStyle = _styles.TryFind(value, out int index) ? index : -1;
        }
    }

    private void ApplyParagraphProperty(ReadOnlySpan<byte> local)
    {
        if (Is(local, "pStyle"u8))
        {
            _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> value);
            _paragraphStyle = _styles.TryFind(value, out int index) ? index : -1;
        }
        else if (Is(local, "outlineLvl"u8))
        {
            _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> value);
            _directOutlineLevel = OoxmlValues.TryParseOutlineAsHeadingLevel(value, out int level) ? level : -1;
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
            EnsureRun();
            if (!_run.IsHidden && _buffer.TextLength > 0 && !IsAsciiWhiteSpace(_buffer.Text[^1]))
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
        EnsureRun();
        if (!_run.IsHidden && _recorder is not null)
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

        EmitRunText(text);
    }

    private void ApplyNoBreakHyphen()
    {
        EnsureRun();
        if (_run.IsHidden)
        {
            return;
        }

        _insertions?.Add(_buffer.TextLength, 1, "MD-INL-06");
        EmitRunText("-"u8);
    }

    private void BeginParagraph()
    {
        _paragraphStyle = -1;
        _directOutlineLevel = -1;
        _paragraphResolved = false;
        _paragraphVisible = false;
        _buffer.Clear();
        _insertions?.Clear();
    }

    private void EnsureParagraph()
    {
        if (_paragraphResolved)
        {
            return;
        }

        _paragraphResolved = true;
        _paragraphBase = _styles.ParagraphBase(_paragraphStyle);
        _headingLevel = _tableDepth > 0 ? 0 : _styles.HeadingLevel(_paragraphStyle, _directOutlineLevel);
    }

    private void EnsureRun()
    {
        if (_runResolved)
        {
            return;
        }

        EnsureParagraph();
        _runResolved = true;
        _run = _styles.ResolveRun(_paragraphBase, _characterStyle, in _direct);
    }

    private void EmitRunText(ReadOnlySpan<byte> cleaned)
    {
        EnsureRun();
        if (_run.IsHidden)
        {
            _recorder?.Dropped("MD-DOC-05", cleaned);
            return;
        }

        AppendVisible(cleaned);
    }

    // The only path that adds text to the paragraph buffer. The caller has checked that the run is visible.
    private void AppendVisible(ReadOnlySpan<byte> cleaned)
    {
        RunToggles style = (_headingLevel > 0 ? _run.BeyondParagraphStyle : _run.Effective) & EmphasisMask;
        if (_recorder is not null && HasNonWhiteSpace(cleaned))
        {
            _paragraphVisible = true;
            _recorder.VisibleText();
        }

        while (!cleaned.IsEmpty)
        {
            int stored = _buffer.AppendText(cleaned, style, out bool itemCapReached);
            cleaned = cleaned[stored..];
            if (!cleaned.IsEmpty && !WriteOverflowPiece(itemCapReached))
            {
                return;
            }
        }
    }

    private void AppendBreak()
    {
        EnsureRun();
        if (_run.IsHidden)
        {
            return;
        }

        while (!_buffer.AppendBreak())
        {
            if (!WriteOverflowPiece(itemCapReached: true))
            {
                return;
            }
        }
    }

    private bool WriteOverflowPiece(bool itemCapReached)
    {
        _insertions?.Clear();
        if (_writer.WriteOverflowPiece(_buffer, new ParagraphInfo(_headingLevel), itemCapReached))
        {
            return true;
        }

        Stopped = true;
        return false;
    }

    private void FinishParagraph()
    {
        if (_recorder is not null)
        {
            RecordParagraphDeviations();
        }

        if (_buffer.ItemCount == 0)
        {
            return;
        }

        if (!_writer.WriteParagraphEnd(_buffer, new ParagraphInfo(_headingLevel)))
        {
            Stopped = true;
        }
    }

    private void RecordParagraphDeviations()
    {
        DeviationRecorder recorder = _recorder!;
        recorder.EndParagraph(_paragraphVisible, FeatureOf(_headingLevel));
        if (!_paragraphVisible)
        {
            return;
        }

        _insertions!.Report(_buffer.Text, recorder);
        int style = _styles.EffectiveParagraphStyle(_paragraphStyle);
        if (style >= 0 && _styles[style].HeadingFromName && _directOutlineLevel >= 0 && _directOutlineLevel != _styles[style].HeadingLevel)
        {
            // anydoc lets a direct outlineLvl override a built-in heading style; DocSight does not (MD-BLK-01).
            string ours = FeatureOf(_headingLevel);
            string theirs = FeatureOf(_directOutlineLevel);
            if (!string.Equals(ours, theirs, StringComparison.Ordinal))
            {
                recorder.Structure("MD-BLK-01", ours, 1);
                recorder.Structure("MD-BLK-01", theirs, -1);
            }
        }
    }

    private static string FeatureOf(int headingLevel) =>
        headingLevel == 0 ? "paragraphs" : string.Create(CultureInfo.InvariantCulture, $"h{Math.Min(headingLevel, 6)}");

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
        Paragraph,
        Inline,
        Run,
        Ruby,
        RunProperties,
        ParagraphProperties,
        Text,
        Control,
    }
}
