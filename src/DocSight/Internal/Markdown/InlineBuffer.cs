using System.Buffers;
using System.Text;
using DocSight.Internal.Styles;

namespace DocSight.Internal.Markdown;

/// <summary>
/// The paragraph buffer: the cleaned, unescaped UTF-8 text of one paragraph and the items that
/// describe it. The driver fills it, and the block writer renders and empties it.
/// </summary>
/// <remarks>
/// <para>
/// Text that comes in with the same style as the last item extends that item, so the item
/// structure depends only on the runs of the document and never on how the input was chunked.
/// The text capacity and the item count are capped. When an append does not fit, the append
/// methods store what fits and the caller writes the buffer out in pieces (MD-LIM-02).
/// </para>
/// <para>A buffer is not thread safe. It rents its arrays from the shared array pool and returns them when disposed.</para>
/// </remarks>
internal sealed class InlineBuffer : IDisposable
{
    /// <summary>The most items that the buffer holds.</summary>
    public const int MaxItems = 4096;

    private const int InitialTextBytes = 16 * 1024;
    private const int InitialItems = 256;

    private readonly int _textCapacity;
    private byte[] _text;
    private InlineItem[] _items;
    private int _itemCount;

    /// <summary>Creates a buffer that holds at most <paramref name="textCapacity"/> bytes of text.</summary>
    /// <param name="textCapacity">The capacity in bytes. At least 16, so that any code point fits.</param>
    public InlineBuffer(int textCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(textCapacity, 16);
        _textCapacity = textCapacity;
        _text = ArrayPool<byte>.Shared.Rent(Math.Min(textCapacity, InitialTextBytes));
        _items = ArrayPool<InlineItem>.Shared.Rent(InitialItems);
    }

    /// <summary>Gets the number of bytes of text.</summary>
    public int TextLength { get; private set; }

    /// <summary>Gets the number of items.</summary>
    public int ItemCount => _itemCount;

    /// <summary>Gets the text of all items.</summary>
    public ReadOnlySpan<byte> Text => _text.AsSpan(0, TextLength);

    /// <summary>Gets the items.</summary>
    public ReadOnlySpan<InlineItem> Items => _items.AsSpan(0, _itemCount);

    /// <summary>Removes all items and text.</summary>
    public void Clear()
    {
        TextLength = 0;
        _itemCount = 0;
    }

    /// <summary>Appends text with a style. The text must be valid UTF-8.</summary>
    /// <param name="text">The cleaned text.</param>
    /// <param name="style">The emphasis of the text.</param>
    /// <param name="itemCapReached">
    /// Set when nothing was stored because the text starts a new item and the item cap is reached.
    /// When it is <see langword="false"/> and the return value is smaller than the text length, the text capacity is full.
    /// </param>
    /// <returns>
    /// The number of bytes stored. The count ends at a code point boundary, so a value below the
    /// text length means the buffer is full.
    /// </returns>
    public int AppendText(ReadOnlySpan<byte> text, RunToggles style, out bool itemCapReached)
    {
        itemCapReached = false;
        if (text.IsEmpty)
        {
            return 0;
        }

        bool extends = _itemCount > 0 && _items[_itemCount - 1].Kind == InlineKind.Text && _items[_itemCount - 1].Style == style;
        if (!extends && _itemCount == MaxItems)
        {
            itemCapReached = true;
            return 0;
        }

        int count = Math.Min(_textCapacity - TextLength, text.Length);
        if (count < text.Length)
        {
            // Never end a piece inside a multi-byte sequence: back up over continuation bytes.
            while (count > 0 && (text[count] & 0xC0) == 0x80)
            {
                count--;
            }
        }

        if (count == 0)
        {
            return 0;
        }

        EnsureTextCapacity(TextLength + count);
        text[..count].CopyTo(_text.AsSpan(TextLength));
        if (extends)
        {
            _items[_itemCount - 1].Length += count;
        }
        else
        {
            AddItem(new InlineItem { Start = TextLength, Length = count, Kind = InlineKind.Text, Style = style });
        }

        TextLength += count;
        return count;
    }

    /// <summary>Appends a hard break.</summary>
    /// <returns><see langword="false"/> when the item cap is reached.</returns>
    public bool AppendBreak()
    {
        if (_itemCount == MaxItems)
        {
            return false;
        }

        AddItem(new InlineItem { Start = TextLength, Length = 0, Kind = InlineKind.HardBreak });
        return true;
    }

    /// <summary>Gets the offset in the text where item <paramref name="index"/> starts, or the text length when the index is the item count.</summary>
    public int StartOf(int index) => index < _itemCount ? _items[index].Start : TextLength;

    /// <summary>Splits a text item into two items at <paramref name="offset"/> bytes into its text.</summary>
    /// <param name="index">The index of a text item.</param>
    /// <param name="offset">The split point, strictly inside the item and on a code point boundary.</param>
    public void SplitItem(int index, int offset)
    {
        InlineItem item = _items[index];
        AddItem(default);
        Array.Copy(_items, index + 1, _items, index + 2, _itemCount - index - 2);
        _items[index].Length = offset;
        _items[index + 1] = new InlineItem { Start = item.Start + offset, Length = item.Length - offset, Kind = InlineKind.Text, Style = item.Style };
    }

    /// <summary>Removes the first <paramref name="itemCount"/> items and the text before the next item.</summary>
    public void RemovePrefix(int itemCount)
    {
        int bytes = StartOf(itemCount);
        _text.AsSpan(bytes, TextLength - bytes).CopyTo(_text);
        TextLength -= bytes;
        _itemCount -= itemCount;
        for (int i = 0; i < _itemCount; i++)
        {
            _items[i] = _items[i + itemCount];
            _items[i].Start -= bytes;
        }
    }

    /// <summary>
    /// Finds where to split the text of one item so that the first part ends after the last white
    /// space of the item. The first part is never empty.
    /// </summary>
    /// <param name="index">The index of a text item.</param>
    /// <returns>The offset into the item's text, or 0 when the item has no white space after its first code point.</returns>
    public int LastWhiteSpaceBoundary(int index)
    {
        ReadOnlySpan<byte> text = _text.AsSpan(_items[index].Start, _items[index].Length);
        int boundary = 0;
        int position = 0;
        while (position < text.Length)
        {
            Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
            position += consumed;
            if (Rune.IsWhiteSpace(rune) && position < text.Length)
            {
                boundary = position;
            }
        }

        return boundary;
    }

    /// <summary>Returns the arrays to the pool.</summary>
    public void Dispose()
    {
        byte[] text = _text;
        InlineItem[] items = _items;
        _text = [];
        _items = [];
        TextLength = 0;
        _itemCount = 0;
        if (text.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(text);
        }

        if (items.Length > 0)
        {
            ArrayPool<InlineItem>.Shared.Return(items);
        }
    }

    private void AddItem(InlineItem item)
    {
        if (_itemCount == _items.Length)
        {
            InlineItem[] larger = ArrayPool<InlineItem>.Shared.Rent(Math.Min(MaxItems, _items.Length * 2));
            _items.AsSpan(0, _itemCount).CopyTo(larger);
            ArrayPool<InlineItem>.Shared.Return(_items);
            _items = larger;
        }

        _items[_itemCount++] = item;
    }

    private void EnsureTextCapacity(int needed)
    {
        if (needed <= _text.Length)
        {
            return;
        }

        byte[] larger = ArrayPool<byte>.Shared.Rent(Math.Min(_textCapacity, Math.Max(_text.Length * 2, needed)));
        _text.AsSpan(0, TextLength).CopyTo(larger);
        ArrayPool<byte>.Shared.Return(_text);
        _text = larger;
    }
}
