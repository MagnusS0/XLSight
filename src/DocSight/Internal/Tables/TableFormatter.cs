using DocSight.Internal.Markdown;

namespace DocSight.Internal.Tables;

/// <summary>
/// Writes the rows of a pipe table (MD-TBL-01, MD-TBL-03). A row is <c>|</c>, then for each column one space, the text of the cell and
/// <c> |</c>. An empty cell is therefore <c>|  |</c>.
/// </summary>
internal static class TableFormatter
{
    /// <summary>
    /// Returns one past the last column of the row that has text or a span. Trailing columns that are empty and not covered by a span
    /// do not count (MD-TBL-04).
    /// </summary>
    /// <param name="buffer">The table buffer.</param>
    /// <param name="row">The index of the row.</param>
    public static int ContentEnd(TableBuffer buffer, int row)
    {
        RowRecord record = buffer.Row(row);
        int end = 0;
        for (int i = 0; i < record.CellCount; i++)
        {
            ref readonly CellRecord cell = ref buffer.Cell(record.FirstCell + i);
            int column = Math.Min(cell.Column, TableHeader.MaxColumns - 1);
            if (cell.IsCovered || cell.Span > 1)
            {
                end = Math.Max(end, Math.Min(column + cell.Span, TableHeader.MaxColumns));
            }
            else if (cell.Length > 0)
            {
                end = Math.Max(end, column + 1);
            }
        }

        return end;
    }

    /// <summary>Tests whether every cell of the row is empty. A span that covers an empty cell does not make the row non-blank.</summary>
    public static bool IsBlank(TableBuffer buffer, int row)
    {
        RowRecord record = buffer.Row(row);
        for (int i = 0; i < record.CellCount; i++)
        {
            ref readonly CellRecord cell = ref buffer.Cell(record.FirstCell + i);
            if (cell.Length > 0)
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
        var cursor = default(RowCursor);
        WriteEmpty(unit, cursor.StartRow(record.LeadingFill, columns));
        for (int i = 0; i < record.CellCount; i++)
        {
            ref readonly CellRecord cell = ref buffer.Cell(record.FirstCell + i);
            ReadOnlySpan<byte> text = cell.IsCovered ? default : buffer.TextOf(in cell);
            SlotPlacement placement = cursor.PlaceSlot(cell.Span, continues: false);
            WriteEmpty(unit, placement.EmptyBefore);
            if (placement.Kind == SlotKind.Slot)
            {
                unit.WriteByte((byte)' ');
                unit.Write(text);
                unit.Write(" |"u8);
            }
            else if (!text.IsEmpty && columns > 0)
            {
                unit.Shrink(2);
                if (placement.AfterText)
                {
                    unit.Write("<br>"u8);
                }

                unit.Write(text);
                unit.Write(" |"u8);
            }

            if (!text.IsEmpty)
            {
                cursor.MarkText();
            }
        }

        WriteEmpty(unit, cursor.EndSlots(record.TrailingFill, pad: true));
        unit.WriteByte((byte)'\n');
    }

    /// <summary>Appends the header row, the first row of the buffer or a row of empty cells, and the delimiter row.</summary>
    public static void WriteHeader(UnitBuffer unit, TableBuffer buffer, bool promote, int columns)
    {
        if (promote)
        {
            WriteRow(unit, buffer, 0, columns);
        }
        else
        {
            WriteUniformRow(unit, columns, "  |"u8);
        }

        WriteUniformRow(unit, columns, " --- |"u8);
    }

    private static void WriteEmpty(UnitBuffer unit, int count) => WriteUniformCells(unit, count, "  |"u8);

    private static void WriteUniformRow(UnitBuffer unit, int columns, ReadOnlySpan<byte> cell)
    {
        unit.WriteByte((byte)'|');
        WriteUniformCells(unit, columns, cell);
        unit.WriteByte((byte)'\n');
    }

    private static void WriteUniformCells(UnitBuffer unit, int count, ReadOnlySpan<byte> cell)
    {
        for (int i = 0; i < count; i++)
        {
            unit.Write(cell);
        }
    }
}
