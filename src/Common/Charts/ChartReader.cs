using System.Buffers.Text;
using Sight.Common.Text;

namespace Sight.Common.Charts;

/// <summary>
/// Reads the cached text of a DrawingML chart part into a <see cref="ChartBuffer"/>: the chart title, the title of the first category axis, the
/// name of each series, the categories and the values. The part is the same in Word and in PowerPoint.
/// </summary>
/// <remarks>
/// <para>
/// A series is a <c>c:ser</c>. Its first <c>c:tx</c>, <c>c:cat</c> and <c>c:val</c> hold the name, the categories and the values. A point is a
/// <c>c:pt</c> of a category or value list, and its <c>c:v</c> is its text. The row of a point is its <c>idx</c>, or its place in the list when the
/// index is missing, so a gap in the indexes is a row that stays empty and no value moves to another row. The first point of an index wins. Only
/// the first series that has category points gives the categories. The cells hold the cached text, never the formulas.
/// </para>
/// <para>
/// The reader writes nothing and throws no exception of its own. The caller decides what a damaged part, or one that ends inside an element, is worth.
/// </para>
/// </remarks>
internal static class ChartReader
{
    // The slot of a chart text that is not kept: a point of another series, or one beyond a cap.
    private const int Ignore = -1;

    /// <summary>Reads the part to its end, or until <see cref="IChartXml.Read"/> returns <see langword="false"/>.</summary>
    /// <typeparam name="TXml">The wrapper of the reader of the part.</typeparam>
    /// <param name="xml">The reader, positioned before the first event. The caller keeps ownership.</param>
    /// <param name="chart">The buffer, after <see cref="ChartBuffer.Reset"/>.</param>
    public static void Read<TXml>(TXml xml, ChartBuffer chart)
        where TXml : IChartXml
    {
        while (xml.Read())
        {
            switch (xml.Kind)
            {
                case ChartEventKind.Start when xml.Namespace != ChartNamespace.Other:
                    Start(xml, chart);
                    break;
                case ChartEventKind.Text when chart.ValueDepth >= 0 || chart.TitleDepth >= 0:
                    StoreText(xml.CleanText(), chart);
                    chart.ParaText |= chart.ParaDepth >= 0 && Utf8WhiteSpace.HasNonWhiteSpace(xml.RawText);
                    break;
                case ChartEventKind.End:
                    End(xml.Depth, chart);
                    break;
            }
        }
    }

    private static bool Is(ReadOnlySpan<byte> local, ReadOnlySpan<byte> name) => local.SequenceEqual(name);

    private static void Start<TXml>(TXml xml, ChartBuffer chart)
        where TXml : IChartXml
    {
        int depth = xml.Depth;
        ReadOnlySpan<byte> local = xml.LocalName;
        if (chart.TitleDepth >= 0)
        {
            if (xml.Namespace == ChartNamespace.Chart && Is(local, "f"u8))
            {
                // The formula of a linked title is not text of the title. The cached text is.
                xml.SkipChildren();
            }
            else if (xml.Namespace == ChartNamespace.DrawingMain && chart.ParaDepth < 0 && Is(local, "p"u8))
            {
                int slot = chart.Title(chart.TitleBase);
                (chart.ParaDepth, chart.ParaStart, chart.ParaText) = (depth, chart.Length(slot), false);
                if (chart.ParaStart > 0)
                {
                    chart.Store(slot, " "u8);
                }
            }
        }
        else if (xml.Namespace != ChartNamespace.Chart || chart.ValueDepth >= 0)
        {
            return;
        }
        else if (Is(local, "title"u8))
        {
            // The first title of the part is the chart title. The title of the first category axis is the axis title. One title can be both.
            bool first = !chart.TitleSeen;
            bool axis = chart.AxisDepth >= 0 && depth == chart.AxisDepth + 1 && !chart.AxisTitleSeen;
            if (first || axis)
            {
                (chart.TitleDepth, chart.TitleBase, chart.TitleBoth) = (depth, first ? 0 : 2, first && axis);
                chart.TitleSeen = true;
                chart.AxisTitleSeen |= axis;
                xml.ResetText();
            }
        }
        else if (chart.SerDepth >= 0)
        {
            StartSeriesElement(xml, chart);
        }
        else if (Is(local, "ser"u8))
        {
            (chart.SerDepth, chart.Column, chart.Seen, chart.NameSeen) = (depth, chart.AddSeries(), 0, false);
        }
        else if (Is(local, "catAx"u8) && !chart.AxisSeen)
        {
            (chart.AxisSeen, chart.AxisDepth) = (true, depth);
        }
    }

    // Inside a series: its first tx, cat and val hold the name, the categories and the values. A point is a pt of a cat or a val, and its v is its text.
    private static void StartSeriesElement<TXml>(TXml xml, ChartBuffer chart)
        where TXml : IChartXml
    {
        int depth = xml.Depth;
        ReadOnlySpan<byte> local = xml.LocalName;
        if (chart.PartDepth < 0)
        {
            int kind = Is(local, "tx"u8) ? 1 : Is(local, "cat"u8) ? 2 : Is(local, "val"u8) ? 4 : 0;
            if (depth == chart.SerDepth + 1 && kind != 0 && (chart.Seen & kind) == 0)
            {
                (chart.PartDepth, chart.Part, chart.Ordinal) = (depth, kind, 0);
                chart.Seen |= kind;
            }
        }
        else if (chart.Part != 1 && chart.PtDepth < 0 && Is(local, "pt"u8))
        {
            (chart.PtDepth, chart.Index) = (depth, PointIndex(xml, chart.Ordinal++));
        }
        else if (chart.ValueDepth < 0 && Is(local, "v"u8) && (chart.Part == 1 ? !chart.NameSeen : chart.PtDepth >= 0 && depth == chart.PtDepth + 1))
        {
            chart.NameSeen |= chart.Part == 1;
            chart.Target = chart.Part == 1 ? SeriesSlot(chart, chart.Column, chart.NameRow) : PointSlot(chart);
            chart.ValueDepth = depth;
            xml.ResetText();
            if (chart.Target >= 0 && !chart.Begin(chart.Target))
            {
                chart.Target = Ignore;
            }
        }
    }

    private static int SeriesSlot(ChartBuffer chart, int column, int row) => column < 0 ? Ignore : chart.Cell(column, row);

    // The index of a point, or its place in the list when the index is missing.
    private static int PointIndex<TXml>(TXml xml, int ordinal)
        where TXml : IChartXml =>
        xml.TryGetIndex(out ReadOnlySpan<byte> raw) && Utf8Parser.TryParse(raw, out int index, out int used) && used == raw.Length && index >= 0 ? index : ordinal;

    // The slot of a point. Only the first series with a category point gives the categories, and they give the rows. Rows beyond the cap are dropped.
    private static int PointSlot(ChartBuffer chart)
    {
        bool category = chart.Part == 2;
        int maxRows = chart.Limits.MaxRows;
        if (category)
        {
            chart.Owner = chart.Owner < 0 ? chart.Column : chart.Owner;
            if (chart.Owner != chart.Column)
            {
                return Ignore;
            }

            chart.Rows = Math.Max(chart.Rows, (int)Math.Min((long)chart.Index + 1, maxRows));
            chart.RowsPast = Math.Max(chart.RowsPast, (int)Math.Max(0, (long)chart.Index + 1 - maxRows));
        }

        return chart.Index >= maxRows ? Ignore : SeriesSlot(chart, category ? 0 : chart.Column, chart.Index);
    }

    // Stores a chunk of text in the open slot, cut at the room of the slot.
    private static void StoreText(ReadOnlySpan<byte> cleaned, ChartBuffer chart)
    {
        int slot = chart.ValueDepth >= 0 ? chart.Target : chart.Title(chart.TitleBase + (chart.ParaDepth >= 0 ? 0 : 1));
        if (slot == Ignore)
        {
            return;
        }

        int length = Utf8CodePoints.Boundary(cleaned, chart.Room(slot));
        if (length > 0)
        {
            chart.Store(slot, cleaned[..length]);
        }
    }

    private static void End(int depth, ChartBuffer chart)
    {
        if (depth == chart.ValueDepth)
        {
            chart.ValueDepth = -1;
        }
        else if (depth == chart.PtDepth)
        {
            chart.PtDepth = -1;
        }
        else if (depth == chart.PartDepth)
        {
            chart.PartDepth = -1;
        }
        else if (depth == chart.SerDepth)
        {
            chart.SerDepth = -1;
        }
        else if (depth == chart.AxisDepth)
        {
            chart.AxisDepth = -1;
        }
        else if (depth == chart.ParaDepth)
        {
            // A paragraph without text leaves no trace, not even its separator.
            chart.ParaDepth = -1;
            if (!chart.ParaText)
            {
                chart.Cut(chart.Title(chart.TitleBase), chart.ParaStart);
            }
        }
        else if (depth == chart.TitleDepth)
        {
            chart.TitleDepth = -1;
            for (int i = 0; i < 2 && chart.TitleBoth; i++)
            {
                chart.Store(chart.Title(2 + i), chart.Text(chart.Title(i)));
            }
        }
    }
}
