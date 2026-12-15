using System.Buffers;
using System.Runtime.InteropServices;
using Sight.Common.Text;

namespace DocSight.Internal.Conversion;

/// <summary>
/// Holds the cached text of one chart while its part is read (MD-SPC-08). A part lists the series one after another, and the table is written
/// row by row, so the text waits here. The caps keep a chart table below the table buffer (MD-LIM-03).
/// </summary>
internal sealed class ChartBuffer : IDisposable
{
    public const int MaxRows = 128;
    public const int MaxSeries = 32;
    public const int MaxCellBytes = 256;
    public const int MaxTitleBytes = 1024;

    // Four title texts (title, its loose text, axis title, its loose text) come first, then the text of the cells: 64 KiB.
    private const int TitleSlots = 4;
    private const int TextBytes = 64 * 1024;
    private const int Capacity = TitleSlots * MaxTitleBytes + TextBytes;
    private const int CellsPerColumn = MaxRows + 1;
    private const int CellSlots = (MaxSeries + 1) * CellsPerColumn;

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Slot(int Offset, int Length);

    // Where the reader of the part is (BodyReader.WriteChart). A depth is -1 when its element is not open. Seen has the bits of the tx, cat and val of the series (1, 2, 4).
    // Each other field is set when its depth opens.
    public int SerDepth, Column, Seen, Part, PartDepth, PtDepth, Index, Ordinal, ValueDepth, Target, Owner;
    public int AxisDepth, TitleDepth, TitleBase, ParaDepth, ParaStart;
    public bool AxisSeen, TitleSeen, AxisTitleSeen, TitleBoth, ParaText, NameSeen;

    private byte[] _text = ArrayPool<byte>.Shared.Rent(Capacity);
    private Slot[] _slots = ArrayPool<Slot>.Shared.Rent(CellSlots + TitleSlots);
    private int _used;

    /// <summary>Gets the number of series, at most <see cref="MaxSeries"/>.</summary>
    public int Series { get; private set; }

    /// <summary>Gets or sets the number of rows of the table: the highest category index plus one, at most <see cref="MaxRows"/>.</summary>
    public int Rows { get; set; }

    /// <summary>The slot of a title text. Index 0 and 1 are the chart title, 2 and 3 the axis title; the odd ones hold the text outside paragraphs.</summary>
    public static int Title(int index) => CellSlots + index;

    /// <summary>The slot of a cell. Column 0 holds the categories, column <c>n</c> the series <c>n</c>. Row <see cref="MaxRows"/> holds the series name.</summary>
    public static int Cell(int column, int row) => column * CellsPerColumn + row;

    public void Reset()
    {
        _slots.AsSpan(0, CellSlots).Fill(new Slot(0, -1));
        for (int i = 0; i < TitleSlots; i++)
        {
            _slots[Title(i)] = new Slot(i * MaxTitleBytes, 0);
        }

        _used = TitleSlots * MaxTitleBytes;
        Series = 0;
        Rows = 0;
        (SerDepth, PartDepth, PtDepth, ValueDepth, AxisDepth, TitleDepth, ParaDepth, Owner) = (-1, -1, -1, -1, -1, -1, -1, -1);
        AxisSeen = TitleSeen = AxisTitleSeen = false;
    }

    /// <returns>The column of the series, or -1 when the chart has <see cref="MaxSeries"/> series already.</returns>
    public int AddSeries() => Series < MaxSeries ? ++Series : -1;

    /// <summary>Starts the text of a cell.</summary>
    /// <returns><see langword="false"/> when the cell has text already: the first point of an index wins.</returns>
    public bool Begin(int slot)
    {
        if (_slots[slot].Length >= 0)
        {
            return false;
        }

        _slots[slot] = new Slot(_used, 0);
        return true;
    }

    /// <summary>Gets the number of bytes that the slot can still take: the cap of the slot, and for a cell what is left of the text area.</summary>
    public int Room(int slot) => Math.Max(0, slot >= CellSlots ? MaxTitleBytes - _slots[slot].Length : Math.Min(MaxCellBytes - _slots[slot].Length, Capacity - _used));

    /// <summary>
    /// Appends text to a slot and drops what does not fit in <see cref="Room"/>, so a slot never writes into the bytes of the next one.
    /// The caller cuts text at a code point boundary. Only one cell is open at a time.
    /// </summary>
    public void Store(int slot, ReadOnlySpan<byte> text)
    {
        text = text[..Math.Min(text.Length, Room(slot))];
        Slot value = _slots[slot];
        text.CopyTo(_text.AsSpan(value.Offset + value.Length));
        _slots[slot] = value with { Length = value.Length + text.Length };
        if (slot < CellSlots)
        {
            _used += text.Length;
        }
    }

    public ReadOnlySpan<byte> Text(int slot) => _slots[slot] is { Length: > 0 } value ? _text.AsSpan(value.Offset, value.Length) : default;

    public bool RowHasText(int row)
    {
        for (int column = 0; column <= Series; column++)
        {
            if (!Text(Cell(column, row)).IsEmpty)
            {
                return true;
            }
        }

        return false;
    }

    public void Cut(int slot, int length) => _slots[slot] = _slots[slot] with { Length = length };

    public int Length(int slot) => _slots[slot].Length;

    /// <inheritdoc/>
    public void Dispose()
    {
        PooledArray.Release(ref _text);
        PooledArray.Release(ref _slots);
    }
}
