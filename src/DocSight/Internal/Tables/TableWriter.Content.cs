using System.Buffers;
using DocSight.Internal.Markdown;

namespace DocSight.Internal.Tables;

// The paragraphs of a cell (MD-TBL-05) and the plain text that header detection reads (MD-TBL-02).
internal sealed partial class TableWriter
{
    // The plain text of the current cell, for the summary of the cell.
    private byte[]? _plain;
    private int _plainLength;
    private int _plainChars;
    private bool _plainTruncated;
    private bool _plainNewline;
    private bool _plainNonParagraph;
    private bool _plainInBlock;
    private bool _plainAnyBlock;

    /// <summary>Writes the rest of a paragraph of the current cell and ends the paragraph.</summary>
    /// <param name="buffer">The paragraph buffer. The method empties it.</param>
    /// <param name="info">The paragraph.</param>
    /// <returns><see langword="false"/> when the gate refused a unit.</returns>
    public bool WriteParagraphEnd(InlineBuffer buffer, in ParagraphInfo info)
    {
        int index = _count - 1;
        EnsureCellReady(index);
        bool dual = IsDual(index);
        bool ok = AppendCellPiece(index, buffer, buffer.ItemCount, info, isLast: true);
        if (ok && dual && IsDualOrUnwrapped(index) && !(info.IsListItem && !buffer.HasVisibleContent()))
        {
            // The normal form of the paragraph: it goes to the log while the table may still be a layout container, and to the gate once it is one.
            // An empty list item has no normal form: its cell form writes nothing, and a layout container keeps that (MD-LST-10).
            ok = _writer.WriteParagraphEnd(buffer, info) && (_frames[index].State == RealState.Unwrapped || AccountCapture(index));
        }
        else
        {
            buffer.Clear();
        }

        if (!ok)
        {
            Stopped = true;
        }

        return ok;
    }

    /// <summary>Writes the part of a long paragraph of the current cell that is complete when the paragraph buffer is full.</summary>
    /// <param name="buffer">The full paragraph buffer.</param>
    /// <param name="info">The paragraph.</param>
    /// <param name="itemCapReached">Whether the buffer is full because it holds the most items.</param>
    /// <param name="endsBlock">Whether the piece ends its block.</param>
    /// <returns><see langword="false"/> when the gate refused a unit.</returns>
    public bool WriteOverflowPiece(InlineBuffer buffer, in ParagraphInfo info, bool itemCapReached, bool endsBlock)
    {
        int index = _count - 1;
        EnsureCellReady(index);
        bool dual = IsDual(index);
        int pieceItems = MarkdownBlockWriter.ChoosePieceItems(buffer, itemCapReached);
        bool ok = AppendCellPiece(index, buffer, pieceItems, info, isLast: endsBlock);
        if (ok && dual && IsDualOrUnwrapped(index))
        {
            ok = _writer.WriteNormalPiece(buffer, pieceItems, info, endsBlock) && (_frames[index].State == RealState.Unwrapped || AccountCapture(index));
        }

        buffer.RemovePrefix(pieceItems);
        if (!ok)
        {
            Stopped = true;
        }

        return ok;
    }

    // A paragraph goes to the cell and to the log of normal blocks while the table is a candidate for a layout container.
    private bool IsDual(int index) => !_frames[index].IsFlat && _frames[index].Candidate && _frames[index].State == RealState.Buffering;

    // After the cell form, the normal form is still wanted when the table is still a candidate, or when the cell form made it a layout container.
    private bool IsDualOrUnwrapped(int index) => _frames[index].Candidate || _frames[index].State == RealState.Unwrapped;

    private bool AppendCellPiece(int index, InlineBuffer buffer, int itemCount, in ParagraphInfo info, bool isLast)
    {
        ref Frame frame = ref _frames[index];
        if (Stopped || frame.CellCovered || frame.RowDeleted)
        {
            return !Stopped;
        }

        if (TracksPlainText(index))
        {
            GatherPlain(buffer, itemCount, info);
        }

        if (info.Block == BlockStyle.Code)
        {
            AppendCellCode(index, buffer, itemCount, isLast);
            _cellHasText = true;
            return !Stopped;
        }

        FlushCellCode(index);
        bool ok = true;
        // The text of the block follows a space (the start of the cell, a list marker) or the <br> that joins it to the block before it. A cell that is
        // flattened into another cell follows a line or a slot separator that this writer does not track, so it is not known there.
        _cellState.CellBefore = frame.IsFlat ? (byte)0 : _cellHasText && !info.IsListItem ? (byte)'>' : (byte)' ';
        ReadOnlySpan<byte> text = _writer.RenderCellPiece(buffer, itemCount, isLast, ref _cellState, bold: info.HeadingLevel > 0);
        if (!text.IsEmpty)
        {
            bool startsBlock = !_cellBlockStarted;
            ok = startsBlock && info.IsListItem
                ? AppendCellText(index, _writer.RenderCellMarker(info.ListItem!), startsBlock: true) && AppendCellText(index, text, startsBlock: false)
                : AppendCellText(index, text, startsBlock);
            _cellBlockStarted = true;
            _cellHasText = true;
        }

        SettleCellTally(index);
        if (isLast)
        {
            _cellState = new InlineRenderer.State { CellCarry = _cellState.CellCarry };
            _cellBlockStarted = false;
            _plainInBlock = false;
        }

        return ok;
    }

    // The counts of the cell text that was just rendered are part of the output when the text went into the table buffer or a flat line. A table that
    // turned out to be a layout container has dropped it (MD-TBL-08).
    private void SettleCellTally(int index)
    {
        if (_writer.Tally is not { } tally)
        {
            return;
        }

        ref Frame frame = ref _frames[index];
        if (frame.IsFlat || frame.State is RealState.Buffering or RealState.Streaming or RealState.RowStreaming)
        {
            tally.CommitPiece(nested: _writer.IsCapturing && index != _captureFrame);
        }
        else
        {
            tally.DropPiece();
        }
    }

    private bool AppendCellText(int index, ReadOnlySpan<byte> text, bool startsBlock)
    {
        if (_frames[index].IsFlat)
        {
            return FlatAppendText(index, text, startsBlock);
        }

        while (!Stopped)
        {
            ref Frame frame = ref _frames[index];
            switch (frame.State)
            {
                case RealState.Buffering or RealState.Streaming:
                    if (frame.CellRecord < 0)
                    {
                        return !Stopped;
                    }

                    bool needBreak = startsBlock && _buffer.ByteLength > _buffer.Cell(frame.CellRecord).Start;
                    if (_buffer.Fits(text.Length + (needBreak ? LineBreak.Length : 0)))
                    {
                        if (needBreak)
                        {
                            _buffer.Append(LineBreak);
                        }

                        _buffer.Append(text);
                        return true;
                    }

                    if (!MakeRoom(index))
                    {
                        return false;
                    }

                    break;
                case RealState.RowStreaming:
                    return StreamBlock(ref frame, text, startsBlock);
                default:
                    return true;
            }
        }

        return false;
    }

    // ---- Plain text for header detection ----

    // Only a table that is still buffered needs the plain text, and only its first rows: the header check reads 51 rows.
    private bool TracksPlainText(int index)
    {
        ref Frame frame = ref _frames[index];
        return !frame.IsFlat && frame.State == RealState.Buffering && frame.RowsKept < SampleRowsWithSummaries;
    }

    private void ResetPlain()
    {
        _plainLength = 0;
        _plainChars = 0;
        _plainTruncated = false;
        _plainNewline = false;
        _plainNonParagraph = false;
        _plainInBlock = false;
        _plainAnyBlock = false;
    }

    private void ReleasePlain()
    {
        if (_plain is not null)
        {
            ArrayPool<byte>.Shared.Return(_plain);
            _plain = null;
        }
    }

    // anydoc joins the blocks of a cell with a line end, and it counts an empty block too (<c>slot_text</c> in <c>src/shared/header.rs</c>).
    private void BeginPlainBlock()
    {
        if (_plainAnyBlock && _plainChars > 0)
        {
            AppendPlain("\n"u8);
            _plainNewline = true;
        }

        _plainAnyBlock = true;
    }

    private void GatherPlain(InlineBuffer buffer, int itemCount, in ParagraphInfo info)
    {
        if (!_plainInBlock)
        {
            BeginPlainBlock();
            _plainInBlock = true;
        }

        if (info.HeadingLevel > 0 || info.IsListItem || info.Block == BlockStyle.Math)
        {
            // A heading, a list item or a display equation is not a paragraph, so the cell has no plain text (MD-TBL-02).
            _plainNonParagraph = true;
        }

        ReadOnlySpan<InlineItem> items = buffer.Items;
        ReadOnlySpan<byte> text = buffer.Text;
        for (int i = 0; i < itemCount; i++)
        {
            if (items[i].Kind == InlineKind.Text)
            {
                AppendPlain(text.Slice(items[i].Start, items[i].Length));
            }
            else if (items[i].Kind is InlineKind.Image or InlineKind.Math)
            {
                AppendPlain(buffer.Aux.Slice(items[i].AuxStart, items[i].AuxLength));
            }
            else if (items[i].Kind == InlineKind.HardBreak)
            {
                AppendPlain("\n"u8);
                _plainNewline = true;
            }
        }
    }

    private void AppendPlain(ReadOnlySpan<byte> bytes)
    {
        _plain ??= ArrayPool<byte>.Shared.Rent(TableHeader.PlainPrefixBytes);
        foreach (byte b in bytes)
        {
            if ((b & 0xC0) != 0x80)
            {
                _plainChars++;
            }
        }

        int room = TableHeader.PlainPrefixBytes - _plainLength;
        int take = Math.Min(room, bytes.Length);
        while (take > 0 && take < bytes.Length && (bytes[take] & 0xC0) == 0x80)
        {
            take--;
        }

        bytes[..take].CopyTo(_plain.AsSpan(_plainLength));
        _plainLength += take;
        _plainTruncated |= take < bytes.Length;
    }

    private void SummarizePlain(ref CellRecord cell)
    {
        if (_plainNonParagraph || _plain is null)
        {
            cell.Kind = PlainKind.Blank;
            return;
        }

        cell.PlainChars = _plainChars;
        if (_plainNewline)
        {
            cell.Flags |= CellFlags.HasNewline;
        }

        TableHeader.Summarize(_plain.AsSpan(0, _plainLength), _plainTruncated, out PlainKind kind, out ulong hash);
        cell.Kind = kind;
        cell.PlainHash = hash;
    }
}
