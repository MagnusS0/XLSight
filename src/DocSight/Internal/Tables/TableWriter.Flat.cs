using System.Buffers;
using System.Runtime.InteropServices;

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
        int leading = frame.Cursor.StartRow(frame.LeadingFill, TableHeader.MaxColumns);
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

        AppendSlots(index, leading);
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
        SlotPlacement placement = frame.Cursor.PlaceSlot(frame.CellSpan, frame.CellContinues);
        if (placement.Kind == SlotKind.Joined)
        {
            // The cell continues the one before it. Its text follows the text of that cell.
            frame.CellStart = frame.PrevCellStart;
            return;
        }

        AppendSlots(index, placement.EmptyBefore + (placement.Kind == SlotKind.Slot ? 1 : 0));
        if (placement.Kind == SlotKind.Slot || placement.EmptyBefore > 0 || frame.CellsInRow == 0)
        {
            // A cell that folds into the last slot (MD-TBL-03) continues the text of the cell before it, unless empty slots followed that cell.
            frame.CellStart = _buffer.ByteLength;
            frame.CellEmitted = false;
        }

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

        AppendSlots(index, frame.Cursor.EndSlots(frame.TrailingFill, pad: false));
        frame.Cursor.EndRow();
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

    // Writes the last count slots that the cursor placed. Each slot after the first of the row starts with the separator.
    private void AppendSlots(int index, int count)
    {
        int first = _frames[index].Cursor.Slots - count;
        for (int slot = Math.Max(first, 1); slot < first + count && !Stopped; slot++)
        {
            ArenaAppend(index, SlotSeparator);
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

        // Moving back before one construct can land inside another, so the search repeats until the cut stays. The cut only moves back,
        // so each search continues where the one before it stopped: a cut reads each byte before it a bounded number of times.
        var marks = new CutMarks();
        int preferred = take;
        int previous;
        do
        {
            previous = preferred;
            preferred = BeforeOpenConstruct(bytes, preferred, ref marks);
        }
        while (preferred > 0 && preferred != previous);

        return preferred > 0 ? preferred : take;
    }

    // Moves a cut back before the construct that it would split.
    private static int BeforeOpenConstruct(ReadOnlySpan<byte> bytes, int cut, ref CutMarks marks)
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

        int tag = marks.TagStart.Before(bytes, cut);
        if (tag >= 0 && (marks.TagEnd.Before(bytes, cut) < tag || bytes[cut..].StartsWith("</"u8)))
        {
            // An open tag, or an element such as an anchor whose end tag follows.
            cut = tag;
        }

        int entityFloor = Math.Max(0, cut - 32);
        int entity = bytes[entityFloor..cut].LastIndexOf((byte)'&');
        if (entity >= 0 && !bytes[(entityFloor + entity + 1)..cut].ContainsAnyExcept(EntityNameBytes))
        {
            cut = entityFloor + entity;
        }

        // The destination of a link starts at "](". A cut between "]" and "(" splits it too.
        int destination = marks.DestinationStart.Before(bytes, cut);
        if (destination > 0 && bytes[destination - 1] != (byte)'\\' && marks.DestinationEnd.Before(bytes, cut) < destination)
        {
            int open = destination;
            do
            {
                open = marks.LinkTextStart.Before(bytes, open);
            }
            while (open > 0 && bytes[open - 1] == (byte)'\\');

            if (open >= 0)
            {
                cut = open > 0 && bytes[open - 1] == (byte)'!' ? open - 1 : open;
            }
        }

        return cut;
    }

    private enum CutMark : byte
    {
        // A '<' before a letter, '/', '!' or '?'. The escaper leaves any other '<' as text.
        TagStart,
        TagEnd,

        // The "](" that starts a link destination.
        DestinationStart,
        DestinationEnd,
        LinkTextStart,
    }

    // The searches of one cut, one for each mark.
    [StructLayout(LayoutKind.Auto)]
    private struct CutMarks()
    {
        public LastMark TagStart = new(CutMark.TagStart);
        public LastMark TagEnd = new(CutMark.TagEnd);
        public LastMark DestinationStart = new(CutMark.DestinationStart);
        public LastMark DestinationEnd = new(CutMark.DestinationEnd);
        public LastMark LinkTextStart = new(CutMark.LinkTextStart);
    }

    // Finds the last position of a mark before an end. The end of a cut only moves back, so a search starts where the search before it
    // stopped, and the bytes that one LastMark reads over all its calls are read once.
    [StructLayout(LayoutKind.Auto)]
    private struct LastMark(CutMark mark)
    {
        // No mark is in (_found, _end). _end is -1 before the first search.
        private int _end = -1;
        private int _found = -1;

        // The last index before end that starts the mark, or -1. The mark may continue at end.
        public int Before(ReadOnlySpan<byte> bytes, int end)
        {
            if (_end >= end && _found < end)
            {
                return _found;
            }

            int i = end - 1;
            while (i >= 0 && !Starts(bytes, i))
            {
                i--;
            }

            _end = end;
            _found = i;
            return i;
        }

        private readonly bool Starts(ReadOnlySpan<byte> bytes, int i) => mark switch
        {
            CutMark.TagStart => bytes[i] == (byte)'<' && (char.IsAsciiLetter((char)bytes[i + 1]) || bytes[i + 1] is (byte)'/' or (byte)'!' or (byte)'?'),
            CutMark.TagEnd => bytes[i] == (byte)'>',
            CutMark.DestinationStart => bytes[i] == (byte)']' && bytes[i + 1] == (byte)'(',
            CutMark.DestinationEnd => bytes[i] == (byte)')',
            _ => bytes[i] == (byte)'[',
        };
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
