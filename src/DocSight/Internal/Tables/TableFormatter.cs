using DocSight.Internal.Markdown;

namespace DocSight.Internal.Tables;

/// <summary>
/// Writes the rows of a pipe table (MD-TBL-01, MD-TBL-03). A row is <c>|</c>, then for each column one space, the text of the cell and
/// <c> |</c>. An empty cell is therefore <c>|  |</c>.
/// </summary>
internal static class TableFormatter
{
    /// <summary>Gets the bytes that close a cell and, with the end of the line, the row.</summary>
    private static ReadOnlySpan<byte> EmptyCell => "  |"u8;

    /// <summary>
    /// Returns one past the last column of the row that has text or a span. Trailing columns that are empty and not covered by a span
    /// do not count (MD-TBL-04).
    /// </summary>
    /// <param name="buffer">The table buffer.</param>
    /// <param name="row">The index of the row.</param>
    /// <param name="countDroppedText">Whether a cell with text that DocSight dropped counts as non-empty, as it does in anydoc.</param>
    public static int ContentEnd(TableBuffer buffer, int row, bool countDroppedText = false)
    {
        RowRecord record = buffer.Row(row);
        int end = 0;
        for (int i = 0; i < record.CellCount; i++)
        {
            ref readonly CellRecord cell = ref buffer.Cell(record.FirstCell + i);
            int column = Math.Min(cell.Column, TableHeader.MaxColumns);
            if (cell.IsCovered || cell.Span > 1)
            {
                end = Math.Max(end, Math.Min(column + cell.Span, TableHeader.MaxColumns));
            }
            else if ((cell.Length > 0 || (countDroppedText && cell.HadDroppedText)) && column < TableHeader.MaxColumns)
            {
                end = Math.Max(end, column + 1);
            }
        }

        return end;
    }

    /// <summary>Tests whether every cell of the row is empty. A span that covers an empty cell does not make the row non-blank.</summary>
    public static bool IsBlank(TableBuffer buffer, int row, bool countDroppedText = false)
    {
        RowRecord record = buffer.Row(row);
        for (int i = 0; i < record.CellCount; i++)
        {
            ref readonly CellRecord cell = ref buffer.Cell(record.FirstCell + i);
            if (cell.Length > 0 || (countDroppedText && cell.HadDroppedText))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Appends a row of the buffer.</summary>
    /// <param name="unit">The unit buffer.</param>
    /// <param name="buffer">The table buffer.</param>
    /// <param name="row">The index of the row.</param>
    /// <param name="columns">
    /// The number of columns. A row with more columns folds the text of the extra cells into the last column, separated by
    /// <c>&lt;br&gt;</c> (MD-LIM-03). A row with fewer gets empty cells.
    /// </param>
    public static void WriteRow(UnitBuffer unit, TableBuffer buffer, int row, int columns)
    {
        RowRecord record = buffer.Row(row);
        unit.WriteByte((byte)'|');
        var layout = new RowLayout(unit, columns);
        layout.WriteEmpty(record.LeadingFill);
        for (int i = 0; i < record.CellCount; i++)
        {
            ref readonly CellRecord cell = ref buffer.Cell(record.FirstCell + i);
            layout.Write(cell.IsCovered ? default : buffer.TextOf(in cell));
            layout.WriteEmpty(cell.Span - 1);
        }

        layout.WriteEmpty(record.TrailingFill);
        layout.Pad();
        unit.WriteByte((byte)'\n');
    }

    /// <summary>Appends a row of empty cells.</summary>
    public static void WriteEmptyRow(UnitBuffer unit, int columns)
    {
        unit.WriteByte((byte)'|');
        for (int i = 0; i < columns; i++)
        {
            unit.Write(EmptyCell);
        }

        unit.WriteByte((byte)'\n');
    }

    /// <summary>Appends the delimiter row.</summary>
    public static void WriteDelimiter(UnitBuffer unit, int columns)
    {
        unit.WriteByte((byte)'|');
        for (int i = 0; i < columns; i++)
        {
            unit.Write(" --- |"u8);
        }

        unit.WriteByte((byte)'\n');
    }

    // The cells of one row as they are written: the column that comes next, and the fold into the last column.
    private ref struct RowLayout
    {
        private readonly UnitBuffer _unit;
        private readonly int _columns;
        private int _column;
        private bool _lastHasText;

        public RowLayout(UnitBuffer unit, int columns)
        {
            _unit = unit;
            _columns = columns;
        }

        public void Write(ReadOnlySpan<byte> text)
        {
            if (_column < _columns)
            {
                _unit.WriteByte((byte)' ');
                _unit.Write(text);
                _unit.Write(" |"u8);
                _lastHasText = !text.IsEmpty;
                _column++;
                return;
            }

            if (_columns == 0 || text.IsEmpty)
            {
                return;
            }

            _unit.Shrink(2);
            if (_lastHasText)
            {
                _unit.Write("<br>"u8);
            }

            _unit.Write(text);
            _unit.Write(" |"u8);
            _lastHasText = true;
        }

        public void WriteEmpty(int count)
        {
            int inside = Math.Min(count, _columns - _column);
            for (int i = 0; i < inside; i++)
            {
                Write(default);
            }
        }

        public void Pad() => WriteEmpty(_columns - _column);
    }
}
