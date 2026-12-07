using System.Buffers;
using System.Runtime.InteropServices;
using DocSight.Internal.Numbering;

namespace DocSight.Internal.Markdown;

/// <summary>
/// A pooled log of flush units that the block writer holds back instead of sending them to the output gate. The table writer
/// uses it to keep the first cell of a table that may turn out to be a layout container (MD-TBL-08). It replays the units to the
/// gate when the table is unwrapped, and drops them when the table is a data table.
/// </summary>
internal sealed class UnitLog : IDisposable
{
    private byte[] _bytes = [];
    private Entry[] _entries = [];

    /// <summary>The state of one logged unit.</summary>
    /// <param name="Offset">The offset of the unit in the byte store.</param>
    /// <param name="Length">The length of the unit in bytes.</param>
    /// <param name="EndsLine">Whether the unit ends with a line end.</param>
    /// <param name="StartsBlock">Whether a block starts in the unit.</param>
    /// <param name="BlockOffset">The output offset where the first byte of the block starts, after its blank line. Meaningful only when <paramref name="StartsBlock"/> is set.</param>
    /// <param name="HeadingLevel">The heading level of the block that starts here, or 0.</param>
    /// <param name="ListKind">The marker kind when the block that starts here is a list item, otherwise <see langword="null"/>.</param>
    /// <param name="Closing">The sequence that closes the construct that the unit leaves open, or <see langword="null"/> (<see cref="OutputGate.SetClosing"/>).</param>
    /// <param name="Style">The block style when a quote or a code block starts here, otherwise <see cref="BlockStyle.None"/>. A later paragraph of a quote starts no block.</param>
    [StructLayout(LayoutKind.Auto)]
    public readonly record struct Entry(int Offset, int Length, bool EndsLine, bool StartsBlock, long BlockOffset, int HeadingLevel, MarkerKind? ListKind, BlockStyle Style, byte[]? Closing);

    /// <summary>Gets the number of logged bytes.</summary>
    public int Length { get; private set; }

    /// <summary>Gets the number of logged units.</summary>
    public int Count { get; private set; }

    /// <summary>Gets the unit at <paramref name="index"/>.</summary>
    public Entry this[int index] => _entries[index];

    /// <summary>Gets the bytes of the unit at <paramref name="index"/>.</summary>
    public ReadOnlySpan<byte> BytesOf(int index) => _bytes.AsSpan(_entries[index].Offset, _entries[index].Length);

    /// <summary>Appends a unit.</summary>
    public void Add(ReadOnlySpan<byte> unit, bool endsLine, bool startsBlock, long blockOffset, int headingLevel, MarkerKind? listKind, BlockStyle style = BlockStyle.None, byte[]? closing = null)
    {
        if (Length + unit.Length > _bytes.Length)
        {
            byte[] larger = ArrayPool<byte>.Shared.Rent(Math.Max(Math.Max(_bytes.Length * 2, 4096), Length + unit.Length));
            _bytes.AsSpan(0, Length).CopyTo(larger);
            Return(ref _bytes);
            _bytes = larger;
        }

        if (Count == _entries.Length)
        {
            Entry[] larger = ArrayPool<Entry>.Shared.Rent(Math.Max(_entries.Length * 2, 16));
            _entries.AsSpan(0, Count).CopyTo(larger);
            if (_entries.Length > 0)
            {
                ArrayPool<Entry>.Shared.Return(_entries);
            }

            _entries = larger;
        }

        unit.CopyTo(_bytes.AsSpan(Length));
        _entries[Count++] = new Entry(Length, unit.Length, endsLine, startsBlock, blockOffset, headingLevel, listKind, style, closing);
        Length += unit.Length;
    }

    /// <summary>Forgets all units and keeps the arrays.</summary>
    public void Clear()
    {
        Length = 0;
        Count = 0;
    }

    /// <summary>Returns the arrays to the pool.</summary>
    public void Dispose()
    {
        Return(ref _bytes);
        if (_entries.Length > 0)
        {
            ArrayPool<Entry>.Shared.Return(_entries);
        }

        _entries = [];
        Length = 0;
        Count = 0;
    }

    private static void Return(ref byte[] array)
    {
        if (array.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(array);
        }

        array = [];
    }
}
