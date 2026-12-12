using System.Runtime.InteropServices;

namespace DocSight.Internal.Tables;

/// <summary>
/// Places the cells of the rows of one table on grid columns and on output slots (MD-TBL-03, MD-LIM-03). A pipe table row and a row of a
/// nested table use the same placement. Only the bytes that the caller writes for a slot are different.
/// </summary>
/// <remarks>
/// <para>
/// The cursor has two parts. The grid part follows the grid columns and the merges. Call <see cref="BeginRow"/>, then
/// <see cref="StartRow"/> when the row properties are known, then <see cref="EnterCell"/> once for each cell, and <see cref="EndRow"/>.
/// <see cref="EnterCell"/> decides whether a cell continues a horizontal merge or is covered by a vertical merge. A vertical merge covers a
/// cell only below a column that holds a cell in the row before, so the grid part keeps those columns from one row to the next. A tracked
/// deleted row calls neither <see cref="StartRow"/> nor <see cref="EndRow"/>, so the row before it stays the row before for the next row.
/// </para>
/// <para>
/// The slot part follows what the caller writes: one slot for each grid column, up to a slot limit. Call <see cref="StartSlots"/> (or
/// <see cref="StartRow"/>), then <see cref="PlaceSlot"/> for each cell, and <see cref="EndSlots"/>. Each call returns the number of empty
/// slots to write first. The covered columns of a cell are written as empty slots only when the next cell or the end of the row is known,
/// because a horizontal merge continuation can still join the cell. A cell that has no slot left folds into the last slot, and the caller
/// writes its text there, after a <c>&lt;br&gt;</c> when <see cref="SlotPlacement.AfterText"/> is set.
/// </para>
/// <para>
/// The slot part can start again in the middle of a row with <see cref="StartSlots"/>, when the caller writes the cells that it buffered so
/// far. The grid part does not change then. A caller that writes buffered rows, such as <see cref="TableFormatter"/>, uses only the slot
/// part: <see cref="StartRow"/> and the slot calls. The cursor caps column numbers at a large value, so a hostile span cannot overflow them.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Auto)]
internal struct RowCursor
{
    private const int ColumnCap = 1 << 24;

    // The grid columns that hold a cell in the row before: after gridBefore and before gridAfter.
    private int _prevStart;
    private int _prevEnd;

    private int _leadingFill;
    private int _column;
    private bool _hasPrevCell;
    private bool _prevCovered;
    private int _originSpan;

    private int _slotLimit;
    private int _slots;
    private int _pendingEmpty;
    private bool _slotHasText;

    /// <summary>Gets the number of slots that the calls so far asked the caller to write, empty slots included.</summary>
    public readonly int Slots => _slots;

    /// <summary>
    /// Gets the span of the cell that the last horizontal merge started, with the spans of its continuations, at most
    /// <see cref="TableHeader.MaxColumns"/>.
    /// </summary>
    public readonly int OriginSpan => _originSpan;

    /// <summary>Gets the number of grid columns of the row so far, with <paramref name="trailingFill"/> added, at most <see cref="TableHeader.MaxColumns"/>.</summary>
    public readonly int Width(int trailingFill) => Math.Min(Saturate(_column, trailingFill), TableHeader.MaxColumns);

    /// <summary>Starts a row. Until <see cref="StartRow"/>, cells start at column 0. A deleted row stays there.</summary>
    public void BeginRow()
    {
        _leadingFill = 0;
        _column = 0;
        _hasPrevCell = false;
        _prevCovered = false;
        _pendingEmpty = 0;
    }

    /// <summary>Places the first cell of the row after <paramref name="leadingFill"/> columns, and starts the slots of the row.</summary>
    /// <param name="leadingFill">The <c>gridBefore</c> of the row.</param>
    /// <param name="slotLimit">The number of slots of the row. A caller that writes no slots passes 0.</param>
    /// <returns>The number of empty slots to write for <paramref name="leadingFill"/>.</returns>
    public int StartRow(int leadingFill, int slotLimit)
    {
        _leadingFill = leadingFill;
        _column = leadingFill;
        return StartSlots(slotLimit);
    }

    /// <summary>Starts the slots of the current row again. The grid columns of the cells do not change.</summary>
    /// <returns>The number of empty slots to write for the <c>gridBefore</c> of the row.</returns>
    public int StartSlots(int slotLimit)
    {
        _slotLimit = slotLimit;
        _slots = 0;
        _pendingEmpty = 0;
        _slotHasText = false;
        return TakeSlots(_leadingFill);
    }

    /// <summary>Places the next cell of the row on the grid, and decides how the merges of the cell apply to it.</summary>
    /// <param name="span">The <c>gridSpan</c> of the cell.</param>
    /// <param name="hContinue">The cell has <c>hMerge</c> without restart.</param>
    /// <param name="vContinue">The cell has <c>vMerge</c> without restart.</param>
    /// <param name="rowDeleted">The row is a tracked deletion. A cell of a deleted row is not a cell before for a merge.</param>
    public CellEntry EnterCell(int span, bool hContinue, bool vContinue, bool rowDeleted)
    {
        // A continuation joins the cell before it, unless a vertical merge covers that cell: then there is no text to join.
        bool continues = hContinue && _hasPrevCell && !_prevCovered;
        bool covered = !continues && vContinue && _column >= _prevStart && _column < _prevEnd;
        var entry = new CellEntry(_column, continues, covered);
        _originSpan = continues ? Math.Min(_originSpan + span, TableHeader.MaxColumns) : span;
        _column = Saturate(_column, span);
        _hasPrevCell = !rowDeleted;
        _prevCovered = covered;
        return entry;
    }

    /// <summary>Ends the row. The columns that hold its cells decide which cells of the next row a vertical merge covers.</summary>
    public void EndRow()
    {
        _prevStart = _leadingFill;
        _prevEnd = Math.Min(_column, TableHeader.MaxColumns);
    }

    /// <summary>Places the next cell on a slot.</summary>
    /// <param name="span">The number of grid columns of the cell.</param>
    /// <param name="continues">
    /// The cell continues a horizontal merge. It joins the slot of the cell before it, and its columns wait as covered columns.
    /// </param>
    public SlotPlacement PlaceSlot(int span, bool continues)
    {
        if (continues)
        {
            _pendingEmpty = Math.Min(_pendingEmpty + span, TableHeader.MaxColumns);
            return new SlotPlacement(SlotKind.Joined, 0, afterText: false);
        }

        int empty = TakeSlots(_pendingEmpty);
        _pendingEmpty = 0;
        if (_slots >= _slotLimit)
        {
            return new SlotPlacement(SlotKind.Fold, empty, _slotHasText);
        }

        _slots++;
        _slotHasText = false;
        _pendingEmpty = span - 1;
        return new SlotPlacement(SlotKind.Slot, empty, afterText: false);
    }

    /// <summary>Records that the caller wrote text to the slot of the current cell.</summary>
    public void MarkText() => _slotHasText = true;

    /// <summary>Ends the slots of the row.</summary>
    /// <param name="trailingFill">The <c>gridAfter</c> of the row.</param>
    /// <param name="pad">Whether the row fills every slot up to the slot limit, as a pipe table row does.</param>
    /// <returns>The number of empty slots to write.</returns>
    public int EndSlots(int trailingFill, bool pad)
    {
        int empty = TakeSlots(_pendingEmpty);
        _pendingEmpty = 0;
        empty += TakeSlots(trailingFill);
        if (pad)
        {
            empty += TakeSlots(_slotLimit - _slots);
        }

        return empty;
    }

    private int TakeSlots(int count)
    {
        int take = Math.Max(Math.Min(count, _slotLimit - _slots), 0);
        if (take > 0)
        {
            _slots += take;
            _slotHasText = false;
        }

        return take;
    }

    private static int Saturate(int column, int add) => (int)Math.Min((long)column + add, ColumnCap);
}
