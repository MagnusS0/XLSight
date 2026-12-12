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
        frame.CellEmitted = false;
        StreamEmptySlots(frame.Cursor.StartSlots(frame.Columns));
    }

    private void StreamEmptySlots(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _pending.Write("  |"u8);
        }
    }

    // Starts a cell of the row. A cell past the last column, and a cell that continues a horizontal merge, join the cell before them.
    private void StreamCellBegin(int index)
    {
        ref Frame frame = ref _frames[index];
        frame.CellsInRow += frame.CellContinues ? 0 : 1;
        StreamCellOpen(ref frame, frame.CellSpan, frame.CellContinues);
    }

    private void StreamCellOpen(ref Frame frame, int span, bool continues)
    {
        SlotPlacement placement = frame.Cursor.PlaceSlot(span, continues);
        if (placement.Kind == SlotKind.Joined)
        {
            _pending.Shrink(2);
            return;
        }

        StreamEmptySlots(placement.EmptyBefore);
        if (placement.Kind == SlotKind.Fold)
        {
            // The cell has no column of its own, so its text joins the text of the last column (MD-LIM-03).
            _pending.Shrink(2);
            frame.CellEmitted = placement.AfterText;
        }
        else
        {
            _pending.WriteByte((byte)' ');
            frame.CellEmitted = false;
        }
    }

    private void StreamCellClose() => _pending.Write(" |"u8);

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
        frame.Cursor.MarkText();

        return SubmitUnit(ref frame, endsLine: false, opensCell: true);
    }

    // Ends the row: the missing cells and the closing of the row.
    private void StreamRowEnd(int index)
    {
        ref Frame frame = ref _frames[index];
        StreamEmptySlots(frame.Cursor.EndSlots(frame.TrailingFill, pad: true));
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
        frame.Cursor.EndRow();
    }
}
