using DocSight.Internal.Diagnostics;

namespace DocSight.Internal.Markdown;

/// <summary>
/// Renders paragraphs and headings to flush units, separates the blocks, assigns block ordinals,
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
/// is one block: until tables have their own rendering, the first paragraph written inside a table
/// carries the table's ordinal and later paragraphs of that table carry none.
/// </para>
/// </remarks>
internal sealed class MarkdownBlockWriter : IDisposable
{
    // Room before the body of a unit for the blank line and the heading marker, so they are written without moving the body.
    private const int Headroom = 8;

    private readonly OutputGate _gate;
    private readonly InlineRenderer _renderer = new();
    private readonly UnitBuffer _unit = new();

    private InlineRenderer.State _state;
    private bool _blockStarted;
    private int _nextOrdinal;
    private int _tableDepth;
    private bool _tableCounted;

    /// <summary>Creates a writer.</summary>
    /// <param name="gate">The gate that receives the units.</param>
    public MarkdownBlockWriter(OutputGate gate)
    {
        _gate = gate;
    }

    /// <summary>Gets the number of blocks written so far.</summary>
    public int BlockCount => _nextOrdinal;

    /// <summary>Marks the start of a table. Blocks inside the table share the table's single ordinal.</summary>
    public void EnterTable() => _tableDepth++;

    /// <summary>Marks the end of a table.</summary>
    public void ExitTable()
    {
        if (_tableDepth > 0 && --_tableDepth == 0)
        {
            _tableCounted = false;
        }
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
        int last = buffer.ItemCount - 1;
        int pieceItems;
        if (!itemCapReached && buffer.StartOf(last) == 0)
        {
            // The last item is still growing and no text comes before it, so the piece ends inside that item:
            // after its last white space, or at the end of the buffer when it has none.
            int boundary = buffer.LastWhiteSpaceBoundary(last);
            if (boundary > 0)
            {
                buffer.SplitItem(last, boundary);
            }

            pieceItems = last + 1;
        }
        else
        {
            // The last item is still growing, so it stays in the buffer. The piece ends at the last item boundary
            // that no link text spans. When link text spans them all, the link is split: the piece closes it and the
            // next piece opens it again.
            int complete = itemCapReached ? buffer.ItemCount : last;
            int outsideLink = buffer.LastBoundaryOutsideLink(complete);
            pieceItems = outsideLink > 0 ? outsideLink : complete;
        }

        bool written = WritePiece(buffer, pieceItems, info, isLast: endsBlock);
        buffer.RemovePrefix(pieceItems);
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

    /// <summary>Releases pooled arrays.</summary>
    public void Dispose()
    {
        _renderer.Dispose();
        _unit.Dispose();
    }

    private bool WritePiece(InlineBuffer buffer, int itemCount, in ParagraphInfo info, bool isLast)
    {
        InlineContext context = info.HeadingLevel > 0 ? InlineContext.Heading : InlineContext.Block;
        _unit.Clear();
        _unit.Reserve(Headroom);
        _renderer.Render(buffer, itemCount, isLast && itemCount == buffer.ItemCount, context, ref _state, _unit);
        int trimmed = _unit.TrimEndWhiteSpace(Headroom);
        int bodyLength = _unit.Length - Headroom;
        if (bodyLength == 0 && !(isLast && _blockStarted))
        {
            return true;
        }

        if (!isLast && trimmed > 0 && _state.LineHasContent)
        {
            _state.PendingSpace = true;
        }

        int firstByte = Headroom;
        long blockOffset = _gate.Position;
        if (!_blockStarted)
        {
            firstByte = WriteHeader(info);
            blockOffset += _gate.Position > 0 ? 1 : 0;
        }

        if (isLast)
        {
            _unit.WriteByte((byte)'\n');
        }

        ReadOnlySpan<byte> unit = _unit.Written[firstByte..];
        BlockStart? start = _blockStarted ? null : NextBlock(info, blockOffset);
        if (!_gate.Submit(unit, endsLine: isLast, start))
        {
            return false;
        }

        if (!_blockStarted)
        {
            _blockStarted = true;
            if (start is not null)
            {
                _nextOrdinal++;
            }
        }

        return true;
    }

    // Writes the blank line and the heading marker in the headroom before the body. Returns the offset of the first byte.
    private int WriteHeader(in ParagraphInfo info)
    {
        Span<byte> header = stackalloc byte[Headroom];
        int length = 0;
        if (_gate.Position > 0)
        {
            header[length++] = (byte)'\n';
        }

        if (info.HeadingLevel > 0)
        {
            int level = Math.Min(info.HeadingLevel, 6);
            header.Slice(length, level).Fill((byte)'#');
            length += level;
            header[length++] = (byte)' ';
        }

        int firstByte = Headroom - length;
        _unit.Overwrite(firstByte, header[..length]);
        return firstByte;
    }

    // Describes the block that starts here, or returns null for a paragraph inside a table that already has the table's ordinal.
    private BlockStart? NextBlock(in ParagraphInfo info, long offset)
    {
        BlockKind kind = info.HeadingLevel > 0 ? BlockKind.Heading : BlockKind.Paragraph;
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
}
