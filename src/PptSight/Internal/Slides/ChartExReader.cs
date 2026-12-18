using System.Buffers.Text;
using System.Runtime.InteropServices;
using PptSight.Internal.Xml;
using Sight.Common.Charts;
using Sight.Common.Text;

namespace PptSight.Internal.Slides;

// The cached data of an extended chart (PS-CHT-06): the title, the names of the series, and the inline data of the chart (cx:data). A cx:strDim of the type cat gives the
// categories, with one column for each cx:lvl, the first level being the innermost, as in a chart part. Each cx:numDim of the type val, or size for the hierarchical charts, is a series. A cx:pt takes the
// row of its idx. The data lands in the buffer of the chart reader, so the table is written as the table of a chart. Data that the chart keeps in its workbook is not read.
internal static class ChartExReader
{
    private const int Ignore = -1;

    // The open elements by depth, -1 when an element is not open; the data block, the kind of the dimension, the open series and the title text.
    [StructLayout(LayoutKind.Auto)]
    private struct State()
    {
        public int Chart = -1, Data = -1, Dim = -1, Lvl = -1, Pt = -1, Title = -1, TitleText = -1, Series = -1, SeriesText = -1, SeriesName = -1;
        public int DataId, Level, Ordinal, Column, Slot = Ignore, DimKind, NameLength;
        public bool CategoriesDone, SeparateParagraph;
        public int[] DataOfColumn = [];
        public byte[] Name = [];
    }

    private const int DimNone = 0;
    private const int DimCategory = 1;
    private const int DimValue = 2;

    /// <summary>Reads the part to its end.</summary>
    /// <param name="reader">The reader, positioned before the first event.</param>
    /// <param name="cleaner">The cleaner of the text of the part.</param>
    /// <param name="chart">The buffer, after <see cref="ChartBuffer.Reset"/>.</param>
    public static void Read(OoxmlReader reader, TextCleaner cleaner, ChartBuffer chart)
    {
        var state = new State();
        while (reader.Read())
        {
            switch (reader.Kind)
            {
                case OoxmlEventKind.Start:
                    Start(reader, cleaner, chart, ref state);
                    break;
                case OoxmlEventKind.Text:
                    Text(reader, cleaner, chart, ref state);
                    break;
                case OoxmlEventKind.End:
                    End(reader.Depth, chart, ref state);
                    break;
            }
        }

        chart.Complete();
    }

    private static void Start(OoxmlReader reader, TextCleaner cleaner, ChartBuffer chart, ref State state)
    {
        int depth = reader.Depth;
        ReadOnlySpan<byte> local = reader.LocalName;
        if (reader.Namespace == NsClass.A)
        {
            // The rich text of a title: its paragraphs are joined by a space.
            if (state.Title >= 0 && local.SequenceEqual("p"u8))
            {
                state.SeparateParagraph = !chart.Text(chart.Title(1)).IsEmpty;
            }
            else if (state.Title >= 0 && state.TitleText < 0 && local.SequenceEqual("t"u8))
            {
                state.TitleText = depth;
                cleaner.Reset();
            }

            return;
        }

        if (reader.Namespace != NsClass.Cx || state.Pt >= 0)
        {
            return;
        }

        if (state.Chart < 0 && local.SequenceEqual("chart"u8))
        {
            state.Chart = depth;
        }
        else if (state.Chart >= 0)
        {
            StartChartElement(reader, cleaner, chart, ref state);
        }
        else
        {
            StartDataElement(reader, cleaner, chart, ref state);
        }
    }

    // Elements of cx:chartData, which comes before cx:chart.
    private static void StartDataElement(OoxmlReader reader, TextCleaner cleaner, ChartBuffer chart, ref State state)
    {
        int depth = reader.Depth;
        ReadOnlySpan<byte> local = reader.LocalName;
        if (local.SequenceEqual("data"u8) && state.Data < 0)
        {
            state.Data = depth;
            state.DataId = TryInt(reader, "id"u8, out int id) ? id : -1;
        }
        else if (state.Data >= 0 && state.Dim < 0 && (local.SequenceEqual("strDim"u8) || local.SequenceEqual("numDim"u8)))
        {
            BeginDimension(reader, chart, ref state);
        }
        else if (state.Dim >= 0 && state.Lvl < 0 && local.SequenceEqual("lvl"u8))
        {
            state.Lvl = depth;
            state.Level++;
            if (state.DimKind == DimValue)
            {
                if (reader.TryGetAttribute(NsClass.Unbound, "formatCode"u8, out ReadOnlySpan<byte> code))
                {
                    chart.BeginNumbers(OoxmlValues.Decoded(code));
                }
                else
                {
                    chart.BeginNumbers();
                }
            }
            else
            {
                chart.Numeric = false;
            }
        }
        else if (state.Lvl >= 0 && local.SequenceEqual("pt"u8))
        {
            BeginPoint(reader, cleaner, chart, ref state);
        }
    }

    // A cx:strDim of the type cat is the categories, and the first one wins. A cx:numDim of the type val or size is a series. The other dimensions have no place in the table.
    private static void BeginDimension(OoxmlReader reader, ChartBuffer chart, ref State state)
    {
        bool isText = reader.LocalName.SequenceEqual("strDim"u8);
        bool typed = reader.TryGetAttribute(NsClass.Unbound, "type"u8, out ReadOnlySpan<byte> type);
        state.Level = -1;
        if (isText && typed && type.SequenceEqual("cat"u8) && !state.CategoriesDone)
        {
            (state.Dim, state.DimKind, state.CategoriesDone) = (reader.Depth, DimCategory, true);
        }
        else if (!isText && typed && (type.SequenceEqual("val"u8) || type.SequenceEqual("size"u8)))
        {
            state.Column = chart.AddColumn();
            state.DimKind = DimValue;
            state.Dim = reader.Depth;
            if (state.Column > 0)
            {
                state.DataOfColumn = state.DataOfColumn.Length == 0 ? new int[chart.Limits.MaxSeries + 1] : state.DataOfColumn;
                state.DataOfColumn[state.Column] = state.DataId;
            }
        }
        else
        {
            reader.SkipChildren();
        }
    }

    private static void BeginPoint(OoxmlReader reader, TextCleaner cleaner, ChartBuffer chart, ref State state)
    {
        state.Pt = reader.Depth;
        int index = TryInt(reader, "idx"u8, out int idx) && idx >= 0 ? idx : state.Ordinal;
        state.Ordinal++;
        cleaner.Reset();
        int maxRows = chart.Limits.MaxRows;
        int slot = Ignore;
        if (state.DimKind == DimCategory && state.Level == 0)
        {
            chart.Rows = Math.Max(chart.Rows, (int)Math.Min((long)index + 1, maxRows));
            chart.RowsPast += index >= maxRows ? 1 : 0;
            slot = index >= maxRows ? Ignore : chart.Cell(0, index);
        }
        else if (state.DimKind == DimCategory)
        {
            slot = chart.OuterPoint(state.Level, index);
        }
        else if (state.Column > 0)
        {
            chart.CountValue(index);
            slot = index >= maxRows ? Ignore : chart.Cell(state.Column, index);
        }

        state.Slot = slot >= 0 && chart.Begin(slot) ? slot : Ignore;
        chart.Target = state.Slot;
    }

    // Elements of cx:chart: the title, and the series with their names and the id of their data.
    private static void StartChartElement(OoxmlReader reader, TextCleaner cleaner, ChartBuffer chart, ref State state)
    {
        int depth = reader.Depth;
        ReadOnlySpan<byte> local = reader.LocalName;
        if (state.Title < 0 && depth == state.Chart + 1 && local.SequenceEqual("title"u8))
        {
            state.Title = depth;
        }
        else if (state.Title >= 0 && state.TitleText < 0 && local.SequenceEqual("v"u8))
        {
            state.TitleText = depth;
            cleaner.Reset();
        }
        else if (state.Title >= 0 && local.SequenceEqual("txPr"u8))
        {
            // The properties of the text hold a sample run, not the title.
            reader.SkipChildren();
        }
        else if (state.Series < 0 && local.SequenceEqual("series"u8))
        {
            (state.Series, state.DataId, state.NameLength) = (depth, -1, 0);
        }
        else if (state.Series >= 0 && depth == state.Series + 1 && local.SequenceEqual("dataId"u8))
        {
            state.DataId = TryInt(reader, "val"u8, out int id) ? id : -1;
        }
        else if (state.Series >= 0 && state.SeriesText < 0 && local.SequenceEqual("tx"u8) && depth == state.Series + 1)
        {
            state.SeriesText = depth;
        }
        else if (state.SeriesText >= 0 && state.SeriesName < 0 && local.SequenceEqual("v"u8))
        {
            state.SeriesName = depth;
            cleaner.Reset();
        }
    }

    private static void Text(OoxmlReader reader, TextCleaner cleaner, ChartBuffer chart, ref State state)
    {
        if (state.Pt >= 0)
        {
            if (state.Slot >= 0)
            {
                Store(cleaner.Clean(reader.Text, reader.IsCData), chart, state.Slot);
            }
        }
        else if (state.TitleText >= 0)
        {
            ReadOnlySpan<byte> text = cleaner.Clean(reader.Text, reader.IsCData);
            if (state.SeparateParagraph && text.Length > 0)
            {
                chart.Store(chart.Title(1), " "u8);
                state.SeparateParagraph = false;
            }

            Store(text, chart, chart.Title(1));
        }
        else if (state.SeriesName >= 0)
        {
            ReadOnlySpan<byte> text = cleaner.Clean(reader.Text, reader.IsCData);
            state.Name = state.Name.Length == 0 ? new byte[ChartBuffer.MaxCellBytes] : state.Name;
            int length = Utf8CodePoints.Boundary(text, state.Name.Length - state.NameLength);
            text[..length].CopyTo(state.Name.AsSpan(state.NameLength));
            state.NameLength += length;
        }
    }

    private static void Store(ReadOnlySpan<byte> text, ChartBuffer chart, int slot)
    {
        int length = Utf8CodePoints.Boundary(text, chart.Room(slot));
        if (length > 0)
        {
            chart.Store(slot, text[..length]);
        }
    }

    private static void End(int depth, ChartBuffer chart, ref State state)
    {
        if (depth == state.Pt)
        {
            chart.FormatOpenCell();
            (state.Pt, state.Slot) = (-1, Ignore);
            chart.Target = Ignore;
        }
        else if (depth == state.Lvl)
        {
            state.Lvl = -1;
            state.Ordinal = 0;
        }
        else if (depth == state.Dim)
        {
            (state.Dim, state.DimKind, state.Column) = (-1, DimNone, 0);
            chart.Numeric = false;
        }
        else if (depth == state.Data)
        {
            state.Data = -1;
        }
        else if (depth == state.TitleText)
        {
            state.TitleText = -1;
        }
        else if (depth == state.Title)
        {
            state.Title = -1;
        }
        else if (depth == state.SeriesName)
        {
            state.SeriesName = -1;
        }
        else if (depth == state.SeriesText)
        {
            state.SeriesText = -1;
        }
        else if (depth == state.Series)
        {
            NameSeries(chart, ref state);
            state.Series = -1;
        }
    }

    // The name of a series goes to the first column that holds the data that the series names.
    private static void NameSeries(ChartBuffer chart, ref State state)
    {
        if (state.NameLength == 0 || state.DataId < 0)
        {
            return;
        }

        for (int column = 1; column <= chart.Series && column < state.DataOfColumn.Length; column++)
        {
            int slot = chart.Cell(column, chart.NameRow);
            if (state.DataOfColumn[column] == state.DataId && chart.Begin(slot))
            {
                chart.Store(slot, state.Name.AsSpan(0, state.NameLength));
                return;
            }
        }
    }

    private static bool TryInt(OoxmlReader reader, ReadOnlySpan<byte> name, out int value)
    {
        value = 0;
        if (!reader.TryGetAttribute(NsClass.Unbound, name, out ReadOnlySpan<byte> raw))
        {
            return false;
        }

        ReadOnlySpan<byte> decoded = OoxmlValues.Decoded(raw);
        return Utf8Parser.TryParse(decoded, out value, out int used) && used == decoded.Length;
    }
}
