using System.Buffers;
using System.Text;
using DocSight.Internal.Diagnostics;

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

    /// <summary>Gets the number of bytes written.</summary>
    public int Length { get; private set; }

    /// <summary>Gets the bytes written.</summary>
    public ReadOnlySpan<byte> Written => _data.AsSpan(0, Length);

    /// <summary>Removes all bytes.</summary>
    public void Clear() => Length = 0;

    /// <summary>Appends <paramref name="bytes"/>.</summary>
    public void Write(ReadOnlySpan<byte> bytes)
    {
        Ensure(bytes.Length);
        bytes.CopyTo(_data.AsSpan(Length));
        Length += bytes.Length;
    }

    /// <summary>Appends one byte.</summary>
    public void WriteByte(byte value)
    {
        Ensure(1);
        _data[Length++] = value;
    }

    /// <summary>Appends <paramref name="count"/> spaces.</summary>
    public void WriteSpaces(int count)
    {
        Ensure(count);
        _data.AsSpan(Length, count).Fill((byte)' ');
        Length += count;
    }

    /// <summary>Appends a rune as UTF-8.</summary>
    public void Write(Rune rune)
    {
        Ensure(4);
        Length += rune.EncodeToUtf8(_data.AsSpan(Length));
    }

    /// <summary>Removes the last <paramref name="count"/> bytes.</summary>
    public void Shrink(int count) => Length -= count;

    /// <summary>Appends <paramref name="count"/> zero bytes, for the caller to overwrite with <see cref="Overwrite"/>.</summary>
    public void Reserve(int count)
    {
        Ensure(count);
        Length += count;
    }

    /// <summary>Overwrites bytes that were written earlier.</summary>
    public void Overwrite(int offset, ReadOnlySpan<byte> bytes) => bytes.CopyTo(_data.AsSpan(offset));

    /// <summary>Removes trailing white space, but never below <paramref name="floor"/> bytes.</summary>
    /// <returns>The number of bytes removed.</returns>
    public int TrimEndWhiteSpace(int floor)
    {
        int removed = 0;
        while (Length > floor)
        {
            ReadOnlySpan<byte> tail = _data.AsSpan(floor, Length - floor);
            if (Rune.DecodeLastFromUtf8(tail, out Rune rune, out int consumed) != OperationStatus.Done || !Rune.IsWhiteSpace(rune))
            {
                break;
            }

            Length -= consumed;
            removed += consumed;
        }

        return removed;
    }

    /// <summary>Returns the array to the pool.</summary>
    public void Dispose()
    {
        byte[] data = _data;
        _data = [];
        Length = 0;
        if (data.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(data);
        }
    }

    private void Ensure(int extra)
    {
        if (Length + extra <= _data.Length)
        {
            return;
        }

        byte[] larger = ArrayPool<byte>.Shared.Rent(Math.Max(_data.Length * 2, Length + extra));
        _data.AsSpan(0, Length).CopyTo(larger);
        ArrayPool<byte>.Shared.Return(_data);
        _data = larger;
    }
}
