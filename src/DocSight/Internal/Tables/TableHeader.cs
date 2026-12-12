using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace DocSight.Internal.Tables;

/// <summary>
/// Chooses whether the first row of a table is its header (MD-TBL-02) from the plain text of the buffered cells.
/// </summary>
/// <remarks>
/// <para>
/// This is a port of <c>resolve_header_rows</c> in <c>src/shared/header.rs</c> of anydoc
/// (https://github.com/firecrawl/anydoc, MIT). A first row that Word does not mark as a header is the header when the columns below it have
/// one consistent type and the row itself does not: a label sits above a column of numbers, dates or booleans. The checks read
/// the first row and at most 50 rows after it.
/// </para>
/// <para>
/// The caller stores a summary of the plain text of each cell: its <see cref="PlainKind"/>, a hash of the trimmed lower case text, and the
/// number of characters. The summaries make the decision independent of the Markdown that DocSight writes for the cell.
/// </para>
/// </remarks>
internal static class TableHeader
{
    /// <summary>The widest table that DocSight lays out. Wider rows fold their extra cells into the last column.</summary>
    public const int MaxColumns = 1000;

    /// <summary>The number of bytes of plain text that a cell summary reads. A longer text is classified as text.</summary>
    public const int PlainPrefixBytes = 256;

    private const int SampleRows = 50;
    private const int DominanceNumerator = 9;
    private const int DominanceDenominator = 10;
    private const int MaxLabelChars = 64;
    private const int TallyStride = 5;

    /// <summary>Summarizes the plain text of a cell.</summary>
    /// <param name="prefix">The first bytes of the text as UTF-8, at most <see cref="PlainPrefixBytes"/>.</param>
    /// <param name="truncated">Whether the text is longer than the prefix.</param>
    /// <param name="kind">The type of the trimmed text.</param>
    /// <param name="hash">A hash of the trimmed, lower case text.</param>
    public static void Summarize(ReadOnlySpan<byte> prefix, bool truncated, out PlainKind kind, out ulong hash)
    {
        Span<char> chars = stackalloc char[PlainPrefixBytes];
        int length = Encoding.UTF8.GetChars(prefix, chars);
        ReadOnlySpan<char> text = chars[..length].Trim();
        hash = 14695981039346656037UL;
        if (text.IsEmpty)
        {
            kind = PlainKind.Blank;
            return;
        }

        Span<char> folded = stackalloc char[PlainPrefixBytes];
        int foldedLength = text.ToLowerInvariant(folded);
        foreach (char c in folded[..foldedLength])
        {
            hash = (hash ^ c) * 1099511628211UL;
        }

        kind = truncated ? PlainKind.Text : Classify(text);
    }

    /// <summary>Decides whether the first buffered row is a header, when no row has the header marker.</summary>
    /// <param name="buffer">The buffer. Its first rows are the rows of the table.</param>
    /// <param name="rowCount">The number of rows to consider, after the trailing blank rows are removed.</param>
    public static bool ShouldPromoteFirstRow(TableBuffer buffer, int rowCount)
    {
        if (rowCount < 2)
        {
            return false;
        }

        // A span in the first row means grouped columns or a merged title, not one label per column. A row that a vertical merge reaches
        // from the first row has the same meaning.
        if (HasSpan(buffer, 0) || HasCoveredCell(buffer, 1))
        {
            return false;
        }

        int sampleEnd = Math.Min(rowCount, SampleRows + 1);

        // A first row that does not have the body's field count is a title line or a stray fragment.
        if (buffer.Row(0).Width != ModalWidth(buffer, sampleEnd))
        {
            return false;
        }

        int width = 0;
        for (int r = 0; r < sampleEnd; r++)
        {
            width = Math.Max(width, ContentWidth(buffer, r));
        }

        // Content past the last label is an unlabelled column, the same as a blank label between two filled ones.
        if (width == 0 || width > buffer.Row(0).Width)
        {
            return false;
        }

        Label[] labels = ArrayPool<Label>.Shared.Rent(width);
        int[] tally = ArrayPool<int>.Shared.Rent(width * TallyStride);
        try
        {
            labels.AsSpan(0, width).Clear();
            tally.AsSpan(0, width * TallyStride).Clear();
            return Decide(buffer, sampleEnd, width, labels, tally);
        }
        finally
        {
            ArrayPool<Label>.Shared.Return(labels);
            ArrayPool<int>.Shared.Return(tally);
        }
    }

    private static bool Decide(TableBuffer buffer, int sampleEnd, int width, Label[] labels, int[] tally)
    {
        ReadLabels(buffer, width, labels);
        if (!LabelsAreValid(labels, width) || HasContentWithoutLabel(buffer, labels, width))
        {
            return false;
        }

        TallyBody(buffer, sampleEnd, width, labels, tally);
        int headerVotes = 0;
        int dataVotes = 0;
        int repeatVotes = 0;
        for (int c = 0; c < width; c++)
        {
            ReadOnlySpan<int> column = tally.AsSpan(c * TallyStride, TallyStride);
            int total = column[0] + column[1] + column[2] + column[3];
            if (total == 0)
            {
                continue;
            }

            PlainKind dominant = Dominant(column, total);
            if (dominant is not PlainKind.Blank and not PlainKind.Text)
            {
                // A column of numbers, dates or booleans under a label that is none of those: the label does not belong to its own column.
                if (labels[c].Kind == PlainKind.Text)
                {
                    headerVotes++;
                }
                else
                {
                    dataVotes++;
                }
            }
            else if (column[4] != 0)
            {
                // Text columns carry no type signal, but a first-row value that recurs below is a value of the column, not its label.
                repeatVotes++;
            }
        }

        if (headerVotes > 0 || dataVotes > 0)
        {
            return headerVotes > dataVotes;
        }

        // A repeated value settles only a table that has no type evidence. Otherwise, with text above text, only the shape of the row is left,
        // and short labels read as labels.
        return repeatVotes == 0 && AllLabelsAreShort(labels, width);
    }

    private static void ReadLabels(TableBuffer buffer, int width, Label[] labels)
    {
        RowRecord first = buffer.Row(0);
        for (int i = 0; i < first.CellCount; i++)
        {
            ref readonly CellRecord cell = ref buffer.Cell(first.FirstCell + i);
            if (cell.Column < width && !cell.IsCovered)
            {
                labels[cell.Column] = new Label(cell.Kind, cell.PlainHash, cell.PlainChars, cell.HasNewline);
            }
        }
    }

    private static bool LabelsAreValid(Label[] labels, int width)
    {
        for (int c = 0; c < width; c++)
        {
            Label label = labels[c];

            // Every column carries a label, with one exception: the unnamed index column that pandas and R write as a leading empty field.
            if (label.Kind == PlainKind.Blank)
            {
                if (c == 0)
                {
                    continue;
                }

                return false;
            }

            // A label is one line, and a repeated value is what a data row looks like.
            if (label.HasNewline || HasEarlierLabel(labels, c, label.Hash))
            {
                return false;
            }
        }

        return true;
    }

    // A first row whose cells hold content, but no label with plain text, names no column: its content is a heading, a list, an equation
    // or a nested table. Here DocSight departs from anydoc, which promotes such a row. A row without any content stays promotable.
    private static bool HasContentWithoutLabel(TableBuffer buffer, Label[] labels, int width)
    {
        for (int c = 0; c < width; c++)
        {
            if (labels[c].Kind != PlainKind.Blank)
            {
                return false;
            }
        }

        return !TableFormatter.IsBlank(buffer, 0);
    }

    // Counts the types of the values below the labels, and notes the columns where a value repeats its label.
    private static void TallyBody(TableBuffer buffer, int sampleEnd, int width, Label[] labels, int[] tally)
    {
        for (int r = 1; r < sampleEnd; r++)
        {
            RowRecord row = buffer.Row(r);
            for (int i = 0; i < row.CellCount; i++)
            {
                ref readonly CellRecord cell = ref buffer.Cell(row.FirstCell + i);
                if (cell.Column >= width || cell.Kind == PlainKind.Blank || cell.IsCovered)
                {
                    continue;
                }

                tally[(cell.Column * TallyStride) + (int)cell.Kind - 1]++;
                if (labels[cell.Column].Kind != PlainKind.Blank && labels[cell.Column].Hash == cell.PlainHash)
                {
                    tally[(cell.Column * TallyStride) + 4] = 1;
                }
            }
        }
    }

    private static bool AllLabelsAreShort(Label[] labels, int width)
    {
        for (int c = 0; c < width; c++)
        {
            if (labels[c].Chars > MaxLabelChars)
            {
                return false;
            }
        }

        return true;
    }

    // The kind that at least nine tenths of the values share, checked in the order number, boolean, date, text.
    private static PlainKind Dominant(ReadOnlySpan<int> counts, int total)
    {
        for (int kind = 0; kind < 4; kind++)
        {
            if (counts[kind] * DominanceDenominator >= total * DominanceNumerator)
            {
                return (PlainKind)(kind + 1);
            }
        }

        return PlainKind.Blank;
    }

    private static bool HasEarlierLabel(Label[] labels, int index, ulong hash)
    {
        for (int i = 0; i < index; i++)
        {
            if (labels[i].Kind != PlainKind.Blank && labels[i].Hash == hash)
            {
                return true;
            }
        }

        return false;
    }

    // True when a cell of the row spans columns.
    private static bool HasSpan(TableBuffer buffer, int row)
    {
        RowRecord record = buffer.Row(row);
        for (int i = 0; i < record.CellCount; i++)
        {
            if (buffer.Cell(record.FirstCell + i).Span > 1)
            {
                return true;
            }
        }

        return false;
    }

    // True when a vertical merge continues into the row.
    private static bool HasCoveredCell(TableBuffer buffer, int row)
    {
        RowRecord record = buffer.Row(row);
        for (int i = 0; i < record.CellCount; i++)
        {
            if (buffer.Cell(record.FirstCell + i).IsCovered)
            {
                return true;
            }
        }

        return false;
    }

    // The width that most of rows 1 to sampleEnd - 1 have. A tie goes to the wider width.
    private static int ModalWidth(TableBuffer buffer, int sampleEnd)
    {
        int best = 0;
        int bestCount = 0;
        for (int r = 1; r < sampleEnd; r++)
        {
            int width = buffer.Row(r).Width;
            int count = 0;
            for (int s = 1; s < sampleEnd; s++)
            {
                if (buffer.Row(s).Width == width)
                {
                    count++;
                }
            }

            if (count > bestCount || (count == bestCount && width > best))
            {
                best = width;
                bestCount = count;
            }
        }

        return best;
    }

    // One past the last column with text.
    private static int ContentWidth(TableBuffer buffer, int row)
    {
        RowRecord record = buffer.Row(row);
        int width = 0;
        for (int i = 0; i < record.CellCount; i++)
        {
            ref readonly CellRecord cell = ref buffer.Cell(record.FirstCell + i);
            if (cell.Kind != PlainKind.Blank && !cell.IsCovered)
            {
                width = Math.Max(width, Math.Min(cell.Column, MaxColumns - 1) + 1);
            }
        }

        return width;
    }

    private static PlainKind Classify(ReadOnlySpan<char> value)
    {
        if (IsNumber(value))
        {
            return PlainKind.Number;
        }

        if (value.Equals("true", StringComparison.OrdinalIgnoreCase)
            || value.Equals("false", StringComparison.OrdinalIgnoreCase)
            || value.Equals("yes", StringComparison.OrdinalIgnoreCase)
            || value.Equals("no", StringComparison.OrdinalIgnoreCase))
        {
            return PlainKind.Boolean;
        }

        return IsTemporal(value) ? PlainKind.Date : PlainKind.Text;
    }

    // A numeric literal as data files write it: sign, digit grouping, either decimal convention, exponent and a percent suffix.
    private static bool IsNumber(ReadOnlySpan<char> value)
    {
        if (value.EndsWith("%", StringComparison.Ordinal))
        {
            value = value[..^1];
        }

        Span<char> cleaned = stackalloc char[PlainPrefixBytes];
        int length = 0;
        bool hasDigit = false;
        foreach (char c in value)
        {
            if (c is ',' or ' ' or '_' or ' ')
            {
                continue;
            }

            hasDigit |= char.IsAsciiDigit(c);
            cleaned[length++] = c;
        }

        return hasDigit
            && double.TryParse(cleaned[..length], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out _);
    }

    // A numeric date triple in any field order, optionally followed by a time, or a bare clock time.
    private static bool IsTemporal(ReadOnlySpan<char> value)
    {
        int split = value.IndexOfAny('T', ' ');
        ReadOnlySpan<char> date = split < 0 ? value : value[..split];
        ReadOnlySpan<char> time = split < 0 ? default : value[(split + 1)..];

        // Fractional seconds and a zone marker are not part of the shape.
        time = time.TrimEnd('Z');
        int dot = time.IndexOf('.');
        if (dot >= 0)
        {
            time = time[..dot];
        }

        if (DigitGroups(date, "-/.") == 3)
        {
            return time.IsEmpty || IsClock(time);
        }

        return time.IsEmpty && IsClock(date);
    }

    private static bool IsClock(ReadOnlySpan<char> value) => DigitGroups(value, ":") is 2 or 3;

    // How many parts the value has when split at the first of the separators that it contains, or 0 unless every part is a short run of digits.
    private static int DigitGroups(ReadOnlySpan<char> value, ReadOnlySpan<char> separators)
    {
        char separator = '\0';
        foreach (char candidate in separators)
        {
            if (value.Contains(candidate))
            {
                separator = candidate;
                break;
            }
        }

        if (separator == '\0')
        {
            return 0;
        }

        int parts = 0;
        foreach (Range range in value.Split(separator))
        {
            ReadOnlySpan<char> part = value[range];
            if (part.Length is < 1 or > 4 || part.ContainsAnyExceptInRange('0', '9'))
            {
                return 0;
            }

            parts++;
        }

        return parts;
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Label(PlainKind Kind, ulong Hash, int Chars, bool HasNewline);
}
