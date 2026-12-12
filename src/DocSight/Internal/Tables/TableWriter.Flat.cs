using System.Buffers;

namespace DocSight.Internal.Tables;

// A table in the cell of another table. DocSight writes each row as one line of the cell, with the text of the slots of the row joined by
// " / ". A slot is a grid column. Empty and covered slots stay in the line so that values keep their columns (MD-TBL-05). A row without text
// gives no line.
//
// The line grows at the end of the arena of the table buffer, after the text of the cell that holds the table. A line that has text
// becomes a block of that cell, and <br> separates it from the block before it. The line is already in place when the row ends,
// so the writer writes the <br> before the first slot.
internal sealed partial class TableWriter
{
    private static readonly SearchValues<byte> EntityNameBytes = SearchValues.Create("#0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"u8);

    private static ReadOnlySpan<byte> LineBreak => "<br>"u8;

    private static ReadOnlySpan<byte> SlotSeparator => " / "u8;

    private void FlatRowReady(int index)
    {
        ref Frame frame = ref _frames[index];
        frame.LineHasBreak = false;
        frame.LineAny = false;
        frame.Slots = 0;
        frame.PendingExtra = 0;
        frame.Column = frame.LeadingFill;
        bool needBreak = ParentCellHasContent(index);
        frame.LineStart = _buffer.ByteLength;
        if (needBreak)
        {
            if (!ArenaAppend(index, LineBreak))
            {
                return;
            }

            frame.LineHasBreak = true;
        }

        AppendEmptySlots(index, frame.LeadingFill);
    }

    // True when the cell that holds the table already has text in the arena. A cell that is written cell by cell holds none there.
    private bool ParentCellHasContent(int index)
    {
        ref Frame parent = ref _frames[index - 1];
        if (parent.IsFlat)
        {
            return _buffer.ByteLength > parent.CellStart || parent.CellEmitted;
        }

        return parent.State is RealState.Buffering or RealState.Streaming
            && parent.CellRecord >= 0
            && _buffer.ByteLength > _buffer.Cell(parent.CellRecord).Start;
    }

    private void FlatCellReady(int index)
    {
        ref Frame frame = ref _frames[index];
        int span = frame.CellSpan;
        if (frame.CellContinues)
        {
            // The cell continues the one before it. Its text follows the text of that cell, and the slots wait for the next cell.
            frame.CellStart = frame.PrevCellStart;
            frame.PendingExtra += span;
            frame.Column = Saturate(frame.Column, span);
            return;
        }

        int slotsBefore = frame.Slots;
        AppendEmptySlots(index, frame.PendingExtra);
        frame.PendingExtra = 0;
        if (frame.Slots >= TableHeader.MaxColumns)
        {
            // The cell is past the last column, so its text joins the last slot (MD-TBL-03). The last slot holds the cell before
            // unless empty slots followed that cell.
            if (frame.Slots > slotsBefore || frame.CellsInRow == 0)
            {
                frame.CellStart = _buffer.ByteLength;
                frame.CellEmitted = false;
            }

            frame.Column = Saturate(frame.Column, span);
            frame.CellsInRow++;
            return;
        }

        AppendSlotSeparator(index);
        frame.CellStart = _buffer.ByteLength;
        frame.CellEmitted = false;
        frame.Column = Saturate(frame.Column, span);
        frame.PendingExtra = span - 1;
        frame.CellsInRow++;
    }

    private static void FlatCellEnd(ref Frame frame) => frame.PrevCellStart = frame.CellStart;

    private void FlatRowEnd(int index)
    {
        ref Frame frame = ref _frames[index];
        if (frame.RowDeleted)
        {
            return;
        }

        AppendEmptySlots(index, frame.PendingExtra);
        frame.PendingExtra = 0;
        AppendEmptySlots(index, frame.TrailingFill);
        RecordOccupiedColumns(ref frame);
        frame.RowsKept++;
        if (Stopped)
        {
            return;
        }

        if (!frame.LineAny)
        {
            _buffer.TruncateBytes(frame.LineStart);
            return;
        }

        DeliverLine(index);
    }

    // The row has text. The line is a block of the cell that holds the table.
    private void DeliverLine(int index)
    {
        ref Frame frame = ref _frames[index];
        ref Frame parent = ref _frames[index - 1];
        int lineText = frame.LineStart + (frame.LineHasBreak ? LineBreak.Length : 0);
        if (parent.IsFlat)
        {
            parent.LineAny = true;
            return;
        }

        switch (parent.State)
        {
            case RealState.Buffering or RealState.Streaming:
                if (parent.Candidate)
                {
                    // If the table turns out to be a layout container, its blocks are the content. A row of a nested table is a paragraph there.
                    if (!_writer.WriteRawParagraph(_buffer.Slice(lineText, _buffer.ByteLength - lineText)))
                    {
                        Stopped = true;
                        return;
                    }

                    AccountCapture(index - 1);
                    if (_frames[index - 1].State == RealState.Unwrapped)
                    {
                        _buffer.TruncateBytes(frame.LineStart);
                    }
                }

                break;
            case RealState.RowStreaming:
                StreamBlock(ref parent, _buffer.Slice(lineText, _buffer.ByteLength - lineText), startsBlock: true);
                _buffer.TruncateBytes(frame.LineStart);
                break;
            default:
                Stopped |= !_writer.WriteRawParagraph(_buffer.Slice(lineText, _buffer.ByteLength - lineText));

                _buffer.TruncateBytes(frame.LineStart);
                break;
        }
    }

    private void AppendSlotSeparator(int index)
    {
        ref Frame frame = ref _frames[index];
        if (frame.Slots >= TableHeader.MaxColumns)
        {
            return;
        }

        if (frame.Slots > 0)
        {
            ArenaAppend(index, SlotSeparator);
        }

        frame.Slots++;
    }

    private void AppendEmptySlots(int index, int count)
    {
        for (int i = 0; i < count && _frames[index].Slots < TableHeader.MaxColumns && !Stopped; i++)
        {
            AppendSlotSeparator(index);
        }
    }

    private bool FlatAppendText(int index, ReadOnlySpan<byte> text, bool startsBlock)
    {
        ref Frame frame = ref _frames[index];
        bool needBreak = startsBlock && (_buffer.ByteLength > frame.CellStart || frame.CellEmitted);
        if (needBreak && !ArenaAppend(index, LineBreak))
        {
            return false;
        }

        if (!ArenaAppend(index, text))
        {
            return false;
        }

        frame.LineAny = true;
        return true;
    }

    // Appends bytes to the arena for a flat table. Text that does not fit makes room in the table buffer first, and goes in whole when the
    // room is enough. The text is rendered Markdown, so a cut can fall inside its syntax: only a text larger than all the room that the
    // writer can free goes in parts, and the room for each part comes from writing out what the table already holds.
    private bool ArenaAppend(int flatIndex, ReadOnlySpan<byte> bytes)
    {
        int baseIndex = _frames[flatIndex].BaseIndex;
        int stalls = 0;
        long roomBefore = -1;
        while (!bytes.IsEmpty && !Stopped)
        {
            long room = Math.Max(_buffer.MaxBytes - _buffer.UsedBytes, 0);
            bool grew = room > roomBefore;
            int take = bytes.Length <= room ? bytes.Length
                : grew ? 0
                : CutPoint(bytes, (int)room);
            roomBefore = room;

            if (take > 0)
            {
                _buffer.Append(bytes[..take]);
                bytes = bytes[take..];
                stalls = 0;
                roomBefore = -1;
                if (bytes.IsEmpty)
                {
                    break;
                }
            }
            else if (!grew && ++stalls > 3)
            {
                // No call made room. This does not happen: a table that is written cell by cell has an empty buffer after a flush.
                return !Stopped;
            }

            if (!MakeRoom(baseIndex))
            {
                return false;
            }
        }

        return !Stopped;
    }

    // Where a text that does not fit in one piece is cut. The text is rendered Markdown, and a <br> joins the pieces. The cut never falls
    // inside a UTF-8 sequence. It also moves back before a construct that a <br> would break: an escape without its character, an HTML
    // tag such as <br> or an anchor, an entity, a run of delimiters, and a link or image whose destination is not closed. A construct
    // that starts the text is cut where the room ends, because the text has no earlier cut point.
    private static int CutPoint(ReadOnlySpan<byte> bytes, int limit)
    {
        if (limit >= bytes.Length)
        {
            return bytes.Length;
        }

        int take = limit;
        while (take > 0 && (bytes[take] & 0xC0) == 0x80)
        {
            take--;
        }

        // Moving back before one construct can land inside another, so the search repeats until the cut stays.
        int preferred = take;
        int previous;
        do
        {
            previous = preferred;
            preferred = BeforeOpenConstruct(bytes, preferred);
        }
        while (preferred > 0 && preferred != previous);

        return preferred > 0 ? preferred : take;
    }

    // Moves a cut back before the construct that it would split, if there is one.
    private static int BeforeOpenConstruct(ReadOnlySpan<byte> bytes, int cut)
    {
        while (cut > 0 && bytes[cut - 1] == (byte)'\\')
        {
            cut--;
        }

        byte next = bytes[cut];
        if (next is (byte)'*' or (byte)'_' or (byte)'~')
        {
            while (cut > 0 && bytes[cut - 1] == next)
            {
                cut--;
            }
        }

        int tag = bytes[..cut].LastIndexOf((byte)'<');
        if (tag >= 0 && cut - tag <= 256 && (!bytes[tag..cut].Contains((byte)'>') || bytes[cut..].StartsWith("</"u8)))
        {
            // An open tag, or an element such as an anchor whose end tag follows.
            cut = tag;
        }

        int entity = bytes[..cut].LastIndexOf((byte)'&');
        if (entity >= 0 && cut - entity <= 32 && !bytes[(entity + 1)..cut].ContainsAnyExcept(EntityNameBytes))
        {
            cut = entity;
        }

        // The destination of a link starts at "](". A cut between "]" and "(" splits it too.
        int destination = bytes[..Math.Min(cut + 1, bytes.Length)].LastIndexOf("]("u8);
        if (destination > 0 && bytes[destination - 1] != (byte)'\\' && !bytes[destination..cut].Contains((byte)')'))
        {
            int open = destination;
            do
            {
                open = bytes[..open].LastIndexOf((byte)'[');
            }
            while (open > 0 && bytes[open - 1] == (byte)'\\');

            cut = open > 0 && bytes[open - 1] == (byte)'!' ? open - 1 : Math.Max(open, 0);
        }

        return cut;
    }

    // The table buffer is full of text of a nested table, and nothing else can go out. DocSight writes the line that is open as a block now,
    // and the rest of the line follows as another block.
    private bool DegradeFlush(int index)
    {
        if (index + 1 >= _count || !_frames[index + 1].IsFlat)
        {
            return true;
        }

        ref Frame baseFrame = ref _frames[index];
        ref Frame nested = ref _frames[index + 1];
        int start = nested.RowOpen && nested.RowReady && !nested.RowDeleted
            ? nested.LineStart + (nested.LineHasBreak ? LineBreak.Length : 0)
            : _buffer.ByteLength;
        ReadOnlySpan<byte> text = _buffer.Slice(start, _buffer.ByteLength - start);
        bool written = true;
        if (!text.IsEmpty)
        {
            written = baseFrame.State == RealState.RowStreaming
                ? StreamBlock(ref baseFrame, text, startsBlock: true)
                : _writer.WriteRawParagraph(text);
        }

        _buffer.TruncateBytes(start);
        for (int i = index + 1; i < _count; i++)
        {
            ref Frame frame = ref _frames[i];
            frame.LineStart = start;
            frame.CellStart = start;
            frame.PrevCellStart = start;
            frame.LineHasBreak = false;
            frame.CellEmitted = true;
        }

        Stopped |= !written;

        return written;
    }
}
