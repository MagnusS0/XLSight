using System.Buffers;
using System.Runtime.InteropServices;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Markdown;
using DocSight.Internal.Package;

namespace DocSight.Internal.Tables;

/// <summary>
/// Turns the table elements of the document into Markdown. The body reader reports each table, row and cell, and each paragraph that
/// lies in a cell. The writer buffers a table up to the limits of the <see cref="TableBuffer"/>, chooses the header, trims blank rows
/// and columns, and writes a GFM pipe table (MD-TBL-01 to MD-TBL-09). A table that exceeds the buffer is written row by row, and a row
/// that exceeds it cell block by cell block (MD-LIM-03).
/// </summary>
/// <remarks>
/// <para>
/// A table is a <em>real</em> table or a <em>flat</em> table. A real table is one that DocSight writes as a pipe table: a table in the
/// body, and a table in the cell of a layout table that DocSight unwrapped. A flat table lies in the cell of another table. DocSight
/// flattens its rows into lines of the cell, with <c> / </c> between the cells (MD-TBL-05). Open tables form a stack of frames, one for
/// each level of nesting. All frames of one conversion share one <see cref="TableBuffer"/>: a flat table builds its lines in the
/// arena of the buffer, behind the text of the cell that holds it.
/// </para>
/// <para>
/// The text of a cell grows by <em>blocks</em>. Each paragraph, heading, list item and row of a nested table is a block. DocSight
/// joins the blocks of a cell with <c>&lt;br&gt;</c> and drops empty ones (MD-TBL-05).
/// </para>
/// <para>
/// A table with at most one grid column is a candidate for a layout container (MD-TBL-08) until it has a second cell or row. While the
/// table is a candidate, the writer renders the paragraphs of its first cell twice: as the text of a cell, and as normal blocks that it
/// keeps in a <see cref="UnitLog"/>. If the table stays one cell, the writer sends the blocks to the gate. Otherwise it drops them.
/// </para>
/// <para>
/// The structural calls come in the order of the document. Cell and row properties come first in their elements, so a row
/// or a cell becomes <em>ready</em> when its first child other than the properties arrives, or when it ends. Calls that add content
/// make the cell ready first.
/// </para>
/// </remarks>
internal sealed partial class TableWriter : IDisposable
{
    // Tables nest at three element levels each (table, row, cell), so the deepest legal nesting has fewer frames than this.
    private const int MaxFrames = 96;

    private readonly MarkdownBlockWriter _writer;
    private readonly DeviationRecorder? _recorder;
    private readonly TableBuffer _buffer;
    // The frame whose first cell is rendered twice while the log of its normal blocks is captured. Only the diagnostics path reads it.
    private int _captureFrame;

    private readonly UnitBuffer _unit = new();
    private readonly UnitBuffer _pending = new();
    private readonly UnitLog _log = new();

    private Frame[] _frames = [];
    private int _count;

    // The paragraph in the current cell.
    private string? _droppedRule;
    private InlineRenderer.State _cellState;
    private bool _cellBlockStarted;

    // The current cell of a real table already holds text or a nested table, so the next block follows a <br>.
    private bool _cellHasText;

    /// <summary>Creates a table writer.</summary>
    /// <param name="writer">The block writer of the conversion.</param>
    /// <param name="limits">The limits that size the table buffer.</param>
    /// <param name="recorder">The deviation recorder, or <see langword="null"/>.</param>
    public TableWriter(MarkdownBlockWriter writer, DocxLimits limits, DeviationRecorder? recorder)
    {
        _writer = writer;
        _recorder = recorder;
        _buffer = new TableBuffer(limits.TableBufferRows, limits.TableBufferBytes);
        _cellCodePart = limits.ParagraphBufferBytes;
    }

    private enum RealState : byte
    {
        // The rows are in the table buffer. The table is written when it ends or when it passes a limit.
        Buffering,

        // The table passed a limit. The header is decided. Each row is buffered and written when it ends.
        Streaming,

        // One row passed the limit. The row is written cell block by cell block.
        RowStreaming,

        // The table is a layout container. Its content is written as normal blocks.
        Unwrapped,
    }

    /// <summary>Gets a value indicating whether the gate refused a unit, so the conversion stops.</summary>
    public bool Stopped { get; private set; }

    /// <summary>Gets the number of open tables.</summary>
    public int Depth => _count;

    /// <summary>
    /// Gets a value indicating whether the paragraphs of the current cell go to <see cref="WriteParagraphEnd"/>. The paragraphs of the
    /// content of an unwrapped layout table, and the paragraphs outside any table, go to the block writer.
    /// </summary>
    public bool RoutesToCell => _count > 0 && (_frames[_count - 1].IsFlat || _frames[_count - 1].State != RealState.Unwrapped);

    private ref Frame Top => ref _frames[_count - 1];

    /// <summary>Starts a table.</summary>
    public void BeginTable()
    {
        if (_count > 0)
        {
            // A table in a cell ends the code that the cell holds so far.
            FlushCellCode(_count - 1);
            _cellHasText = true;
        }

        if (_frames.Length == 0)
        {
            _frames = ArrayPool<Frame>.Shared.Rent(MaxFrames);
        }

        bool flat = _count > 0 && (_frames[_count - 1].IsFlat || _frames[_count - 1].State != RealState.Unwrapped);
        ref Frame frame = ref _frames[_count];
        frame = default;
        if (flat)
        {
            frame.IsFlat = true;
            frame.BaseIndex = _frames[_count - 1].IsFlat ? _frames[_count - 1].BaseIndex : _count - 1;
            if (!_frames[frame.BaseIndex].IsFlat && _frames[frame.BaseIndex].State == RealState.Buffering)
            {
                // The cell holds a table, so its plain text is not a plain value (MD-TBL-02).
                _plainNonParagraph = true;
            }
        }
        else
        {
            frame.State = RealState.Buffering;
            frame.Candidate = true;
            _buffer.Clear();
            _writer.EnterTable();
        }

        _count++;
    }

    /// <summary>Reports the number of columns of the table grid (<c>w:tblGrid</c>).</summary>
    public void SetGrid(int columns)
    {
        ref Frame frame = ref Top;
        frame.GridColumns = Math.Min(columns, TableHeader.MaxColumns);
        if (!frame.IsFlat && columns >= 2)
        {
            CancelCandidate(ref frame);
        }
    }

    /// <summary>Starts a row.</summary>
    public void BeginRow()
    {
        ref Frame frame = ref Top;
        frame.RowOpen = true;
        frame.RowReady = false;
        frame.RowDeleted = false;
        frame.RowHeader = false;
        frame.RowWrapped = false;
        frame.RowRecord = -1;
        frame.LeadingFill = 0;
        frame.TrailingFill = 0;
        frame.Column = 0;
        frame.CellsInRow = 0;
        frame.HasPrevCell = false;
        frame.PrevCovered = false;
        frame.PendingExtra = 0;
        frame.RowsStarted++;
        if (!frame.IsFlat && frame.RowsStarted > 1)
        {
            CancelCandidate(ref frame);
        }
    }

    /// <summary>Reports <c>w:gridBefore</c> of the current row.</summary>
    public void SetRowGridBefore(int columns) => Top.LeadingFill = Math.Clamp(columns, 0, TableHeader.MaxColumns);

    /// <summary>Reports <c>w:gridAfter</c> of the current row.</summary>
    public void SetRowGridAfter(int columns) => Top.TrailingFill = Math.Clamp(columns, 0, TableHeader.MaxColumns);

    /// <summary>Reports <c>w:tblHeader</c> on the current row.</summary>
    public void MarkRowHeader() => Top.RowHeader = true;

    /// <summary>Reports a tracked deletion of the current row. DocSight writes no row (MD-SPC-04).</summary>
    public void MarkRowDeleted() => Top.RowDeleted = true;

    /// <summary>Reports that DocSight dropped text of the current cell that anydoc writes.</summary>
    /// <param name="rule">The rule that drops the text.</param>
    public void MarkCellHadDroppedText(string rule)
    {
        Top.CellHadDroppedText = true;
        _droppedRule ??= rule;
    }

    /// <summary>Reports that the current row is not a direct child of its table. anydoc does not read such a row (MD-SPC-02).</summary>
    public void MarkRowWrapped() => Top.RowWrapped = true;

    /// <summary>Starts a cell.</summary>
    public void BeginCell()
    {
        ref Frame frame = ref Top;
        frame.CellOpen = true;
        frame.CellReady = false;
        frame.CellCovered = false;
        frame.CellContinues = false;
        frame.CellSpan = 1;
        frame.CellVContinue = false;
        frame.CellHContinue = false;
        frame.CellRecord = -1;
        frame.CellEmitted = false;
        frame.CellHadDroppedText = false;

        // The blocks of one cell are one inline container, also when a table inside the cell holds them (MD-ESC-03), so only a cell of a real table starts the carry again.
        _cellState = new InlineRenderer.State { CellCarry = frame.IsFlat ? _cellState.CellCarry : Delims.None };
        if (!frame.IsFlat)
        {
            _cellHasText = false;
        }

        _cellBlockStarted = false;
        ResetPlain();
    }

    /// <summary>Reports <c>w:gridSpan</c> of the current cell.</summary>
    public void SetCellSpan(int columns) => Top.CellSpan = Math.Clamp(columns, 1, TableHeader.MaxColumns);

    /// <summary>Reports <c>w:vMerge</c> of the current cell.</summary>
    /// <param name="restart">Whether the merge restarts here. A cell that does not restart continues the merge above it (MD-TBL-03).</param>
    public void SetCellVerticalMerge(bool restart) => Top.CellVContinue = !restart;

    /// <summary>Reports <c>w:hMerge</c> of the current cell.</summary>
    /// <param name="restart">Whether the merge restarts here. A cell that does not restart folds into the cell before it (MD-TBL-03).</param>
    public void SetCellHorizontalMerge(bool restart) => Top.CellHContinue = !restart;

    /// <summary>Makes the current cell ready, so that its content can follow.</summary>
    /// <returns><see langword="true"/> when a vertical merge covers the cell. The reader then skips the content of the cell (MD-TBL-03).</returns>
    public bool BeginCellContent()
    {
        ref Frame frame = ref Top;
        EnsureCellReady(_count - 1);
        return frame.CellCovered;
    }

    /// <summary>Ends the current cell.</summary>
    public void EndCell()
    {
        int index = _count - 1;
        EnsureCellReady(index);
        FlushCellCode(index);
        ref Frame frame = ref _frames[index];
        if (frame.IsFlat)
        {
            FlatCellEnd(ref frame);
        }
        else
        {
            switch (frame.State)
            {
                case RealState.Buffering or RealState.Streaming:
                    BufferedCellEnd(ref frame);
                    break;
                case RealState.RowStreaming:
                    StreamCellEnd(ref frame);
                    break;
            }
        }

        frame.PrevCovered = frame.CellCovered;
        frame.HasPrevCell = !frame.RowDeleted;
        frame.CellOpen = false;
    }

    /// <summary>Ends the current row.</summary>
    public void EndRow()
    {
        int index = _count - 1;
        EnsureRowReady(index);
        ref Frame frame = ref _frames[index];
        if (frame.IsFlat)
        {
            FlatRowEnd(index);
        }
        else
        {
            switch (frame.State)
            {
                case RealState.Buffering or RealState.Streaming:
                    BufferedRowEnd(index);
                    break;
                case RealState.RowStreaming:
                    StreamRowEnd(index);
                    break;
                default:
                    UnwrappedRowEnd(ref frame);
                    break;
            }
        }

        frame.RowOpen = false;
    }

    /// <summary>Ends the table.</summary>
    public void EndTable()
    {
        int index = _count - 1;
        ref Frame frame = ref _frames[index];
        if (!frame.IsFlat)
        {
            FinishRealTable(index);
            _writer.ExitTable();
        }

        _count--;
    }

    /// <summary>Releases the pooled arrays.</summary>
    public void Dispose()
    {
        if (_frames.Length > 0)
        {
            ArrayPool<Frame>.Shared.Return(_frames);
        }

        _frames = [];
        _count = 0;
        _buffer.Dispose();
        _cellContent?.Dispose();
        _unit.Dispose();
        _pending.Dispose();
        _log.Dispose();
        ReleasePlain();
    }

    // The state of one open table.
    [StructLayout(LayoutKind.Auto)]
    private struct Frame
    {
        public bool IsFlat;
        public RealState State;
        public bool Candidate;

        // For a flat table: the index of the real frame below it.
        public int BaseIndex;

        public int GridColumns;

        // The number of columns of a table that is written row by row.
        public int Columns;
        public bool OpenedTable;

        // The number of blank rows at the end of a table that is written row by row. DocSight does not trim them, and anydoc does (MD-LIM-03).
        public int BlankRun;
        public int RowsStarted;
        public int RowsKept;
        public int DeletedRows;
        public bool HeaderMarkerOnFirstRow;

        // The width of the last row, in grid columns. A vertical merge continues only below a column that the row above covers.
        public int PrevWidth;

        // The current row.
        public bool RowOpen;
        public bool RowReady;
        public bool RowDeleted;
        public bool RowHeader;
        public bool RowWrapped;
        public int WrappedRows;
        public int RowRecord;
        public int LeadingFill;
        public int TrailingFill;
        public int Column;
        public int CellsInRow;
        public bool HasPrevCell;
        public bool PrevCovered;
        public int PrevCellRecord;
        public int PrevCellStart;

        // The current cell.
        public bool CellOpen;
        public bool CellReady;
        public bool CellCovered;
        public bool CellContinues;
        public bool CellVContinue;
        public bool CellHContinue;
        public int CellSpan;
        public int CellRecord;

        // Whether text of the cell is already in a unit or in an earlier part of the arena.
        public bool CellEmitted;
        public bool CellHadDroppedText;

        // A flat table: where the current cell starts in the arena, and the line of the current row.
        public int CellStart;
        public int LineStart;
        public bool LineHasBreak;
        public bool LineAny;
        public int Slots;

        // Columns that the last cell covers. They are written when the next cell is known, because a merged cell can still extend it.
        public int PendingExtra;

        // A table that is written cell by cell: the slots written so far, and what the last column holds.
        public int StreamSlots;
        public bool CellFold;
        public bool CellIsLastColumn;
        public bool LastColumnHasText;
    }
}
