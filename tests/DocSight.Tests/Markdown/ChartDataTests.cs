using System.Globalization;
using System.Text;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.ChartXml;

namespace DocSight.Tests.Markdown;

// The data of a chart beyond the category table: scatter and bubble tables (MD-SPC-13), number formats (MD-SPC-14) and the line for the rows past the cap (MD-SPC-15).
public sealed class ChartDataTests
{
    private static string Out(string chart) => Md.Convert(ChartXml.Doc(ChartXml.Para(), chart));

    private static string Num(string? formatCode, params (int Index, string Value)[] points) =>
        (formatCode is null ? string.Empty : $"<c:formatCode>{Md.Xml(formatCode)}</c:formatCode>") + Points(points);

    // A scatter or bubble series: its name and the points of x, y and, for a bubble chart, the size.
    private static string XySer(string? name, string x, string y, string? size = null) =>
        "<c:ser>"
        + (name is null ? string.Empty : $"<c:tx><c:strRef><c:strCache>{Points(name)}</c:strCache></c:strRef></c:tx>")
        + $"<c:xVal><c:numRef><c:numCache>{x}</c:numCache></c:numRef></c:xVal><c:yVal><c:numRef><c:numCache>{y}</c:numCache></c:numRef></c:yVal>"
        + (size is null ? string.Empty : $"<c:bubbleSize><c:numRef><c:numCache>{size}</c:numCache></c:numRef></c:bubbleSize>")
        + "</c:ser>";

    private static string ValueSer(string name, string categories, string numbers) =>
        $"<c:ser><c:tx><c:strRef><c:strCache>{Points(name)}</c:strCache></c:strRef></c:tx><c:cat><c:numRef><c:numCache>{Num("General", [.. categories.Split(',').Select(static (c, i) => (i, c))])}</c:numCache></c:numRef></c:cat>"
        + $"<c:val><c:numRef><c:numCache>{numbers}</c:numCache></c:numRef></c:val></c:ser>";

    [Fact]
    public void MD_SPC_13_ScatterChartWritesItsTitleAndOneRowForEachPointWithTheNameOfItsSeries()
    {
        string chart = Part(
            Title("Growth"),
            "",
            XySer("Plot A", Num("General", (0, "1.5"), (1, "2")), Num("General", (0, "10"), (1, "20"))),
            XySer("Plot B", Num("General", (0, "3")), Num("General", (0, "30"))));

        Assert.Equal("**Growth**\n\n| Series | x | y |\n| --- | --- | --- |\n| Plot A | 1.5 | 10 |\n| Plot A | 2 | 20 |\n| Plot B | 3 | 30 |\n", Out(chart));
    }

    [Fact]
    public void MD_SPC_13_BubbleChartHasASizeColumnAndAMissingPointLeavesItsCellEmpty()
    {
        string chart = Part("", "", XySer("B", Num(null, (0, "1"), (1, "2")), Num(null, (0, "10"), (2, "30")), Num(null, (0, "5"), (1, "6"))));

        Assert.Equal("| Series | x | y | size |\n| --- | --- | --- | --- |\n| B | 1 | 10 | 5 |\n| B | 2 |  | 6 |\n| B |  | 30 |  |\n", Out(chart));
    }

    [Fact]
    public void MD_SPC_13_ASeriesWithCategoriesWritesTheCategoryTableAndTheScatterTableFollows()
    {
        string chart = Part(
            "",
            "",
            Ser("Units", Points("North"), Points("10")),
            XySer("Plot", Num(null, (0, "1")), Num(null, (0, "2"))));

        Assert.Equal("|  | Units |\n| --- | --- |\n| North | 10 |\n\n| Series | x | y |\n| --- | --- | --- |\n| Plot | 1 | 2 |\n", Out(chart));
    }

    [Fact]
    public void MD_SPC_13_ScatterTableInATableCellIsFlattenedLikeAnyChartTable()
    {
        string chart = Part("", "", XySer("S", Num(null, (0, "1")), Num(null, (0, "2"))));
        string body = Tbl.Table(Tbl.Tr(Tbl.Tc(Md.P(Run())), Tbl.Cell("other")));

        Assert.Equal("|  |  |\n| --- | --- |\n| Series / x / y<br>S / 1 / 2 | other |\n", Md.Convert(ChartXml.Doc(body, chart)));
    }

    [Fact]
    public void MD_SPC_14_NumbersAreWrittenByTheirFormatCodeAndAnyOtherCodeKeepsTheStoredText()
    {
        string chart = Part(
            "",
            "",
            ValueSer("pct", "a,b", Num("0.0%", (0, "0.0969"), (1, "0.96000000000000008"))),
            ValueSer("plain", "a,b", Num("General", (0, "6.9891449789917401E-5"), (1, "0.30000000000000004"))),
            ValueSer("money", "a,b", Num("\"$\"#,##0.00", (0, "1234567.891"), (1, "-5"))),
            ValueSer("odd", "a,b", Num("0.00E+00", (0, "1234.5"), (1, "x"))));

        Assert.Equal(
            "|  | pct | plain | money | odd |\n| --- | --- | --- | --- | --- |\n| a | 9.7% | 0.0000698914497899174 | $1,234,567.89 | 1234.5 |\n| b | 96.0% | 0.30000000000000004 | -$5.00 | x |\n",
            Out(chart));
    }

    [Fact]
    public void MD_SPC_14_AFormatCodeOfThePointWinsAndOneOver128BytesKeepsTheStoredText()
    {
        string longCode = "0.00" + new string(' ', 140);
        string cache = Num("0", (0, "2.5"), (1, "2.5"), (2, "1.234"), (3, "n/a"))
            .Replace("<c:pt idx=\"0\">", "<c:pt idx=\"0\" formatCode=\"0.00\">", StringComparison.Ordinal)
            .Replace("<c:pt idx=\"2\">", $"<c:pt idx=\"2\" formatCode=\"{longCode}\">", StringComparison.Ordinal);
        string chart = Part("", "", Ser("v", Points("a", "b", "c", "d"), cache));

        Assert.Equal("|  | v |\n| --- | --- |\n| a | 2.50 |\n| b | 3 |\n| c | 1.234 |\n| d | n/a |\n", Out(chart));
    }

    [Fact]
    public void MD_SPC_14_NumbersWithoutAFormatCodeAreGeneralAndTextCategoriesAreNeverChanged()
    {
        string chart = Part("", "", Ser("v", Points("1.0", "007"), Points("1.50", "2")));

        Assert.Equal("|  | v |\n| --- | --- |\n| 1.0 | 1.5 |\n| 007 | 2 |\n", Out(chart));
    }

    [Fact]
    public void MD_SPC_15_RowsPastTheCapAreCountedInOneLineAfterTheTables()
    {
        string markdown = Out(Grid(rows: 130, series: 1));

        Assert.EndsWith("| c127 | 0.127 |\n\n**\\[DocSight: 2 more chart rows not written]**\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_SPC_15_TheLineCountsTheCategoryPointsAndTheScatterPointsPastTheCap()
    {
        string categories = Points([.. Enumerable.Range(0, 129).Select(static i => i.ToString(CultureInfo.InvariantCulture))]);
        string values = Points([.. Enumerable.Range(0, 129).Select(static i => i.ToString(CultureInfo.InvariantCulture))]);
        string xs = Num(null, [.. Enumerable.Range(0, 131).Select(static i => (i, i.ToString(CultureInfo.InvariantCulture)))]);
        string chart = Part("", "", Ser("v", categories, values), XySer("P", xs, xs));

        string markdown = Out(chart);

        Assert.EndsWith("\n\n**\\[DocSight: 4 more chart rows not written]**\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_SPC_15_AChartAtTheCapWritesNoLine()
    {
        Assert.DoesNotContain("DocSight:", Out(Grid(rows: 128, series: 1)), StringComparison.Ordinal);
    }
}
