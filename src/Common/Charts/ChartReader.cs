using System.Buffers.Text;
using Sight.Common.Text;
using Sight.Common.Xml;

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

    // The parts of a series, as bits of ChartBuffer.Seen: the name, the categories, the values, and the three of a scatter or bubble series.
    private const int XVal = 8;
    private const int YVal = 16;
    private const int BubbleSize = 32;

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
                case ChartEventKind.Text when chart.ValueDepth >= 0 || chart.TitleDepth >= 0 || chart.FormatDepth >= 0:
                    StoreText(xml, chart);
                    chart.ParaText |= chart.ParaDepth >= 0 && Utf8WhiteSpace.HasNonWhiteSpace(xml.RawText);
                    break;
                case ChartEventKind.End:
                    End(xml.Depth, chart);
                    break;
            }
        }

        chart.Complete();
    }

    private static bool Is(ReadOnlySpan<byte> local, ReadOnlySpan<byte> name) => local.SequenceEqual(name);

    private static void Start<TXml>(TXml xml, ChartBuffer chart)
        where TXml : IChartXml
    {
        int depth = xml.Depth;
        ReadOnlySpan<byte> local = xml.LocalName;
        if (xml.Namespace == ChartNamespace.ChartExtension)
        {
            StartExtension(local, depth, chart);
        }
        else if (chart.TitleDepth >= 0)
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
            // With ChartTitleOnly the chart title is the title of c:chart, and an axis title is never promoted to it.
            bool titleOnly = chart.Has(ChartOptions.ChartTitleOnly);
            bool first = !chart.TitleSeen && (!titleOnly || (chart.ChartDepth >= 0 && depth == chart.ChartDepth + 1));
            bool axis = chart.AxisDepth >= 0 && depth == chart.AxisDepth + 1 && !chart.AxisTitleSeen;
            if (first || axis)
            {
                (chart.TitleDepth, chart.TitleBase, chart.TitleBoth) = (depth, first ? 0 : 2, first && axis);
                chart.TitleSeen |= first || !titleOnly;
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
            chart.BeginSeries(depth);
        }
        else if (Is(local, "chart"u8) && chart.ChartDepth < 0)
        {
            chart.ChartDepth = depth;
        }
        else if (Is(local, "catAx"u8) && !chart.AxisSeen)
        {
            (chart.AxisSeen, chart.AxisDepth) = (true, depth);
        }
    }

    // A filtered list (c15:filteredBarSeries, filteredScatterSeries and the like) holds series that PowerPoint hides. Each c15:ser in it is counted, and nothing of it is read.
    private static void StartExtension(ReadOnlySpan<byte> local, int depth, ChartBuffer chart)
    {
        if (!chart.Has(ChartOptions.HiddenSeries))
        {
            return;
        }

        if (chart.FilteredDepth < 0 && local.StartsWith("filtered"u8) && local.EndsWith("Series"u8))
        {
            chart.FilteredDepth = depth;
        }
        else if (chart.FilteredDepth >= 0 && depth == chart.FilteredDepth + 1 && Is(local, "ser"u8))
        {
            chart.HiddenSeries++;
        }
    }

    // The part that an element of a series starts, or 0.
    private static int SeriesPart(ReadOnlySpan<byte> local, ChartBuffer chart)
    {
        if (Is(local, "tx"u8))
        {
            return 1;
        }

        if (Is(local, "cat"u8))
        {
            return 2;
        }

        if (Is(local, "val"u8))
        {
            return 4;
        }

        if (!chart.Has(ChartOptions.XyTable))
        {
            return 0;
        }

        return Is(local, "xVal"u8) ? XVal : Is(local, "yVal"u8) ? YVal : Is(local, "bubbleSize"u8) ? BubbleSize : 0;
    }

    // A cache of numbers starts the format of the series, and its c:formatCode changes it. A cache of text holds no numbers. Returns whether the element was one of these.
    private static bool StartNumberElement<TXml>(TXml xml, ChartBuffer chart)
        where TXml : IChartXml
    {
        ReadOnlySpan<byte> local = xml.LocalName;
        if (Is(local, "numCache"u8) || Is(local, "numLit"u8))
        {
            chart.BeginNumbers();
        }
        else if (chart.Numeric && chart.FormatDepth < 0 && Is(local, "formatCode"u8))
        {
            chart.FormatDepth = xml.Depth;
            chart.BeginFormatCode();
            xml.ResetText();
        }
        else
        {
            return false;
        }

        return true;
    }

    // Inside a series: its first tx, cat and val hold the name, the categories and the values. A point is a pt of a cat or a val, and its v is its text.
    private static void StartSeriesElement<TXml>(TXml xml, ChartBuffer chart)
        where TXml : IChartXml
    {
        int depth = xml.Depth;
        ReadOnlySpan<byte> local = xml.LocalName;
        if (chart.PartDepth < 0)
        {
            int kind = SeriesPart(local, chart);
            if (depth == chart.SerDepth + 1 && kind != 0 && (chart.Seen & kind) == 0)
            {
                // The first category or value part makes a category series, whatever came before it. A scatter part of a category series is not read.
                bool read = true;
                if (kind >= XVal)
                {
                    read = chart.ChooseScatter(kind);
                }
                else if (kind != 1)
                {
                    chart.ChooseCategory();
                }

                (chart.PartDepth, chart.Part, chart.Ordinal) = (read ? depth : -1, kind, 0);
                chart.Seen |= kind;
                (chart.Level, chart.Numeric, chart.PointFormatSet) = (-1, false, false);
            }
        }
        else if (chart.Part != 1 && chart.PtDepth < 0 && chart.Has(ChartOptions.NumberFormats) && StartNumberElement(xml, chart))
        {
            // A cache of numbers, or the format code of one.
        }
        else if (chart.Part == 2 && chart.PtDepth < 0 && chart.LvlDepth < 0 && chart.Has(ChartOptions.MultiLevel) && Is(local, "lvl"u8))
        {
            (chart.LvlDepth, chart.Level) = (depth, chart.Level + 1);
        }
        else if (chart.Part != 1 && chart.PtDepth < 0 && Is(local, "pt"u8))
        {
            (chart.PtDepth, chart.Index) = (depth, PointIndex(xml, chart.Ordinal++));
            if (chart.Numeric)
            {
                ReadOnlySpan<byte> code = xml.TryGetFormatCode(out ReadOnlySpan<byte> attribute) ? attribute : default;
                if (IsPlain(code, xml.CleanLiteral(code)))
                {
                    chart.SetPointFormat(code);
                }
                else
                {
                    chart.RejectPointFormat();
                }
            }
        }
        else if (chart.ValueDepth < 0 && Is(local, "v"u8) && (chart.Part == 1 ? !chart.NameSeen : chart.PtDepth >= 0 && depth == chart.PtDepth + 1))
        {
            chart.NameSeen |= chart.Part == 1;
            chart.Target = chart.Part == 1 ? chart.NameSlot() : PointSlot(chart);
            chart.ValueDepth = depth;
            xml.ResetText();
            if (chart.Target >= 0 && !chart.Begin(chart.Target))
            {
                chart.Target = Ignore;
            }
        }
    }

    private static int SeriesSlot(ChartBuffer chart, int column, int row) => column < 0 ? Ignore : chart.Cell(column, row);

    // The index of a point, or its place in the list when the index is missing or is no unsigned number. An index past the range of an int names a row past any cap,
    // so it becomes int.MaxValue, which the rows compare with their cap before they use it.
    private static int PointIndex<TXml>(TXml xml, int ordinal)
        where TXml : IChartXml
    {
        if (!xml.TryGetIndex(out ReadOnlySpan<byte> raw))
        {
            return ordinal;
        }

        // The lexical form of an xsd:unsignedInt: white space around it, a plus sign, or a minus sign before zeros only.
        ReadOnlySpan<byte> digits = raw.Trim(" \t\r\n"u8);
        bool minus = digits.StartsWith("-"u8);
        digits = minus || digits.StartsWith("+"u8) ? digits[1..] : digits;
        if (digits.IsEmpty || digits.IndexOfAnyExceptInRange((byte)'0', (byte)'9') >= 0 || (minus && digits.IndexOfAnyExcept((byte)'0') >= 0))
        {
            return ordinal;
        }

        return Utf8Parser.TryParse(digits, out uint index, out int used) && used == digits.Length ? (int)Math.Min(index, int.MaxValue) : int.MaxValue;
    }

    // The slot of a point. Only the first series with a category point gives the categories, and they give the rows. Rows beyond the cap are dropped.
    private static int PointSlot(ChartBuffer chart)
    {
        bool category = chart.Part == 2;
        int maxRows = chart.Limits.MaxRows;
        if (chart.Part >= XVal)
        {
            return chart.XyPoint(chart.Part == XVal ? 0 : chart.Part == YVal ? 1 : 2, chart.Index);
        }

        if (category && chart.Level > 0)
        {
            // An outer level of the categories gives a column next to the innermost one, which has been read before it.
            return chart.Owner == chart.Column ? chart.OuterPoint(chart.Level, chart.Index) : Ignore;
        }

        if (category)
        {
            chart.Owner = chart.Owner < 0 ? chart.Column : chart.Owner;
            if (chart.Owner != chart.Column)
            {
                return Ignore;
            }

            chart.Rows = Math.Max(chart.Rows, (int)Math.Min((long)chart.Index + 1, maxRows));
            chart.RowsPast += chart.Index >= maxRows ? 1 : 0;
        }
        else if (chart.Has(ChartOptions.IndexedRows))
        {
            chart.CountValue(chart.Index);
        }

        return chart.Index >= maxRows ? Ignore : SeriesSlot(chart, category ? 0 : chart.Column, chart.Index);
    }

    // A format code is what the entities of its text spell, not the cleaned text. A code that cleaning would change has a control character, or another that the
    // text rules remove, and it is no format: the cells keep their stored text.
    private static void AppendFormatCode<TXml>(TXml xml, ChartBuffer chart)
        where TXml : IChartXml
    {
        ReadOnlySpan<byte> raw = xml.RawText;

        // The decoder turns a reference of at most MaxReferenceBytes into at least one byte, so a text of more than that many bytes for each byte of room cannot fit.
        // This keeps the buffer small, and no other rule says what the reader accepts.
        if (raw.Length > chart.FormatCodeRoom * Utf8XmlText.MaxReferenceBytes)
        {
            chart.RejectFormatCode();
            return;
        }

        Span<byte> buffer = stackalloc byte[ChartNumberFormat.MaxCodeBytes * Utf8XmlText.MaxReferenceBytes];
        ReadOnlySpan<byte> decoded = !xml.IsCData && Utf8XmlText.NeedsDecoding(raw) ? buffer[..Utf8XmlText.Decode(raw, buffer)] : raw;
        if (IsPlain(decoded, xml.CleanText()))
        {
            chart.AppendFormatCode(decoded);
        }
        else
        {
            chart.RejectFormatCode();
        }
    }

    // The one test of a format code, for the element and for the attribute of a point: the text that its characters spell is the text that cleaning leaves.
    private static bool IsPlain(ReadOnlySpan<byte> decoded, ReadOnlySpan<byte> cleaned) => decoded.SequenceEqual(cleaned);

    // Stores a chunk of text in the open slot, cut at the room of the slot. The text is cleaned only when the slot can take it.
    private static void StoreText<TXml>(TXml xml, ChartBuffer chart)
        where TXml : IChartXml
    {
        if (chart.FormatDepth >= 0)
        {
            AppendFormatCode(xml, chart);
            return;
        }

        int slot = chart.ValueDepth >= 0 ? chart.Target : chart.Title(chart.TitleBase + (chart.ParaDepth >= 0 ? 0 : 1));
        if (slot == Ignore || chart.Room(slot) == 0)
        {
            return;
        }

        ReadOnlySpan<byte> text = xml.CleanText();
        int length = Utf8CodePoints.Boundary(text, chart.Room(slot));
        if (length > 0)
        {
            chart.Store(slot, text[..length]);
        }
    }

    private static void End(int depth, ChartBuffer chart)
    {
        if (depth == chart.ValueDepth)
        {
            if (chart.Part != 1 && chart.Has(ChartOptions.NumberFormats))
            {
                chart.FormatOpenCell();
            }

            chart.ValueDepth = -1;
        }
        else if (depth == chart.PtDepth)
        {
            chart.PtDepth = -1;
            chart.PointFormatSet = false;
        }
        else if (depth == chart.FormatDepth)
        {
            chart.FormatDepth = -1;
            chart.EndFormatCode();
        }
        else if (depth == chart.LvlDepth)
        {
            chart.LvlDepth = -1;
        }
        else if (depth == chart.FilteredDepth)
        {
            chart.FilteredDepth = -1;
        }
        else if (depth == chart.PartDepth)
        {
            chart.PartDepth = -1;
        }
        else if (depth == chart.SerDepth)
        {
            chart.EndSeries();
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
