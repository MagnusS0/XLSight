using System.Globalization;
using System.Runtime.InteropServices;
using System.Buffers.Text;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Numbering;

namespace DocSight.Internal.Markdown;

/// <summary>
/// Renders paragraphs, headings and table units to flush units, separates the blocks, assigns block ordinals,
/// and offers each unit to the <see cref="OutputGate"/>.
/// </summary>
/// <remarks>
/// <para>
/// A paragraph is one unit when it fits the paragraph buffer. A longer paragraph leaves the buffer
/// in pieces (MD-LIM-02): the driver calls <see cref="WriteOverflowPiece"/> each time the buffer
/// is full, and <see cref="WriteParagraphEnd"/> for the last piece. A piece ends at an item
/// boundary. When the buffer holds a single item, or the text before the last item is empty, the
/// piece ends after the last white space of that item, or at the end of the buffer when it has none.
/// No blank line separates the pieces, and white space at a piece boundary becomes one space.
/// </para>
/// <para>
/// The block ordinal (MD-ORD-01) is assigned when the first unit of a block is committed. A table
/// is one block: the first unit that DocSight writes for a table carries the ordinal of the table, and the
/// other units of the table, including the blocks of an unwrapped layout table (MD-TBL-08), carry none.
/// </para>
/// <para>
/// The text of a table cell is rendered by <see cref="RenderCellPiece"/>, which returns the text for the table writer to
/// place in a row. The table writer can also divert the units of the normal path into a <see cref="UnitLog"/> while it does not
/// yet know whether a table is a layout container. <see cref="ReplayCapture"/> then sends the logged units to the gate.
/// </para>
/// </remarks>
internal sealed partial class MarkdownBlockWriter : IDisposable
{
    /// <summary>
    /// Room before the body of a unit for the blank line and the heading marker, so they are written without moving the body.
    /// A caller that builds a table unit reserves this many bytes at its start.
    /// </summary>
    public const int Headroom = 8;

    private readonly OutputGate _gate;
    private readonly DeviationRecorder? _recorder;
    private readonly InlineRenderer _renderer = new();
    private readonly UnitBuffer _unit = new();
    private readonly UnitBuffer _cellUnit = new();

    private readonly UnitBuffer _prefix = new();
    private readonly UnitBuffer _markerUnit = new();

    // The open list (MD-LST-05, MD-LST-09). Each depth holds the Word level, the list identity, the delimiter
    // parity and the width of the marker of its latest item.
    private readonly int[] _listLevels = new int[NumberingTable.LevelCount];
    private readonly int[] _listNumIds = new int[NumberingTable.LevelCount];
    private readonly bool[] _listOrdered = new bool[NumberingTable.LevelCount];
    private readonly bool[] _listAlternate = new bool[NumberingTable.LevelCount];
    private readonly int[] _listWidths = new int[NumberingTable.LevelCount];

    // Deviation sidecar only: the lists that anydoc builds from the same items (MD-LST-05).
    private readonly AnydocListShape? _shape;
    private int _labelColumns;
    private bool _listOpen;
    // The top-level list that a story boundary ended with no block after it, so that the next list item is adjacent to it (MD-LST-09).
    private bool _adjacentListKnown;
    private bool _adjacentListOrdered;
    private bool _adjacentListAlternate;
    private int _listDepth;
    private ItemPlan _plan;

    private InlineRenderer.State _state;
    private bool _blockStarted;
    private int _nextOrdinal;
    private int _tableDepth;
    private bool _tableCounted;
    private int _headroom = Headroom;
    private UnitLog? _capture;

    // A block quote is open (MD-BLK-11). Its next paragraph starts with the line ">" and has no blank line before it.
    private bool _quoteOpen;
    // Recorder only: the paragraphs of the open quote that anydoc reads as a quote, in runs. Paragraphs that only the default style makes quotes
    // are plain there (MD-BLK-13), so a quote of mixed paragraphs is more than one quote in anydoc.
    private bool _quoteHasDefault;
    private bool _quoteLastIsAnydoc;
    private int _quoteAnydocRuns;

    // A footnote or endnote definition is open (MD-NOTE-03). Its first unit carries one block of the kind NoteDefinition, and the blocks inside it carry none.
    private bool _noteOpen;
    private bool _noteCounted;
    private int _noteNumber;

    // Where the next list item goes, decided before its text is rendered and applied when its first unit is accepted.
    [StructLayout(LayoutKind.Auto)]
    private struct ItemPlan
    {
        public int Depth;
        public bool Alternate;
        public bool BlankLine;

        // The item starts a nested list directly under the text of its parent item, so it interrupts a paragraph.
        // CommonMark lets only a non-empty bullet item or an ordered item that starts at 1 do that.
        public bool InterruptsParagraph;
        public bool CannotInterruptWhenOrdered;
        public int Indent;
        public int Width;
    }

    /// <summary>Creates a writer.</summary>
    /// <param name="gate">The gate that receives the units.</param>
    /// <param name="recorder">The deviation recorder, or <see langword="null"/>.</param>
    /// <param name="codeHoldBytes">The most bytes of a code block that the writer holds to choose the fence before it streams the block (MD-BLK-12).</param>
    public MarkdownBlockWriter(OutputGate gate, DeviationRecorder? recorder = null, int codeHoldBytes = 64 * 1024)
    {
        _gate = gate;
        _codeHoldBytes = codeHoldBytes;
        _codeContent = new CodeContent(this);
        _recorder = recorder;
        _shape = recorder is null ? null : new AnydocListShape();
        if (recorder?.Tally is { } tally)
        {
            // The text of a paragraph and of a cell, and the label of a list item in a cell, is text that the parser sees. The prefix of a block item is not.
            _unit.Tally = tally;
            _cellUnit.Tally = tally;
            _markerUnit.Tally = tally;
        }
    }

    /// <summary>Gets the tally of the diagnostics path, or <see langword="null"/>.</summary>
    public MarkupTally? Tally => _recorder?.Tally;

    /// <summary>Gets the number of blocks written so far.</summary>
    public int BlockCount => _nextOrdinal;

    /// <summary>Gets the number of bytes that the gate accepted, plus the bytes in the capture log.</summary>
    public long Position => _gate.Position + (_capture?.Length ?? 0);

    /// <summary>Gets a value indicating whether a note definition is open.</summary>
    public bool NoteOpen => _noteOpen;

    /// <summary>Gets a value indicating whether the units of the normal path go to a log instead of the gate.</summary>
    public bool IsCapturing => _capture is not null;

    /// <summary>
    /// Starts the definition of a note. Its first line begins with <c>[^n]: </c> and each later line with four spaces (MD-NOTE-03). The list
    /// that is open ends here, so the lists of a definition do not continue the lists of the text around it (MD-LST-08).
    /// </summary>
    /// <param name="number">The number of the note, at least 1.</param>
    public void BeginNote(int number)
    {
        BreakList();
        EndStyledRun();
        _state = default;
        _blockStarted = false;
        Span<byte> prefix = stackalloc byte[OutputGate.MaxPrefixBytes];
        "[^"u8.CopyTo(prefix);
        int length = 2;
        Utf8Formatter.TryFormat(number, prefix[length..], out int digits);
        length += digits;
        "]: "u8.CopyTo(prefix[length..]);
        length += 3;
        _gate.BeginLinePrefix(prefix[..length], indent: 4);
        _noteOpen = true;
        _noteCounted = false;
        _noteNumber = number;
    }

    /// <summary>
    /// Ends the definition of a note. A definition that wrote nothing gets the bare line <c>[^n]:</c>, so that every reference has a definition
    /// (the safety net of MD-NOTE-03).
    /// </summary>
    /// <returns><see langword="false"/> when the gate refused the line.</returns>
    public bool EndNote()
    {
        BreakList();
        EndStyledRun();
        _state = default;
        _blockStarted = false;
        bool accepted = true;
        if (_gate.EndLinePrefix())
        {
            _gate.CountNoteWithoutOutput();
            accepted = WriteBareDefinition();
        }

        _noteOpen = false;
        _noteCounted = false;
        return accepted;
    }

    private bool WriteBareDefinition()
    {
        Span<byte> line = stackalloc byte[OutputGate.MaxPrefixBytes + 2];
        int length = 0;
        bool blankLine = Position > 0;
        long offset = Position + (blankLine ? 1 : 0);
        if (blankLine)
        {
            line[length++] = (byte)'\n';
        }

        line[length++] = (byte)'[';
        line[length++] = (byte)'^';
        Utf8Formatter.TryFormat(_noteNumber, line[length..], out int digits);
        length += digits;
        line[length++] = (byte)']';
        line[length++] = (byte)':';
        line[length++] = (byte)'\n';
        BlockStart start = new(_nextOrdinal, BlockKind.NoteDefinition, offset);
        if (!_gate.Submit(line[..length], endsLine: true, start))
        {
            return false;
        }

        _nextOrdinal++;
        return true;
    }

    // The block that starts in a note takes the ordinal of the definition, once. Returns null for a block that belongs to a block before it.
    private BlockStart? ClaimNoteBlock(long offset)
    {
        if (_noteCounted)
        {
            return null;
        }

        _noteCounted = true;
        return new BlockStart(_nextOrdinal, BlockKind.NoteDefinition, offset);
    }

    /// <summary>Marks the start of a table that DocSight renders itself. Blocks inside the table share the table's single ordinal.</summary>
    public void EnterTable()
    {
        _tableDepth++;
        BreakList();
        EndStyledRun();
    }

    /// <summary>Marks the end of a table.</summary>
    public void ExitTable()
    {
        BreakList();
        EndStyledRun();
        if (_tableDepth > 0 && --_tableDepth == 0)
        {
            _tableCounted = false;
        }
    }

    /// <summary>Starts to divert the units of the normal path into <paramref name="log"/>.</summary>
    /// <param name="log">An empty log. The caller keeps ownership.</param>
    public void BeginCapture(UnitLog log)
    {
        _capture = log;
        _recorder?.Tally?.BeginCapture();
    }

    /// <summary>Stops the diversion and forgets the logged units. The block in progress is forgotten with them.</summary>
    public void DiscardCapture()
    {
        _capture?.Clear();
        _capture = null;
        _recorder?.Tally?.EndCapture(keepBlocks: false);
        _state = default;
        _blockStarted = false;
        BreakList();
        ResetQuote();
        ResetCode();
    }

    /// <summary>Stops the diversion and sends the logged units to the gate.</summary>
    /// <returns><see langword="false"/> when the gate refused a unit.</returns>
    public bool ReplayCapture()
    {
        UnitLog log = _capture!;
        _capture = null;
        _recorder?.Tally?.EndCapture(keepBlocks: true);
        bool accepted = true;
        for (int i = 0; i < log.Count && accepted; i++)
        {
            UnitLog.Entry entry = log[i];
            BlockStart? start = null;
            if (entry.StartsBlock)
            {
                if (_noteOpen)
                {
                    start = ClaimNoteBlock(entry.BlockOffset);
                }
                else if (_tableDepth > 0 && !_tableCounted)
                {
                    _tableCounted = true;
                    start = new BlockStart(_nextOrdinal, BlockKind.Table, entry.BlockOffset);
                }

                ReportUnwrappedBlock(entry.HeadingLevel, entry.ListKind, entry.Style);
            }

            _gate.SetClosing(entry.Closing);
            accepted = _gate.Submit(log.BytesOf(i), entry.EndsLine, start);
            if (accepted && start is not null)
            {
                _nextOrdinal++;
            }
        }

        _gate.SetClosing(_closing);
        log.Clear();
        return accepted;
    }

    /// <summary>Chooses the items that the next piece of an overflowed paragraph holds, and splits an item when the piece ends inside it.</summary>
    /// <param name="buffer">The full paragraph buffer.</param>
    /// <param name="itemCapReached">Whether the buffer is full because it holds the most items, not the most text.</param>
    /// <returns>The number of leading items in the piece.</returns>
    public static int ChoosePieceItems(InlineBuffer buffer, bool itemCapReached)
    {
        int last = buffer.ItemCount - 1;
        if (!itemCapReached && buffer.StartOf(last) == 0)
        {
            // The last item is still growing and no text comes before it, so the piece ends inside that item:
            // after its last white space, or at the end of the buffer when it has none.
            // The split needs a free item slot. When the buffer holds the most items, the piece ends at the end of the buffer.
            int boundary = buffer.LastWhiteSpaceBoundary(last);
            if (boundary > 0)
            {
                buffer.SplitItem(last, boundary);
            }

            return last + 1;
        }

        // The last item is still growing, so it stays in the buffer. The piece ends at the last item boundary
        // that no link text spans. When link text spans them all, the link is split: the piece closes it and the
        // next piece opens it again.
        int complete = itemCapReached ? buffer.ItemCount : last;
        int outsideLink = buffer.LastBoundaryOutsideLink(complete);
        return outsideLink > 0 ? outsideLink : complete;
    }

    /// <summary>Writes the part of the buffer that is complete when the buffer is full, and removes it from the buffer.</summary>
    /// <param name="buffer">The full paragraph buffer.</param>
    /// <param name="info">The paragraph.</param>
    /// <param name="itemCapReached">Whether the buffer is full because it holds the most items, not the most text.</param>
    /// <param name="endsBlock">
    /// Whether the piece ends its block. A chain of paragraphs with deleted marks that fills the buffer
    /// does this, so that the rest of the chain starts a new block (MD-SPC-04).
    /// </param>
    /// <returns><see langword="false"/> when the gate refused the piece.</returns>
    public bool WriteOverflowPiece(InlineBuffer buffer, in ParagraphInfo info, bool itemCapReached, bool endsBlock = false)
    {
        int pieceItems = ChoosePieceItems(buffer, itemCapReached);
        bool written = WriteNormalPiece(buffer, pieceItems, info, endsBlock);
        buffer.RemovePrefix(pieceItems);
        return written;
    }

    /// <summary>Writes the first <paramref name="pieceItems"/> items of the buffer as a piece. The caller removes them from the buffer.</summary>
    /// <param name="buffer">The paragraph buffer.</param>
    /// <param name="pieceItems">The number of items, from <see cref="ChoosePieceItems"/>.</param>
    /// <param name="info">The paragraph.</param>
    /// <param name="endsBlock">Whether the piece ends its block (see <see cref="WriteOverflowPiece"/>).</param>
    /// <returns><see langword="false"/> when the gate refused the piece.</returns>
    public bool WriteNormalPiece(InlineBuffer buffer, int pieceItems, in ParagraphInfo info, bool endsBlock = false)
    {
        bool written = WritePiece(buffer, pieceItems, info, isLast: endsBlock);
        if (endsBlock)
        {
            _state = default;
            _blockStarted = false;
        }

        return written;
    }

    /// <summary>Writes the rest of the paragraph and ends the block.</summary>
    /// <param name="buffer">The paragraph buffer. The writer empties it.</param>
    /// <param name="info">The paragraph.</param>
    /// <returns><see langword="false"/> when the gate refused the unit.</returns>
    public bool WriteParagraphEnd(InlineBuffer buffer, in ParagraphInfo info)
    {
        bool written = WritePiece(buffer, buffer.ItemCount, info, isLast: true);
        buffer.Clear();
        _state = default;
        _blockStarted = false;
        return written;
    }

    /// <summary>
    /// Renders the first <paramref name="itemCount"/> items of the buffer as the text of a table cell: a single line with
    /// <c>&lt;br&gt;</c> for hard breaks, escaped pipes and no block syntax (MD-TBL-05 to MD-TBL-07).
    /// </summary>
    /// <param name="buffer">The paragraph buffer. The method does not change it.</param>
    /// <param name="itemCount">The number of items to render.</param>
    /// <param name="isLast">Whether the piece ends the paragraph.</param>
    /// <param name="state">The renderer state of the paragraph in the cell. The caller starts each paragraph with a default value.</param>
    /// <param name="bold">Whether all text is bold. A heading in a cell is bold text (MD-TBL-05).</param>
    /// <returns>The text, without edge white space. The span stays valid until the next call.</returns>
    public ReadOnlySpan<byte> RenderCellPiece(InlineBuffer buffer, int itemCount, bool isLast, ref InlineRenderer.State state, bool bold)
    {
        state.BreakAsHtml = true;
        state.ForceBold = bold;
        _cellUnit.Clear();
        _cellUnit.Tally?.SetCell(true);
        _renderer.Render(buffer, itemCount, isLast && itemCount == buffer.ItemCount, InlineContext.Cell, ref state, _cellUnit);
        _cellUnit.Tally?.SetCell(false);
        int trimmed = _cellUnit.TrimEndWhiteSpace(0);
        if (!isLast && trimmed > 0 && state.LineHasContent)
        {
            state.PendingSpace = true;
        }

        return _cellUnit.Written;
    }

    /// <summary>Writes one unit of a pipe table.</summary>
    /// <param name="unit">
    /// A buffer that starts with <see cref="Headroom"/> reserved bytes, followed by the bytes of the unit. The writer may use the
    /// reserved bytes for the blank line before the table.
    /// </param>
    /// <param name="opensTable">Whether this is the first unit of a table. The unit then follows a blank line, and it carries the block of the table when the table is not inside another.</param>
    /// <param name="endsLine">Whether the unit ends with a line end.</param>
    /// <param name="opensCell">Whether a table cell and its row stay open after the unit.</param>
    /// <returns><see langword="false"/> when the gate refused the unit.</returns>
    public bool WriteTableUnit(UnitBuffer unit, bool opensTable, bool endsLine, bool opensCell)
    {
        int firstByte = Headroom;
        long offset = Position;
        if (opensTable)
        {
            BreakList();
        }

        if (opensTable && Position > 0)
        {
            unit.Overwrite(Headroom - 1, "\n"u8);
            firstByte = Headroom - 1;
            offset++;
        }

        BlockStart? start = null;
        if (_noteOpen)
        {
            start = opensTable ? ClaimNoteBlock(offset) : null;
        }
        else if (opensTable && _tableDepth > 0 && !_tableCounted)
        {
            _tableCounted = true;
            start = new BlockStart(_nextOrdinal, BlockKind.Table, offset);
        }

        if (!_gate.Submit(unit.Written[firstByte..], endsLine, start, opensCell))
        {
            return false;
        }

        if (start is not null)
        {
            _nextOrdinal++;
        }

        return true;
    }

    /// <summary>
    /// Writes a line of text that is already Markdown as a paragraph of the normal path. The table writer uses it for a row of a nested
    /// table that sits in a layout container (MD-TBL-08).
    /// </summary>
    /// <param name="markdown">The line.</param>
    /// <returns><see langword="false"/> when the gate refused the unit.</returns>
    public bool WriteRawParagraph(ReadOnlySpan<byte> markdown)
    {
        _unit.Clear();
        _unit.Reserve(Headroom);
        _unit.Write(markdown);
        _unit.TrimEndWhiteSpace(Headroom);
        if (_unit.Length == Headroom)
        {
            return true;
        }

        if (!EndCode())
        {
            return false;
        }

        _blockStarted = false;
        _headroom = Headroom;
        bool written = SubmitParagraphUnit(new ParagraphInfo(0), isLast: true);
        _blockStarted = false;
        return written;
    }

    /// <summary>Gets a value indicating whether a paragraph has written a piece of its block and is still open.</summary>
    public bool BlockOpen => _blockStarted;

    /// <summary>
    /// Writes <c>&lt;!-- page N --&gt;</c> on a line of its own between two blocks (MD-DOC-10). The line is not a block: it has no ordinal and it
    /// is a flush unit of its own. It ends the open list, the open quote and the open code block, as a line of Markdown does.
    /// </summary>
    /// <param name="page">The page number, at least 2.</param>
    /// <returns><see langword="false"/> when the gate refused the unit.</returns>
    public bool WritePageMarker(int page)
    {
        _listOpen = false;
        _adjacentListKnown = false;
        EndQuote();
        if (!EndCode())
        {
            return false;
        }

        Span<byte> line = stackalloc byte[32];
        int length = 0;
        if (Position > 0)
        {
            line[length++] = (byte)'\n';
        }

        "<!-- page "u8.CopyTo(line[length..]);
        length += 10;
        Utf8Formatter.TryFormat(page, line[length..], out int digits);
        length += digits;
        " -->\n"u8.CopyTo(line[length..]);
        length += 5;
        _state = default;
        return SendUnit(line[..length], new ParagraphInfo(0), isLast: true, starts: null);
    }

    /// <summary>
    /// Renders the marker of a list item in a table cell, with its trailing space: <c>• </c>, <c>3. </c>, or the escaped literal
    /// marker (MD-TBL-05).
    /// </summary>
    /// <param name="marker">The marker of the item.</param>
    /// <returns>The bytes. The span stays valid until the next call.</returns>
    public ReadOnlySpan<byte> RenderCellMarker(ListItemMarker marker)
    {
        _markerUnit.Clear();
        switch (marker.Kind)
        {
            case MarkerKind.Bullet:
                _markerUnit.Write("• "u8);
                break;
            case MarkerKind.Number:
                WriteNumber(marker.Number, _markerUnit);
                _markerUnit.Write(". "u8);
                break;
            default:
                _markerUnit.Tally?.SetCell(true);
                WriteLabel(marker, InlineContext.Cell, _markerUnit);
                _markerUnit.Tally?.SetCell(false);
                _markerUnit.WriteByte((byte)' ');
                break;
        }

        return _markerUnit.Written;
    }

    /// <summary>Releases pooled arrays.</summary>
    public void Dispose()
    {
        _renderer.Dispose();
        _unit.Dispose();
        _cellUnit.Dispose();
        _prefix.Dispose();
        _markerUnit.Dispose();
        _codeContent.Dispose();
        _codeHold?.Dispose();
        _codeUnit?.Dispose();
    }

    private static void WriteNumber(int number, UnitBuffer destination)
    {
        Span<byte> digits = stackalloc byte[16];
        Utf8Formatter.TryFormat(number, digits, out int written);
        destination.Write(digits[..written]);
    }

    // The literal marker, escaped as text at the start of a line. DocSight strips control characters earlier (MD-LST-04).
    private static void WriteLabel(ListItemMarker marker, InlineContext context, UnitBuffer destination)
    {
        var noAnchors = new AnchorCursor(default, default);
        var options = new EscapeOptions(AtLineStart: context == InlineContext.Block, Styled: false, TrailingActive: true, TrailingNonSpace: false);
        MarkdownEscaper.Escape(marker.Label, context, options, destination, ref noAnchors, 0);
    }

    // Decides where an item goes in the open list (MD-LST-05, MD-LST-09). The method changes no state: the plan applies
    // when the gate accepts the first unit of the item, and a piece with no text is planned again with the next piece.
    private ItemPlan PlanItem(ListItemMarker marker)
    {
        var plan = default(ItemPlan);
        plan.BlankLine = Position > 0;
        int depth;
        bool nested = false;
        if (!_listOpen)
        {
            depth = 0;
        }
        else
        {
            // An item nests in its predecessor when its level is higher. A lower level closes the nested lists, and a level
            // below the first item still counts as an item of the first level.
            depth = _listDepth;
            while (depth > 0 && _listLevels[depth] > marker.Level)
            {
                depth--;
            }

            nested = _listLevels[depth] < marker.Level;
            if (nested)
            {
                depth++;
            }
        }

        plan.Depth = depth;
        for (int parent = 0; parent < depth; parent++)
        {
            plan.Indent += _listWidths[parent];
        }

        bool ordered = marker.Kind == MarkerKind.Number;
        if (!_listOpen || nested)
        {
            // The first item of a list continues the line of its parent item, or follows the blank line of the block before it.
            plan.BlankLine = !nested && plan.BlankLine;
            if (!_listOpen && _adjacentListKnown && _adjacentListOrdered == ordered)
            {
                // The list ended at a story boundary, with no block after it.
                plan.Alternate = !_adjacentListAlternate;
            }

            plan.InterruptsParagraph = nested;
            plan.CannotInterruptWhenOrdered = ordered && marker.Number != 1;
        }
        else
        {
            bool sameList = _listNumIds[depth] == marker.NumId && _listOrdered[depth] == ordered;
            // Only two lists of the same type merge, so only they need different markers. A bullet list and an ordered list stay apart anyway.
            plan.Alternate = sameList ? _listAlternate[depth] : _listOrdered[depth] == ordered && !_listAlternate[depth];
            plan.BlankLine = !sameList;
        }

        return plan;
    }

    // Writes the indent and the marker of an item into _prefix, and returns the width of the Markdown marker: the bullet or the number
    // with its delimiter, and one space. A literal label is text of the item, so it adds nothing to the width. A child list indents by
    // this width, which is the column where the content of the item starts (CommonMark, list items).
    private int BuildPrefix(ListItemMarker marker, bool alternate, int indent)
    {
        _prefix.Clear();
        _prefix.WriteSpaces(indent);
        int start = _prefix.Length;
        if (marker.Kind == MarkerKind.Number)
        {
            WriteNumber(marker.Number, _prefix);
            _prefix.WriteByte(alternate ? (byte)')' : (byte)'.');
        }
        else
        {
            _prefix.WriteByte(alternate ? (byte)'*' : (byte)'-');
        }

        _prefix.WriteByte((byte)' ');
        int width = _prefix.Length - start;
        _labelColumns = 0;
        if (marker.Kind == MarkerKind.Literal)
        {
            WriteLabel(marker, InlineContext.Block, _prefix);
            _prefix.WriteByte((byte)' ');
            _labelColumns = CountCharacters(_prefix.Written[(start + width)..]);
        }

        return width;
    }

    private static int CountCharacters(ReadOnlySpan<byte> utf8)
    {
        int count = 0;
        foreach (byte b in utf8)
        {
            if ((b & 0xC0) != 0x80)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Reports how the lists of the document differ in item count and depth from the lists that anydoc writes for the same items (MD-LST-05),
    /// once the document has ended.
    /// </summary>
    public void ReportListShape() => _shape?.EndDocument(_recorder!);

    /// <summary>
    /// Ends the Markdown list that is open, so that the next list item starts a list of its own (MD-LST-08). A story, such as a text box,
    /// calls this where it starts to write and where it ends: its lists do not continue the lists around it. The sidecar compares the run
    /// of list items that ends here with the lists that anydoc builds (MD-LST-05).
    /// </summary>
    public void BreakList()
    {
        _listOpen = false;
        _adjacentListKnown = false;
        _shape?.EndRun(_recorder!);
    }

    /// <summary>
    /// Ends the open list at the boundary of a story, such as a text box (MD-LST-08). The list that ends here is still adjacent to the list that
    /// the next item starts, when no block comes between them, so that item takes the other marker (MD-LST-09). Otherwise a Markdown parser
    /// would merge the list of the box with the list around it.
    /// </summary>
    public void BreakListAtStory()
    {
        if (_listOpen)
        {
            _adjacentListKnown = true;
            _adjacentListOrdered = _listOrdered[0];
            _adjacentListAlternate = _listAlternate[0];
        }

        _listOpen = false;
        _shape?.EndRun(_recorder!);
        EndStyledRun();
    }

    /// <summary>
    /// Ends the block quote that is open, so that the next quote paragraph starts a quote of its own (MD-BLK-11). The reader calls this for
    /// a paragraph of another kind that writes nothing, and at the start of a table, a note and a story. The writer ends the quote by itself
    /// when a block of another kind starts.
    /// </summary>
    public void EndStyledRun()
    {
        EndQuote();
        EndCode();
    }

    private void EndQuote()
    {
        if (!_quoteOpen)
        {
            return;
        }

        if (_quoteHasDefault && _recorder is not null && _capture is null && _quoteAnydocRuns != 1)
        {
            // anydoc counts one quote for each run of paragraphs that it reads as quotes. This writer counts one for the whole quote.
            _recorder.Structure("MD-BLK-13", "blockquotes", 1 - _quoteAnydocRuns);
        }

        ResetQuote();
    }

    /// <summary>Recorder only: an empty paragraph that only the default paragraph style makes a quote paragraph. anydoc reads it as a plain paragraph, which ends its quote.</summary>
    public void NoteAnydocQuoteBreak()
    {
        if (_quoteOpen)
        {
            _quoteHasDefault = true;
            _quoteLastIsAnydoc = false;
        }
    }

    private void ResetQuote()
    {
        _quoteOpen = false;
        _quoteHasDefault = false;
        _quoteLastIsAnydoc = false;
        _quoteAnydocRuns = 0;
    }

    private bool WritePiece(InlineBuffer buffer, int itemCount, in ParagraphInfo info, bool isLast)
    {
        InlineContext context = info.HeadingLevel > 0 ? InlineContext.Heading : InlineContext.Block;
        if (info.Block == BlockStyle.Code)
        {
            return WriteCodePiece(buffer, itemCount, info, isLast);
        }

        if (!_blockStarted && buffer.TryTakeLeadingPageMarker(out int page) && !_noteOpen && !WritePageMarker(page))
        {
            return false;
        }

        if (!EndCode())
        {
            return false;
        }

        bool quote = info.Block == BlockStyle.Quote;
        _state.QuoteLines = quote;
        bool startsItem = info.IsListItem && !_blockStarted;
        int reserve = Headroom;
        if (startsItem)
        {
            _plan = PlanItem(info.ListItem!);
            _plan.Width = BuildPrefix(info.ListItem!, _plan.Alternate, _plan.Indent);
            _state.ContinuationIndent = _plan.Indent + _plan.Width;
            reserve += _prefix.Length;
        }

        _headroom = reserve;
        _unit.Clear();
        _unit.Reserve(reserve);
        _renderer.Render(buffer, itemCount, isLast && itemCount == buffer.ItemCount, context, ref _state, _unit);
        int trimmed = _unit.TrimEndWhiteSpace(reserve);
        int bodyLength = _unit.Length - reserve;

        // An empty item keeps its marker (MD-LST-10), and a paragraph with no text writes nothing.
        bool emptyItem = startsItem && isLast && bodyLength == 0;
        // White space that ends a piece separates the words around it, also when the piece has nothing else to write.
        if (!isLast && trimmed > 0 && _state.LineHasContent)
        {
            _state.PendingSpace = true;
        }

        if (bodyLength == 0 && !(isLast && _blockStarted) && !emptyItem)
        {
            return true;
        }

        return SubmitParagraphUnit(info, isLast);
    }

    // Sends the unit in the unit buffer, after the headroom, with the blank line, the heading marker or the item marker when it starts a block.
    private bool SubmitParagraphUnit(in ParagraphInfo info, bool isLast)
    {
        int firstByte = _headroom;
        long blockOffset = Position;
        bool startsBlock = !_blockStarted;
        bool startsItem = startsBlock && info.IsListItem;
        bool quote = info.Block == BlockStyle.Quote;
        bool continuesQuote = startsBlock && quote && _quoteOpen;
        if (startsBlock)
        {
            // A nested list that a paragraph of its parent item directly precedes needs a blank line when its first item
            // could not interrupt that paragraph (MD-LST-07). The parent item becomes loose.
            bool emptyItem = startsItem && _unit.Length == _headroom;
            bool blankLine = startsItem
                ? _plan.BlankLine || (_plan.InterruptsParagraph && (_plan.CannotInterruptWhenOrdered || emptyItem))
                : Position > 0 && !continuesQuote;
            firstByte = WriteHeader(info, blankLine, continuesQuote);
            blockOffset += blankLine ? 1 : 0;
        }

        if (startsItem && _unit.Length == _headroom)
        {
            // An empty item has the marker without its trailing space.
            _unit.Shrink(1);
        }

        if (isLast)
        {
            _unit.WriteByte((byte)'\n');
        }

        BlockStyle startedStyle = quote && !continuesQuote ? BlockStyle.Quote : BlockStyle.None;
        if (!SendUnit(_unit.Written[firstByte..], info, isLast, startsBlock ? new UnitStart(blockOffset, continuesQuote, startedStyle) : null))
        {
            return false;
        }

        if (startsBlock)
        {
            CommitBlockStart(info, continuesQuote);
        }

        _blockStarted |= startsBlock;
        return true;
    }


    [StructLayout(LayoutKind.Auto)]
    private readonly record struct UnitStart(long Offset, bool ContinuesQuote, BlockStyle Style);

    // Logs the unit while the table writer captures, and offers it to the gate otherwise.
    private bool SendUnit(ReadOnlySpan<byte> unit, in ParagraphInfo info, bool isLast, UnitStart? starts)
    {
        if (_capture is { } log)
        {
            log.Add(unit, isLast, starts is not null, starts?.Offset ?? 0, info.HeadingLevel, info.ListItem?.Kind, starts?.Style ?? BlockStyle.None, _closing);
            return true;
        }

        BlockStart? start = starts is null ? null : NextBlock(info, starts.Value.Offset, starts.Value.ContinuesQuote);
        _gate.SetClosing(_closing);
        if (!_gate.Submit(unit, endsLine: isLast, start))
        {
            return false;
        }

        if (start is not null)
        {
            _nextOrdinal++;
        }

        if (starts is not null)
        {
            ReportUnwrappedBlock(info.HeadingLevel, info.ListItem?.Kind, starts.Value.Style);
        }

        return true;
    }

    // Records where the block that the gate accepted ends up: a list item opens or extends the list, any other block closes it (MD-LST-08).
    private void CommitBlockStart(in ParagraphInfo info, bool continuesQuote)
    {
        if (info.ListItem is not { } marker)
        {
            BreakList();
            if (info.Block == BlockStyle.Quote)
            {
                NoteQuoteParagraph(info, continuesQuote);
            }
            else
            {
                EndStyledRun();
            }

            return;
        }

        EndStyledRun();

        int depth = _plan.Depth;
        _listOpen = true;
        _adjacentListKnown = false;
        _listDepth = depth;
        _listLevels[depth] = marker.Level;
        _listNumIds[depth] = marker.NumId;
        _listOrdered[depth] = marker.Kind == MarkerKind.Number;
        _listAlternate[depth] = _plan.Alternate;
        _listWidths[depth] = _plan.Width;
        if (marker.Kind == MarkerKind.Literal)
        {
            // The label of a literal marker follows the bullet as text, so its delimiters are text that the parser sees. The prefix is built again for a
            // piece that wrote nothing, so the count waits for the block that the gate accepted.
            _unit.Tally?.Literals(marker.Label);
        }

        if (_shape is not null && _tableDepth == 0)
        {
            _shape.Add(marker.Level, marker.Kind == MarkerKind.Number, _labelColumns, depth, inAnydoc: !info.NotAnydocItem);
        }
    }

    // The quote is open from its first paragraph on. The recorder follows the runs that anydoc reads as quotes.
    private void NoteQuoteParagraph(in ParagraphInfo info, bool continuesQuote)
    {
        if (!continuesQuote)
        {
            ResetQuote();
            _quoteOpen = true;
        }

        if (_recorder is null)
        {
            return;
        }

        if (info.NotAnydocBlock)
        {
            _quoteHasDefault = true;
            _quoteLastIsAnydoc = false;
        }
        else
        {
            if (!_quoteLastIsAnydoc)
            {
                _quoteAnydocRuns++;
            }

            _quoteLastIsAnydoc = true;
        }
    }

    // Writes the blank line, the quote prefix, the heading marker and the item marker in the headroom before the body. Returns the offset of the first byte.
    private int WriteHeader(in ParagraphInfo info, bool blankLine, bool continuesQuote)
    {
        Span<byte> header = stackalloc byte[Headroom];
        int length = 0;
        if (blankLine)
        {
            header[length++] = (byte)'\n';
        }

        if (info.Block == BlockStyle.Quote)
        {
            if (continuesQuote)
            {
                header[length++] = (byte)'>';
                header[length++] = (byte)'\n';
            }

            header[length++] = (byte)'>';
            header[length++] = (byte)' ';
        }

        if (info.HeadingLevel > 0)
        {
            int level = Math.Min(info.HeadingLevel, 6);
            header.Slice(length, level).Fill((byte)'#');
            length += level;
            header[length++] = (byte)' ';
        }

        int prefixLength = info.IsListItem ? _prefix.Length : 0;
        int firstByte = _headroom - length - prefixLength;
        _unit.Overwrite(firstByte, header[..length]);
        if (prefixLength > 0)
        {
            _unit.Overwrite(firstByte + length, _prefix.Written);
        }

        return firstByte;
    }

    // Describes the block that starts here, or returns null for a paragraph inside a table that already has the table's ordinal.
    private BlockStart? NextBlock(in ParagraphInfo info, long offset, bool continuesQuote)
    {
        if (_noteOpen)
        {
            return ClaimNoteBlock(offset);
        }

        if (continuesQuote && _tableDepth == 0)
        {
            // A later paragraph of a quote belongs to the block of its first paragraph.
            return null;
        }

        BlockKind kind = info.IsListItem ? BlockKind.ListItem : info.HeadingLevel > 0 ? BlockKind.Heading : info.Block == BlockStyle.Quote ? BlockKind.Quote : info.Block == BlockStyle.Code ? BlockKind.Code : BlockKind.Paragraph;
        if (_tableDepth > 0)
        {
            if (_tableCounted)
            {
                return null;
            }

            _tableCounted = true;
            kind = BlockKind.Table;
        }

        return new BlockStart(_nextOrdinal, kind, offset);
    }

    // A block that DocSight writes inside a table is the content of an unwrapped layout table. anydoc writes it inside a cell, so the
    // counts of the blocks differ (MD-TBL-08).
    private void ReportUnwrappedBlock(int headingLevel, MarkerKind? listKind, BlockStyle style = BlockStyle.None)
    {
        if (_recorder is null || _tableDepth == 0)
        {
            return;
        }

        string feature = listKind switch
        {
            MarkerKind.Bullet or MarkerKind.Literal => "list_items_unordered",
            MarkerKind.Number => "list_items_ordered",
            _ => headingLevel == 0 ? "paragraphs" : string.Create(CultureInfo.InvariantCulture, $"h{Math.Min(headingLevel, 6)}"),
        };
        _recorder.Structure("MD-TBL-08", feature, 1);
        if (style == BlockStyle.Quote)
        {
            // anydoc flattens a quote in a cell to plain text.
            _recorder.Structure("MD-TBL-08", "blockquotes", 1);
        }
        else if (style == BlockStyle.Code)
        {
            // anydoc writes code in a cell as a code span.
            _recorder.Structure("MD-TBL-08", "code_fenced", 1);
        }
    }
}
