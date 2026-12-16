using System.Buffers;
using System.Buffers.Text;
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

    /// <summary>The most category levels that become columns. A level past it is counted, not kept.</summary>
    public const int MaxLevels = 8;

    // The slots are: the grid of the category table, the names and cells of the scatter table, the outer levels of the categories, the four title texts
    // (title, its loose text, axis title, its loose text), and last the pending name. The title slots and the pending name have a room of their own.
    private const int TitleSlots = 4;
    private const int XyColumns = 3;

    private readonly int _capacity;
    private readonly int _cellsPerColumn;
    private readonly int _gridSlots;
    private readonly int _xyNameBase;
    private readonly int _xyCellBase;
    private readonly int _levelBase;
    private readonly int _cellSlots;
    private readonly int _pendingSlot;
    private readonly int _pendingOffset;

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Slot(int Offset, int Length);

    // Where the reader of the part is. Seen has the bits of the parts of the series: tx, cat and val (1, 2, 4), and xVal, yVal and bubbleSize (8, 16, 32). Each other field is set when its depth opens.
    public int SerDepth, Column, Seen, Part, PartDepth, PtDepth, Index, Ordinal, ValueDepth, Target, Owner;
    public int AxisDepth, TitleDepth, TitleBase, ParaDepth, ParaStart;
    public bool AxisSeen, TitleSeen, AxisTitleSeen, TitleBoth, ParaText, NameSeen;

    // The depth of c:chart, of a c:lvl and of a c:formatCode; the level of the open c:lvl (-1 without one).
    public int ChartDepth, LvlDepth, Level, FormatDepth;

    // The kind of the open series. The column of a category series, and the name slot of a scatter series, are given when the kind is known.
    public SeriesKind Kind;

    // The scatter series: the ordinal of the open series (-1 when it has none), the first row of its points, the rows its points reach, and the part whose points count.
    public int XyOrdinal, XyBase, XyReach, XyCountPart;

    // The depth of a filtered list of series (a hidden series), -1 when none is open.
    public int FilteredDepth;

    // The value rows of a chart whose series have no categories: the rows, the points past the cap in the open series, and the most of those in one series.
    public int ValueRows, ValuePast, SeriesValuePast;

    // Whether the open part holds numbers (a numCache or numLit), and the format of the series and of the open point.
    public bool Numeric, PointFormatSet;

    private byte[] _text;
    private Slot[] _slots;
    private int[] _xyRowSeries = [];
    private byte[] _seriesCode = [];
    private byte[] _pointCode = [];
    private int _seriesCodeLength;
    private int _pointCodeLength;
    private bool _codeOverflow;
    private ChartNumberFormat _seriesFormat;
    private ChartNumberFormat _pointFormat;
    private int _levels;
    private int _used;

    // The scatter counters when the open series became a scatter series, so that a category part that follows can give them back.
    private int _xyRowsPastBefore;
    private bool _xyHasSizeBefore;
    private int _xyUsedBefore;

    /// <summary>Creates a buffer for the given limits.</summary>
    /// <param name="limits">The sizes of the table.</param>
    public ChartBuffer(ChartLimits limits)
    {
        Limits = limits;
        _cellsPerColumn = limits.MaxRows + 1;
        _gridSlots = (limits.MaxSeries + 1) * _cellsPerColumn;
        _xyNameBase = _gridSlots;
        _xyCellBase = _xyNameBase + (Has(ChartOptions.XyTable) ? limits.MaxSeries : 0);
        _levelBase = _xyCellBase + (Has(ChartOptions.XyTable) ? XyColumns * limits.MaxRows : 0);
        _cellSlots = _levelBase + (Has(ChartOptions.MultiLevel) ? (MaxLevels - 1) * limits.MaxRows : 0);
        _pendingSlot = _cellSlots + TitleSlots;
        _pendingOffset = TitleSlots * MaxTitleBytes;
        _capacity = _pendingOffset + MaxCellBytes + limits.TextBytes;
        _text = ArrayPool<byte>.Shared.Rent(_capacity);
        _slots = ArrayPool<Slot>.Shared.Rent(_pendingSlot + 1);
        if (Has(ChartOptions.XyTable))
        {
            _xyRowSeries = ArrayPool<int>.Shared.Rent(limits.MaxRows);
        }

        if (Has(ChartOptions.NumberFormats))
        {
            (_seriesCode, _pointCode) = (new byte[ChartNumberFormat.MaxCodeBytes], new byte[ChartNumberFormat.MaxCodeBytes]);
        }
    }

    /// <summary>Tests whether the reader reads an option.</summary>
    /// <param name="option">The option.</param>
    public bool Has(ChartOptions option) => (Limits.Options & option) != ChartOptions.None;

    /// <summary>Gets the limits of the buffer.</summary>
    public ChartLimits Limits { get; }

    /// <summary>
    /// The slot of the name of the open series until its kind is final. It has a room of its own, so the name waits whatever the caps and the text left are, and the
    /// text budget is charged when the name goes to its column or its scatter slot.
    /// </summary>
    public int PendingName => _pendingSlot;

    /// <summary>Gets the number of category series that have a column, at most <see cref="ChartLimits.MaxSeries"/>.</summary>
    public int Series { get; private set; }

    /// <summary>Gets the number of series after the first <see cref="ChartLimits.MaxSeries"/>, which have no column.</summary>
    public int SeriesPast { get; set; }

    /// <summary>Gets the number of scatter series that have a name slot, at most <see cref="ChartLimits.MaxSeries"/>.</summary>
    public int XySeries { get; set; }

    /// <summary>Gets the number of rows of the scatter table: the rows that the points of its series reach, at most <see cref="ChartLimits.MaxRows"/>.</summary>
    public int XyRows { get; set; }

    /// <summary>Gets or sets a value that tells whether a series has size points, so that the scatter table has a size column.</summary>
    public bool XyHasSize { get; set; }

    /// <summary>Gets the number of category levels past <see cref="MaxLevels"/>, which have no column.</summary>
    public int LevelsPast { get; set; }

    /// <summary>Gets a value that tells whether the scatter table has a row with text.</summary>
    public bool HasXyTable { get; private set; }

    /// <summary>Gets the number of category columns: the levels of the categories, the innermost last. It is 1 for a chart of a single level.</summary>
    public int Levels => Math.Max(1, _levels);

    /// <summary>Gets the number of columns of the category table: the category columns and one for each series.</summary>
    public int Columns => Levels + Series;

    /// <summary>Gets the number of columns of the scatter table: the series name, x, y, and size when a series has size points.</summary>
    public int XyColumnCount => XyHasSize ? 4 : 3;

    /// <summary>Gets or sets the number of rows of the table: the highest category index plus one, at most <see cref="ChartLimits.MaxRows"/>.</summary>
    public int Rows { get; set; }

    /// <summary>Gets the number of series of the filtered lists, which PowerPoint hides and the reader does not read.</summary>
    public int HiddenSeries { get; set; }

    /// <summary>Gets or sets the number of points of the scatter series that have no row because the rows of the table are used up.</summary>
    public int XyRowsPast { get; set; }

    /// <summary>Gets or sets the number of rows after the first <see cref="ChartLimits.MaxRows"/> that the categories name: the highest category index plus one, less the cap.</summary>
    public int RowsPast { get; set; }

    /// <summary>The row of a column that holds the name of the series. It is the row after the last row of the table.</summary>
    public int NameRow => Limits.MaxRows;

    /// <summary>The slot of the name of a scatter series.</summary>
    public int XyName(int ordinal) => _xyNameBase + ordinal;

    /// <summary>The slot of a cell of the scatter table. Column 0 holds x, 1 holds y and 2 holds the size.</summary>
    public int XyCell(int column, int row) => _xyCellBase + (column * Limits.MaxRows) + row;

    /// <summary>The slot of an outer level of the categories. Level 1 is the one next to the innermost, which has the slot of <see cref="Cell"/> column 0.</summary>
    public int LevelCell(int level, int row) => _levelBase + ((level - 1) * Limits.MaxRows) + row;

    /// <summary>The slot of a title text. Index 0 and 1 are the chart title, 2 and 3 the axis title; the odd ones hold the text outside paragraphs.</summary>
    public int Title(int index) => _cellSlots + index;

    /// <summary>The slot of a cell. Column 0 holds the categories, column <c>n</c> the series <c>n</c>. The row <see cref="NameRow"/> holds the series name.</summary>
    public int Cell(int column, int row) => column * _cellsPerColumn + row;

    /// <summary>Resets the buffer for the next chart.</summary>
    public void Reset()
    {
        _slots.AsSpan(0, _cellSlots).Fill(new Slot(0, -1));
        (Series, SeriesPast, XySeries, XyRows, LevelsPast, HiddenSeries, XyRowsPast) = (0, 0, 0, 0, 0, 0, 0);
        (XyHasSize, HasXyTable, Numeric, PointFormatSet) = (false, false, false, false);
        (_levels, XyBase, XyOrdinal, XyReach, XyCountPart, ValueRows, ValuePast, SeriesValuePast, Kind) = (0, 0, -1, 0, 0, 0, 0, 0, SeriesKind.Undetermined);
        (_seriesFormat, _pointFormat, _seriesCodeLength, _pointCodeLength, _codeOverflow) = (default, default, 0, 0, false);
        for (int i = 0; i < TitleSlots; i++)
        {
            _slots[Title(i)] = new Slot(i * MaxTitleBytes, 0);
        }

        _slots[PendingName] = new Slot(_pendingOffset, -1);

        _used = _pendingOffset + MaxCellBytes;
        Rows = 0;
        RowsPast = 0;
        (SerDepth, PartDepth, PtDepth, ValueDepth, AxisDepth, TitleDepth, ParaDepth, Owner) = (-1, -1, -1, -1, -1, -1, -1, -1);
        (ChartDepth, LvlDepth, Level, FormatDepth, FilteredDepth) = (-1, -1, -1, -1, -1);
        AxisSeen = TitleSeen = AxisTitleSeen = false;
    }

    /// <summary>Gives the next column of the category table to a series.</summary>
    /// <returns>The column, or -1 when the chart has <see cref="ChartLimits.MaxSeries"/> series already.</returns>
    public int AddColumn()
    {
        int column = Series < Limits.MaxSeries ? ++Series : -1;
        SeriesPast += column < 0 ? 1 : 0;
        return column;
    }

    /// <summary>Starts a series. It has no column and no scatter slot until its first category, value or scatter part says which it needs.</summary>
    /// <param name="depth">The depth of the <c>c:ser</c>.</param>
    public void BeginSeries(int depth)
    {
        (SerDepth, Column, Seen, NameSeen, Kind, XyOrdinal, XyReach, XyCountPart, SeriesValuePast) = (depth, -1, 0, false, SeriesKind.Undetermined, -1, 0, 0, 0);
        _slots[PendingName] = new Slot(_pendingOffset, -1);
    }

    /// <summary>
    /// The slot that takes the name of the open series, or -1 when the name has no place. The name of a category series goes to its column. Any other name waits in
    /// <see cref="PendingName"/>, because later parts can still change the kind, and it goes where the series goes when the kind is final.
    /// </summary>
    public int NameSlot() => Kind == SeriesKind.Category ? (Column < 0 ? -1 : Cell(Column, NameRow)) : PendingName;

    /// <summary>
    /// The open series has a category or a value part: it is a category series and gets the next column. A series that began as a scatter series gives
    /// back its scatter slot and its points, because category data wins whatever the order of the parts.
    /// </summary>
    public void ChooseCategory()
    {
        if (Kind == SeriesKind.Category)
        {
            return;
        }

        if (Kind == SeriesKind.Scatter)
        {
            DropScatter();
        }

        Kind = SeriesKind.Category;
        Column = AddColumn();
        CommitName(Column > 0 ? Cell(Column, NameRow) : -1);
        _slots[PendingName] = new Slot(_pendingOffset, -1);
    }

    /// <summary>The open series has a scatter part.</summary>
    /// <param name="part">The part that starts: the bit of x, y or size.</param>
    /// <returns><see langword="false"/> when the series is a category series already: its scatter parts are not read.</returns>
    public bool ChooseScatter(int part)
    {
        if (Kind == SeriesKind.Category)
        {
            return false;
        }

        if (Kind == SeriesKind.Undetermined)
        {
            Kind = SeriesKind.Scatter;
            (_xyRowsPastBefore, _xyHasSizeBefore, _xyUsedBefore) = (XyRowsPast, XyHasSize, _used);
            if (XySeries >= Limits.MaxSeries)
            {
                SeriesPast++;
            }
            else
            {
                // The name that came first is copied to its scatter slot now, after the mark, so that it goes back with the points. The pending copy stays.
                XyOrdinal = XySeries++;
                CommitName(XyName(XyOrdinal));
            }
        }

        XyCountPart = XyCountPart == 0 ? part : XyCountPart;
        return true;
    }

    /// <summary>Ends the text of a <c>c:v</c>: the name of the series is placed, and the number of a point gets its format.</summary>
    public void EndValue()
    {
        if (Part == 1)
        {
            EndName();
        }
        else if (Has(ChartOptions.NumberFormats))
        {
            FormatOpenCell();
        }
    }

    // Ends the name of the open series. The name of a scatter series that came after its first scatter part is copied to its scatter slot and charged now.
    private void EndName()
    {
        if (Kind == SeriesKind.Scatter && XyOrdinal >= 0)
        {
            CommitName(XyName(XyOrdinal));
        }
    }

    // Copies the pending name to the slot of its final place and charges its bytes to the text budget. A name without a place, or without text, costs nothing.
    private void CommitName(int slot)
    {
        Slot name = _slots[PendingName];
        if (slot < 0 || name.Length <= 0 || !Begin(slot))
        {
            return;
        }

        ReadOnlySpan<byte> text = _text.AsSpan(name.Offset, name.Length);
        Store(slot, text[..Utf8CodePoints.Boundary(text, Room(slot))]);
    }

    // Takes back what the scatter parts of the open series gave: the slot of the name, the points, the counts, and the bytes of their text. The pending name
    // stays, so a category series gets it.
    private void DropScatter()
    {
        if (XyOrdinal >= 0)
        {
            _used = _xyUsedBefore;
        }

        for (int row = XyBase; row < XyBase + XyReach; row++)
        {
            for (int column = 0; column < XyColumns; column++)
            {
                _slots[XyCell(column, row)] = new Slot(0, -1);
            }
        }

        if (XyOrdinal >= 0)
        {
            _slots[XyName(XyOrdinal)] = new Slot(0, -1);
            XySeries--;
        }
        else
        {
            SeriesPast--;
        }

        (XyRows, XyRowsPast, XyHasSize, XyOrdinal, XyReach, XyCountPart) = (XyBase, _xyRowsPastBefore, _xyHasSizeBefore, -1, 0, 0);
    }

    /// <summary>
    /// Ends a series. The rows of a scatter series that no point reaches are closed up, so a series with gaps in its indexes uses only the rows of its points, and the
    /// points of the next series start after them.
    /// </summary>
    public void EndSeries()
    {
        if (Kind == SeriesKind.Undetermined)
        {
            ChooseCategory();
        }

        if (Kind != SeriesKind.Scatter || XyOrdinal < 0)
        {
            return;
        }

        int end = XyBase + XyReach;
        int target = XyBase;
        for (int row = XyBase; row < end; row++)
        {
            if (_slots[XyCell(0, row)].Length < 0 && _slots[XyCell(1, row)].Length < 0 && _slots[XyCell(2, row)].Length < 0)
            {
                continue;
            }

            if (target != row)
            {
                for (int column = 0; column < XyColumns; column++)
                {
                    _slots[XyCell(column, target)] = _slots[XyCell(column, row)];
                }

                _xyRowSeries[target] = _xyRowSeries[row];
            }

            target++;
        }

        for (int row = target; row < end; row++)
        {
            for (int column = 0; column < XyColumns; column++)
            {
                _slots[XyCell(column, row)] = new Slot(0, -1);
            }
        }

        (XyBase, XyRows) = (target, target);
    }

    /// <summary>The slot of a point of a scatter series, or -1 when the point has no room.</summary>
    /// <param name="column">0 for x, 1 for y and 2 for the size.</param>
    /// <param name="index">The index of the point.</param>
    public int XyPoint(int column, int index)
    {
        if (XyOrdinal < 0)
        {
            return -1;
        }

        // A point whose row is past the cap has no room, and does not count for the rows of its series.
        long row = (long)XyBase + index;
        if (row >= Limits.MaxRows)
        {
            XyRowsPast += Part == XyCountPart ? 1 : 0;
            return -1;
        }

        XyReach = Math.Max(XyReach, index + 1);
        XyRows = Math.Max(XyRows, (int)row + 1);
        _xyRowSeries[(int)row] = XyOrdinal;
        XyHasSize |= column == 2;
        return XyCell(column, (int)row);
    }

    /// <summary>Notes a point of the values of a series, for a chart that has no categories.</summary>
    /// <param name="index">The index of the point.</param>
    public void CountValue(int index)
    {
        ValueRows = Math.Max(ValueRows, (int)Math.Min((long)index + 1, Limits.MaxRows));
        if (index >= Limits.MaxRows)
        {
            ValuePast = Math.Max(ValuePast, ++SeriesValuePast);
        }
    }

    /// <summary>The slot of a point of an outer level of the categories, or -1 when the level or the row has no room.</summary>
    /// <param name="level">The level, 1 for the one next to the innermost.</param>
    /// <param name="index">The index of the point.</param>
    public int OuterPoint(int level, int index)
    {
        if (level >= MaxLevels)
        {
            LevelsPast = Math.Max(LevelsPast, level + 1 - MaxLevels);
            return -1;
        }

        _levels = Math.Max(_levels, level + 1);
        return index >= Limits.MaxRows ? -1 : LevelCell(level, index);
    }

    /// <summary>Ends the reading: the outer levels of the categories fill the rows that they cover, and a chart without categories gets its rows from the values.</summary>
    public void Complete()
    {
        if (Rows == 0 && Has(ChartOptions.IndexedRows))
        {
            (Rows, RowsPast) = (ValueRows, RowsPast + ValuePast);
        }

        for (int level = 1; level < _levels; level++)
        {
            Slot last = new(0, -1);
            for (int row = 0; row < Rows; row++)
            {
                ref Slot slot = ref _slots[LevelCell(level, row)];
                if (slot.Length >= 0)
                {
                    // A point with text starts a group, and a point that is there but empty ends the previous one.
                    last = slot.Length > 0 ? slot : new Slot(0, -1);
                }
                else if (last.Length > 0)
                {
                    slot = last;
                }
            }
        }

        for (int row = 0; row < XyRows && !HasXyTable; row++)
        {
            HasXyTable = XyRowHasText(row);
        }
    }

    /// <summary>Starts the text of a cell.</summary>
    /// <returns><see langword="false"/> when the cell has text already: the first point of an index wins.</returns>
    public bool Begin(int slot)
    {
        if (_slots[slot].Length >= 0)
        {
            return false;
        }

        _slots[slot] = new Slot(slot == _pendingSlot ? _pendingOffset : _used, 0);
        return true;
    }

    /// <summary>Gets the number of bytes that the slot can still take: the cap of the slot, and for a cell what is left of the text area.</summary>
    public int Room(int slot) => Math.Max(0, slot >= _cellSlots ? (slot == _pendingSlot ? MaxCellBytes : MaxTitleBytes) - _slots[slot].Length : Math.Min(MaxCellBytes - _slots[slot].Length, _capacity - _used));

    /// <summary>Replaces the text of the open cell, which is the last one that took text. The text is cut to the room of a cell.</summary>
    private void Replace(int slot, ReadOnlySpan<byte> text)
    {
        _used -= _slots[slot].Length;
        _slots[slot] = _slots[slot] with { Length = 0 };
        Store(slot, text[..Utf8CodePoints.Boundary(text, Room(slot))]);
    }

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

    /// <summary>Tests whether any cell of a row of the category table has text. A row without text, a gap of the category indexes, is not written.</summary>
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

    /// <summary>Gets the text of a cell of the category table by its place in the written row: the levels of the categories, outermost first, and then the series.</summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The column, below <see cref="Columns"/>.</param>
    public ReadOnlySpan<byte> CellText(int row, int column) =>
        column < Levels - 1 ? Text(LevelCell(Levels - 1 - column, row)) : Text(Cell(column - Levels + 1, row));

    /// <summary>Gets the header of a column of the category table: the axis title for the innermost level, the name of the series, and nothing for an outer level.</summary>
    /// <param name="column">The column, below <see cref="Columns"/>.</param>
    public ReadOnlySpan<byte> HeaderText(int column) =>
        column < Levels - 1 ? default : column == Levels - 1 ? TitleText(2) : Text(Cell(column - Levels + 1, NameRow));

    /// <summary>Tests whether any cell of a row of the scatter table has text.</summary>
    public bool XyRowHasText(int row)
    {
        for (int column = 0; column < XyColumns; column++)
        {
            if (!Text(XyCell(column, row)).IsEmpty)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the text of a cell of the scatter table by its place in the written row: the name of the series, x, y and the size.</summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The column, below <see cref="XyColumnCount"/>.</param>
    public ReadOnlySpan<byte> XyCellText(int row, int column) =>
        column == 0 ? Text(XyName(_xyRowSeries[row])) : Text(XyCell(column - 1, row));

    /// <summary>Starts the text of a format code: the code of the series, which a <c>c:formatCode</c> gives.</summary>
    public void BeginFormatCode() => (_seriesCodeLength, _codeOverflow) = (0, false);

    /// <summary>Appends text to the format code that has begun. A code that is too long is not understood.</summary>
    /// <param name="text">The text.</param>
    public void AppendFormatCode(ReadOnlySpan<byte> text)
    {
        if (text.Length > _seriesCode.Length - _seriesCodeLength)
        {
            _codeOverflow = true;
            return;
        }

        text.CopyTo(_seriesCode.AsSpan(_seriesCodeLength));
        _seriesCodeLength += text.Length;
    }

    /// <summary>Gets the number of bytes that the format code that has begun can still take.</summary>
    public int FormatCodeRoom => _seriesCode.Length - _seriesCodeLength;

    /// <summary>Marks the format code that has begun as no format: its text has a character that is not allowed in a code.</summary>
    public void RejectFormatCode() => _codeOverflow = true;

    /// <summary>Ends the format code of the series.</summary>
    public void EndFormatCode() => _seriesFormat = _codeOverflow ? default : ChartNumberFormat.Parse(_seriesCode.AsSpan(0, _seriesCodeLength));

    /// <summary>Starts a number cache: its numbers have the format <c>General</c> until a format code names another.</summary>
    public void BeginNumbers() => (Numeric, _seriesFormat, _seriesCodeLength, PointFormatSet) = (true, ChartNumberFormat.General, 0, false);

    /// <summary>Starts a cache of numbers whose format code is known without reading an element.</summary>
    /// <param name="code">The format code.</param>
    public void BeginNumbers(ReadOnlySpan<byte> code)
    {
        BeginNumbers();
        BeginFormatCode();
        AppendFormatCode(code);
        EndFormatCode();
    }

    /// <summary>Gives the point that opens the format of its own, or none.</summary>
    /// <param name="code">The <c>formatCode</c> attribute of the point, or empty when it has none.</param>
    public void SetPointFormat(ReadOnlySpan<byte> code)
    {
        PointFormatSet = !code.IsEmpty;
        if (!PointFormatSet)
        {
            return;
        }

        // A code that is too long is not understood: the point keeps its stored text, whatever the code of the series is.
        bool fits = code.Length <= _pointCode.Length;
        if (fits)
        {
            code.CopyTo(_pointCode);
        }

        (_pointCodeLength, _pointFormat) = fits ? (code.Length, ChartNumberFormat.Parse(code)) : (0, default);
    }

    /// <summary>Gives the point that opens a format of its own that is no format: the cell keeps its stored text, whatever the code of the series is.</summary>
    public void RejectPointFormat() => (PointFormatSet, _pointCodeLength, _pointFormat) = (true, 0, default);

    /// <summary>Writes the number of the open cell in its format, when the part holds numbers, the cell has text that is a number, and the format is understood.</summary>
    public void FormatOpenCell()
    {
        if (!Numeric || Target < 0)
        {
            return;
        }

        ChartNumberFormat format = PointFormatSet ? _pointFormat : _seriesFormat;
        ReadOnlySpan<byte> code = PointFormatSet ? _pointCode.AsSpan(0, _pointCodeLength) : _seriesCode.AsSpan(0, _seriesCodeLength);
        ReadOnlySpan<byte> text = Text(Target);
        Span<byte> formatted = stackalloc byte[MaxCellBytes * 2];
        if (format.IsKnown
            && Utf8Parser.TryParse(text, out double value, out int used)
            && used == text.Length
            && format.TryFormat(value, code, formatted, out int written))
        {
            Replace(Target, formatted[..written]);
        }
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
        PooledArray.Release(ref _xyRowSeries);
    }
}
