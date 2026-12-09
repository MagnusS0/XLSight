using System.Buffers;
using System.Text;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Markdown;

/// <summary>
/// A growable pooled byte buffer where the writer assembles one flush unit before it offers the
/// unit to the output gate. Escaping can make text several times longer, so the buffer grows on
/// demand. The input caps bound the growth.
/// </summary>
internal sealed class UnitBuffer : IDisposable
{
    private byte[] _data = ArrayPool<byte>.Shared.Rent(4096);

    /// <summary>Gets or sets the tally that counts the markup and the literal delimiters written to this buffer, or <see langword="null"/> outside the diagnostics path.</summary>
    public MarkupTally? Tally { get; set; }

    public int Length { get; private set; }

    public ReadOnlySpan<byte> Written => _data.AsSpan(0, Length);

    public void Clear() => Length = 0;

    public void Write(ReadOnlySpan<byte> bytes)
    {
        Ensure(bytes.Length);
        bytes.CopyTo(_data.AsSpan(Length));
        Length += bytes.Length;
    }

    public void WriteByte(byte value)
    {
        Ensure(1);
        _data[Length++] = value;
    }

    public void WriteSpaces(int count)
    {
        Ensure(count);
        _data.AsSpan(Length, count).Fill((byte)' ');
        Length += count;
    }

    public void Write(Rune rune)
    {
        Ensure(4);
        Length += rune.EncodeToUtf8(_data.AsSpan(Length));
    }

    public void Shrink(int count) => Length -= count;

    /// <summary>Appends <paramref name="count"/> zero bytes, for the caller to overwrite with <see cref="Overwrite"/>.</summary>
    public void Reserve(int count)
    {
        Ensure(count);
        Length += count;
    }

    public void Overwrite(int offset, ReadOnlySpan<byte> bytes) => bytes.CopyTo(_data.AsSpan(offset));

    /// <summary>Removes trailing white space, but never below <paramref name="floor"/> bytes.</summary>
    /// <returns>The number of bytes removed.</returns>
    public int TrimEndWhiteSpace(int floor)
    {
        if (Length <= floor)
        {
            return 0;
        }

        int end = floor + Utf8WhiteSpace.LastIndexOfNonWhiteSpaceEnd(_data.AsSpan(floor, Length - floor));
        int removed = Length - end;
        Length = end;
        return removed;
    }

    public void Dispose()
    {
        PooledArray.Release(ref _data);
        Length = 0;
    }

    private void Ensure(int extra) => PooledArray.EnsureCapacity(ref _data, Length + extra, Length);
}
