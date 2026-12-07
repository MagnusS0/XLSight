namespace DocSight.Internal.Markdown;

/// <summary>
/// The names of bookmarks that wait for the next paragraph of their container: bookmarks outside a
/// paragraph, and bookmarks of a paragraph that has no other visible content (MD-LNK-04).
/// </summary>
/// <remarks>
/// The store holds at most <see cref="CapacityBytes"/> bytes of names. When a name does not fit, the
/// oldest names are dropped first.
/// </remarks>
internal sealed class PendingAnchors
{
    /// <summary>The most bytes of names, with a length prefix of two bytes for each name.</summary>
    public const int CapacityBytes = 1024;

    private readonly byte[] _data = new byte[CapacityBytes];
    private int _length;

    /// <summary>Gets a value indicating whether the store holds no names.</summary>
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

        while (_length + needed > CapacityBytes)
        {
            int first = (_data[0] << 8) | _data[1];
            int drop = first + 2;
            _data.AsSpan(drop, _length - drop).CopyTo(_data);
            _length -= drop;
        }

        _data[_length] = (byte)(name.Length >> 8);
        _data[_length + 1] = (byte)name.Length;
        name.CopyTo(_data.AsSpan(_length + 2));
        _length += needed;
    }

    /// <summary>Adds every name to a paragraph buffer as an anchor at its current position, and forgets the names.</summary>
    /// <param name="buffer">The paragraph buffer.</param>
    public void MoveTo(InlineBuffer buffer)
    {
        int position = 0;
        while (position < _length)
        {
            int length = (_data[position] << 8) | _data[position + 1];
            buffer.AppendAnchor(_data.AsSpan(position + 2, length));
            position += length + 2;
        }

        _length = 0;
    }

    /// <summary>Forgets all names.</summary>
    public void Clear() => _length = 0;
}
