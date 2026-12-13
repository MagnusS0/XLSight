namespace DocSight.Internal.Markdown;

/// <summary>
/// The names of bookmarks that wait for the next paragraph of their container: bookmarks outside a
/// paragraph, and bookmarks of a paragraph that has no other visible content (MD-LNK-04).
/// </summary>
/// <remarks>
/// The store holds at most <see cref="CapacityBytes"/> bytes of names. When a name does not fit, the
/// oldest names are dropped first. It allocates its bytes when the first name arrives.
/// </remarks>
internal sealed class PendingAnchors
{
    /// <summary>The most bytes of names, with a length prefix of two bytes for each name.</summary>
    public const int CapacityBytes = 1024;

    private byte[]? _data;
    private int _length;

    public bool IsEmpty => _length == 0;

    /// <summary>Adds a name.</summary>
    /// <param name="name">The bookmark name. A name longer than the capacity is dropped.</param>
    public void Add(ReadOnlySpan<byte> name)
    {
        int needed = name.Length + 2;
        if (name.IsEmpty || needed > CapacityBytes)
        {
            return;
        }

        byte[] data = _data ??= new byte[CapacityBytes];
        while (_length + needed > CapacityBytes)
        {
            int first = (data[0] << 8) | data[1];
            int drop = first + 2;
            data.AsSpan(drop, _length - drop).CopyTo(data);
            _length -= drop;
        }

        data[_length] = (byte)(name.Length >> 8);
        data[_length + 1] = (byte)name.Length;
        name.CopyTo(data.AsSpan(_length + 2));
        _length += needed;
    }

    /// <summary>Adds every name to a paragraph buffer as an anchor at its current position, and forgets the names.</summary>
    /// <param name="buffer">The paragraph buffer.</param>
    public void MoveTo(InlineBuffer buffer)
    {
        if (_data is not byte[] data)
        {
            return;
        }

        int position = 0;
        while (position < _length)
        {
            int length = (data[position] << 8) | data[position + 1];
            buffer.AppendAnchor(data.AsSpan(position + 2, length));
            position += length + 2;
        }

        _length = 0;
    }

    public void Clear() => _length = 0;
}
