namespace DocSight.Internal.Tables;

// A row that is larger than the table buffer, written cell block by cell block (MD-LIM-03).
//
// The writer keeps the bytes that come before the next block in the pending buffer: the start of the row, the closing of the cell before,
// and the opening of the cell. A block goes out together with these bytes. A cell that has no block adds only to the pending buffer. A cut
// after a block leaves a cell open, and the gate closes it (MD-DOC-06).
internal sealed partial class TableWriter
{
    private void StreamRowStart(ref Frame frame)
    {
        _pending.Clear();
        _pending.WriteByte((byte)'|');
        frame.Column = 0;
        frame.StreamSlots = 0;
        frame.PendingExtra = 0;
        frame.CellEmitted = false;
        StreamEmptySlots(ref frame, frame.LeadingFill);
        frame.Column = frame.LeadingFill;
    }

    private void StreamEmptySlots(ref Frame frame, int count)
    {
        int inside = Math.Clamp(Math.Min(count, frame.Columns - frame.StreamSlots), 0, TableHeader.MaxColumns);
        for (int i = 0; i < inside; i++)
        {
            _pending.Write("  |"u8);
        }

        frame.StreamSlots += inside;
    }

    // Starts a cell of the row. A cell past the last column, and a cell that continues a horizontal merge, join the cell before them.
    private void StreamCellBegin(int index)
    {
        ref Frame frame = ref _frames[index];
        frame.CellsInRow += frame.CellContinues ? 0 : 1;
        StreamCellOpen(ref frame, frame.CellSpan, frame.CellCovered, frame.CellContinues);
    }

    private void StreamCellOpen(ref Frame frame, int span, bool covered, bool continues)
    {
        _ = covered;
        if (continues)
        {
            _pending.Shrink(2);
            frame.PendingExtra += span;
            frame.Column = Saturate(frame.Column, span);
            return;
        }

        StreamEmptySlots(ref frame, frame.PendingExtra);
        frame.PendingExtra = 0;
        frame.CellEmitted = false;
        frame.CellFold = frame.StreamSlots >= frame.Columns;
        if (frame.CellFold)
        {
            // The cell has no column of its own, so its text joins the text of the last column (MD-LIM-03).
            _pending.Shrink(2);
            frame.CellEmitted = frame.LastColumnHasText;
            frame.CellIsLastColumn = true;
        }
        else
        {
            _pending.WriteByte((byte)' ');
            frame.StreamSlots++;
            frame.CellIsLastColumn = frame.StreamSlots == frame.Columns;
        }

        frame.Column = Saturate(frame.Column, span);
    }

    private void StreamCellEnd(ref Frame frame) => StreamCellClose(ref frame, frame.CellSpan, frame.CellContinues);

    private void StreamCellClose(ref Frame frame, int span, bool continues)
    {
        _pending.Write(" |"u8);
        if (!frame.CellFold && !continues)
        {
            frame.PendingExtra += span - 1;
        }
    }

    // Writes one block of the current cell, with the pending bytes before it.
    private bool StreamBlock(ref Frame frame, ReadOnlySpan<byte> text, bool startsBlock)
    {
        if (text.IsEmpty)
        {
            return true;
        }

        BeginUnit();
        _unit.Write(_pending.Written);
        _pending.Clear();
        if (startsBlock && frame.CellEmitted)
        {
            _unit.Write("<br>"u8);
        }

        _unit.Write(text);
        frame.CellEmitted = true;
        if (frame.CellIsLastColumn)
        {
            frame.LastColumnHasText = true;
        }

        return SubmitUnit(ref frame, endsLine: false, opensCell: true);
    }

    // Ends the row: the missing cells and the closing of the row.
    private void StreamRowEnd(int index)
    {
        ref Frame frame = ref _frames[index];
        StreamEmptySlots(ref frame, frame.PendingExtra);
        frame.PendingExtra = 0;
        StreamEmptySlots(ref frame, frame.TrailingFill);
        StreamEmptySlots(ref frame, frame.Columns - frame.StreamSlots);
        _pending.WriteByte((byte)'\n');
        BeginUnit();
        _unit.Write(_pending.Written);
        _pending.Clear();
        SubmitUnit(ref frame, endsLine: true, opensCell: false);
        _buffer.Clear();
        frame.State = RealState.Streaming;
        frame.RowRecord = -1;
        frame.CellRecord = -1;
        frame.RowsKept++;
        frame.BlankRun = 0;
        frame.WrappedRows += frame.RowWrapped ? 1 : 0;
        frame.PrevWidth = Math.Min(Saturate(frame.Column, frame.TrailingFill), TableHeader.MaxColumns);
        frame.LastColumnHasText = false;
    }
}
