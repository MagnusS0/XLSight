using System.Buffers;
using System.Runtime.InteropServices;
using Sight.Common.Text;

namespace Sight.Common.Charts;

/// <summary>
/// Holds the cached text of one chart while its part is read. A part lists the series one after another, and the table is written
/// row by row, so the text waits here. <see cref="ChartLimits"/> keeps a chart table below the table buffer.
/// </summary>
/// <remarks>
/// The buffer rents its arrays once, so a conversion reads many charts with one buffer. Call <see cref="Reset"/> before each chart.
/// The public fields are the state of <see cref="ChartReader"/>: a depth is -1 when its element is not open.
/// </remarks>
internal sealed class ChartBuffer : IDisposable
{
    /// <summary>The most bytes of one cell. A longer text is cut at a code point.</summary>
    public const int MaxCellBytes = 256;

    /// <summary>The most bytes of one title text.</summary>
    public const int MaxTitleBytes = 1024;

    // Four title texts (title, its loose text, axis title, its loose text) come first, then the text of the cells.
    private const int TitleSlots = 4;

    private readonly int _capacity;
    private readonly int _cellsPerColumn;
    private readonly int _cellSlots;

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Slot(int Offset, int Length);

    // Where the reader of the part is. Seen has the bits of the tx, cat and val of the series (1, 2, 4). Each other field is set when its depth opens.
    public int SerDepth, Column, Seen, Part, PartDepth, PtDepth, Index, Ordinal, ValueDepth, Target, Owner;
    public int AxisDepth, TitleDepth, TitleBase, ParaDepth, ParaStart;
    public bool AxisSeen, TitleSeen, AxisTitleSeen, TitleBoth, ParaText, NameSeen;

    private byte[] _text;
    private Slot[] _slots;
    private int _used;

    /// <summary>Creates a buffer for the given limits.</summary>
    /// <param name="limits">The sizes of the table.</param>
    public ChartBuffer(ChartLimits limits)
    {
        Limits = limits;
        _cellsPerColumn = limits.MaxRows + 1;
        _cellSlots = (limits.MaxSeries + 1) * _cellsPerColumn;
        _capacity = TitleSlots * MaxTitleBytes + limits.TextBytes;
        _text = ArrayPool<byte>.Shared.Rent(_capacity);
        _slots = ArrayPool<Slot>.Shared.Rent(_cellSlots + TitleSlots);
    }

    /// <summary>Gets the limits of the buffer.</summary>
    public ChartLimits Limits { get; }

    /// <summary>Gets the number of series that have a column, at most <see cref="ChartLimits.MaxSeries"/>.</summary>
    public int Series { get; private set; }

    /// <summary>Gets the number of series after the first <see cref="ChartLimits.MaxSeries"/>, which have no column.</summary>
    public int SeriesPast { get; private set; }

    /// <summary>Gets or sets the number of rows of the table: the highest category index plus one, at most <see cref="ChartLimits.MaxRows"/>.</summary>
    public int Rows { get; set; }

    /// <summary>Gets or sets the number of rows after the first <see cref="ChartLimits.MaxRows"/> that the categories name: the highest category index plus one, less the cap.</summary>
    public int RowsPast { get; set; }

    /// <summary>The row of a column that holds the name of the series. It is the row after the last row of the table.</summary>
    public int NameRow => Limits.MaxRows;

    /// <summary>The slot of a title text. Index 0 and 1 are the chart title, 2 and 3 the axis title; the odd ones hold the text outside paragraphs.</summary>
    public int Title(int index) => _cellSlots + index;

    /// <summary>The slot of a cell. Column 0 holds the categories, column <c>n</c> the series <c>n</c>. The row <see cref="NameRow"/> holds the series name.</summary>
    public int Cell(int column, int row) => column * _cellsPerColumn + row;

    /// <summary>Resets the buffer for the next chart.</summary>
    public void Reset()
    {
        _slots.AsSpan(0, _cellSlots).Fill(new Slot(0, -1));
        for (int i = 0; i < TitleSlots; i++)
        {
            _slots[Title(i)] = new Slot(i * MaxTitleBytes, 0);
        }

        _used = TitleSlots * MaxTitleBytes;
        Series = 0;
        SeriesPast = 0;
        Rows = 0;
        RowsPast = 0;
        (SerDepth, PartDepth, PtDepth, ValueDepth, AxisDepth, TitleDepth, ParaDepth, Owner) = (-1, -1, -1, -1, -1, -1, -1, -1);
        AxisSeen = TitleSeen = AxisTitleSeen = false;
    }

    /// <returns>The column of the series, or -1 when the chart has <see cref="ChartLimits.MaxSeries"/> series already.</returns>
    public int AddSeries()
    {
        if (Series < Limits.MaxSeries)
        {
            return ++Series;
        }

        SeriesPast++;
        return -1;
    }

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
    public int Room(int slot) => Math.Max(0, slot >= _cellSlots ? MaxTitleBytes - _slots[slot].Length : Math.Min(MaxCellBytes - _slots[slot].Length, _capacity - _used));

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
        if (slot < _cellSlots)
        {
            _used += text.Length;
        }
    }

    /// <summary>Gets the text of a slot. It is empty for a slot without text.</summary>
    public ReadOnlySpan<byte> Text(int slot) => _slots[slot] is { Length: > 0 } value ? _text.AsSpan(value.Offset, value.Length) : default;

    /// <summary>
    /// Gets the text of a title: its paragraphs with text joined by a space, else all text of the element. A title of white space is no title.
    /// </summary>
    /// <param name="index">0 for the chart title, 2 for the axis title.</param>
    public ReadOnlySpan<byte> TitleText(int index)
    {
        ReadOnlySpan<byte> text = Text(Title(index));
        text = text.IsEmpty ? Text(Title(index + 1)) : text;
        return Utf8WhiteSpace.HasNonWhiteSpace(text) ? text : default;
    }

    /// <summary>Tests whether any cell of a row has text. A row without text, a gap of the category indexes, is not written.</summary>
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

    /// <summary>Cuts the text of a slot to <paramref name="length"/> bytes.</summary>
    public void Cut(int slot, int length) => _slots[slot] = _slots[slot] with { Length = length };

    /// <summary>Gets the length of the text of a slot, or -1 for a cell that has not begun.</summary>
    public int Length(int slot) => _slots[slot].Length;

    /// <inheritdoc/>
    public void Dispose()
    {
        PooledArray.Release(ref _text);
        PooledArray.Release(ref _slots);
    }
}
