using System.Globalization;
using System.Text;
using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// The data of a chart beyond the category table: scatter and bubble series (PS-CHT-07), several levels of categories (PS-CHT-08), number formats (PS-CHT-09),
// series without categories (PS-CHT-10), the title of the chart (PS-CHT-03) and extended charts (PS-CHT-06, PS-CHT-12).
public sealed partial class ChartTests
{
    private const string ExtendedNamespace = "http://schemas.microsoft.com/office/drawing/2014/chartex";

    private static string NumPts(string? formatCode, params (int Index, string Text)[] points) =>
        (formatCode is null ? string.Empty : $"<c:formatCode>{Pml.Xml(formatCode)}</c:formatCode>") + string.Concat(points.Select(static p => Pt(p.Index, p.Text)));

    private static string Name(string? name) =>
        name is null ? string.Empty : $"<c:tx><c:strRef><c:strCache><c:pt idx=\"0\"><c:v>{Pml.Xml(name)}</c:v></c:pt></c:strCache></c:strRef></c:tx>";

    // A scatter or bubble series: the points of x, y and, for a bubble chart, the size.
    private static string XySer(string? name, string x, string y, string? size = null) =>
        $"<c:ser>{Name(name)}<c:xVal><c:numRef><c:numCache>{x}</c:numCache></c:numRef></c:xVal><c:yVal><c:numRef><c:numCache>{y}</c:numCache></c:numRef></c:yVal>"
        + (size is null ? string.Empty : $"<c:bubbleSize><c:numRef><c:numCache>{size}</c:numCache></c:numRef></c:bubbleSize>")
        + "</c:ser>";

    private static string ValueSer(string? name, string categories, string valueCache, bool strCategories = true) =>
        $"<c:ser>{Name(name)}"
        + (categories.Length == 0 ? string.Empty : strCategories ? $"<c:cat><c:strRef><c:strCache>{categories}</c:strCache></c:strRef></c:cat>" : $"<c:cat>{categories}</c:cat>")
        + $"<c:val><c:numRef><c:numCache>{valueCache}</c:numCache></c:numRef></c:val></c:ser>";

    private static string Level(params (int Index, string Text)[] points) =>
        "<c:lvl>" + string.Concat(points.Select(static p => Pt(p.Index, p.Text))) + "</c:lvl>";

    private static string MultiLevelCategories(params string[] levels) =>
        $"<c:multiLvlStrRef><c:multiLvlStrCache>{string.Concat(levels)}</c:multiLvlStrCache></c:multiLvlStrRef>";

    [Fact]
    public void PS_CHT_07_ScatterChartWritesOneRowForEachPointWithTheNameOfItsSeries()
    {
        string chart = ChartPart(
            Title("Growth"),
            null,
            XySer("Plot A", NumPts("General", (0, "1.5"), (1, "2")), NumPts("General", (0, "10"), (1, "20"))),
            XySer("Plot B", NumPts("General", (0, "3")), NumPts("General", (0, "30"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n**Growth**\n\n| Series | x | y |\n| --- | --- | --- |\n| Plot A | 1.5 | 10 |\n| Plot A | 2 | 20 |\n| Plot B | 3 | 30 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_07_BubbleChartHasASizeColumn()
    {
        string chart = ChartPart(null, null, XySer("B", NumPts(null, (0, "1")), NumPts(null, (0, "2")), NumPts(null, (0, "3"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n| Series | x | y | size |\n| --- | --- | --- | --- |\n| B | 1 | 2 | 3 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_07_PointsOfOneRowAreMatchedByTheirIndexAndNothingShifts()
    {
        string chart = ChartPart(
            null,
            null,
            XySer("S", NumPts(null, (0, "1"), (1, "2"), (3, "4")), NumPts(null, (0, "10"), (2, "30"), (3, "40"))),
            XySer("T", NumPts(null, (0, "5")), NumPts(null, (0, "50"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n| Series | x | y |\n| --- | --- | --- |\n| S | 1 | 10 |\n| S | 2 |  |\n| S |  | 30 |\n| S | 4 | 40 |\n| T | 5 | 50 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_07_RowsPastTheCapAreCountedInTheRowsLineAndSeriesPastTheCapInTheSeriesLine()
    {
        string chart = ChartPart(
            null,
            null,
            XySer("S", NumPts(null, (0, "1"), (1, "2"), (2, "3"), (3, "4"), (4, "5")), NumPts(null, (0, "1"), (1, "2"), (2, "3"), (3, "4"), (4, "5"))),
            XySer("T", NumPts(null, (0, "9")), NumPts(null, (0, "9"))));

        string markdown = Convert(Deck(ChartFrame(), chart), new PptxLimits { MaxChartRows = 3, MaxChartSeries = 1 });

        Assert.Equal("# Slide 1\n\n| Series | x | y |\n| --- | --- | --- |\n| S | 1 | 1 |\n| S | 2 | 2 |\n| S | 3 | 3 |\n\n> **[PptSight: 1 more chart series not written]**\n\n> **[PptSight: 2 more chart scatter rows not written]**\n", markdown);
    }

    [Fact]
    public void PS_CHT_07_NamesOfCategorySeriesPastTheCapGiveTheirTextBackSoALaterScatterSeriesIsWritten()
    {
        var series = new List<string> { Ser("A", Points(Pt(0, "US")), Points(Pt(0, "1"))), Ser("B", Points(Pt(0, "US")), Points(Pt(0, "2"))) };
        for (int i = 0; i < 8; i++)
        {
            series.Add(Ser(new string('n', 250) + i, Points(Pt(0, "US")), Points(Pt(0, "3"))));
        }

        series.Add(XySer("P", NumPts(null, (0, "7")), NumPts(null, (0, "8"))));

        string markdown = Convert(Deck(ChartFrame(), ChartPart(null, null, [.. series])), new PptxLimits { MaxChartSeries = 2, MaxChartTextBytes = 1024 });

        Assert.Contains("| P | 7 | 8 |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_CHT_07_ScatterPartsOfASeriesThatBecomesACategorySeriesGiveTheirTextBack()
    {
        string digits = new('1', 250);
        var series = new List<string> { Ser("A", Points(Pt(0, "US")), Points(Pt(0, "1"))), Ser("B", Points(Pt(0, "US")), Points(Pt(0, "2"))) };
        for (int i = 0; i < 6; i++)
        {
            series.Add(
                $"<c:ser>{Name(new string('n', 250) + i)}<c:xVal><c:numRef><c:numCache>{NumPts(null, (0, digits), (1, digits))}</c:numCache></c:numRef></c:xVal>"
                + $"<c:cat><c:strRef><c:strCache>{Pt(0, "US")}</c:strCache></c:strRef></c:cat><c:val><c:numRef><c:numCache>{Pt(0, "3")}</c:numCache></c:numRef></c:val></c:ser>");
        }

        series.Add(XySer("P", NumPts(null, (0, "7")), NumPts(null, (0, "8"))));

        string markdown = Convert(Deck(ChartFrame(), ChartPart(null, null, [.. series])), new PptxLimits { MaxChartSeries = 2, MaxChartTextBytes = 1024 });

        Assert.Contains("| P | 7 | 8 |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_CHT_07_ChartWithCategorySeriesAndScatterSeriesWritesTheCategoryTableFirst()
    {
        string chart = ChartPart(
            null,
            null,
            Ser("Units", Points(Pt(0, "North")), Points(Pt(0, "10"))),
            XySer("Plot", NumPts(null, (0, "1")), NumPts(null, (0, "2"))),
            Ser("Costs", Points(Pt(0, "North")), Points(Pt(0, "7"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | Units | Costs |\n| --- | --- | --- |\n| North | 10 | 7 |\n\n| Series | x | y |\n| --- | --- | --- |\n| Plot | 1 | 2 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_07_ScatterSeriesThatAlsoHasValuesKeepsItsValuesAndNotItsPoints()
    {
        string both = $"<c:ser>{Name("Mixed")}<c:cat><c:strRef><c:strCache>{Pt(0, "a")}</c:strCache></c:strRef></c:cat><c:val><c:numRef><c:numCache>{Pt(0, "5")}</c:numCache></c:numRef></c:val>"
            + $"<c:xVal><c:numRef><c:numCache>{Pt(0, "1")}</c:numCache></c:numRef></c:xVal><c:yVal><c:numRef><c:numCache>{Pt(0, "2")}</c:numCache></c:numRef></c:yVal></c:ser>";

        string markdown = Convert(Deck(ChartFrame(), ChartPart(null, null, both)));

        Assert.Equal("# Slide 1\n\n|  | Mixed |\n| --- | --- |\n| a | 5 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_08_EachLevelOfTheCategoriesGivesAColumnAndTheOuterValueIsRepeated()
    {
        string categories = MultiLevelCategories(
            Level((0, "Jan"), (1, "Feb"), (2, "Mar"), (3, "Apr")),
            Level((0, "Q1"), (3, "Q2")));
        string chart = ChartPart(null, "<c:title><c:tx><c:rich><a:p><a:r><a:t>Month</a:t></a:r></a:p></c:rich></c:tx></c:title>", ValueSer("Sales", categories, NumPts(null, (0, "1"), (1, "2"), (2, "3"), (3, "4")), strCategories: false));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | Month | Sales |\n| --- | --- | --- |\n| Q1 | Jan | 1 |\n| Q1 | Feb | 2 |\n| Q1 | Mar | 3 |\n| Q2 | Apr | 4 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_08_ThreeLevelsAreWrittenOutermostFirstAndLevelsPastTheCapAreCounted()
    {
        string nine = MultiLevelCategories(Enumerable.Range(0, 9).Select(static level => Level((0, "L" + level.ToString(CultureInfo.InvariantCulture)))).ToArray());
        string markdown = Convert(Deck(ChartFrame(), ChartPart(null, null, ValueSer("v", nine, NumPts(null, (0, "1")), strCategories: false))));

        Assert.StartsWith("# Slide 1\n\n|  |  |  |  |  |  |  |  | v |\n", markdown, StringComparison.Ordinal);
        Assert.Contains("| L7 | L6 | L5 | L4 | L3 | L2 | L1 | L0 | 1 |", markdown, StringComparison.Ordinal);
        Assert.EndsWith("> **[PptSight: 1 more chart category levels not written]**\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_CHT_08_AnOuterValueCoversTheRowsUpToTheNextOuterIndexAndARowWithoutTextStaysOut()
    {
        string categories = MultiLevelCategories(Level((0, "a"), (2, "c")), Level((0, "X"), (1, "Y")));
        string chart = ChartPart(null, null, ValueSer("v", categories, NumPts(null, (0, "1"), (2, "3")), strCategories: false));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  |  | v |\n| --- | --- | --- |\n| X | a | 1 |\n| Y | c | 3 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_09_NumbersAreWrittenByTheirFormatCode()
    {
        string cache = NumPts("0.0%", (0, "0.0969"), (1, "0.96000000000000008"))
            + string.Empty;
        string chart = ChartPart(
            null,
            null,
            ValueSer("pct", Points(Pt(0, "a"), Pt(1, "b")), cache),
            ValueSer("plain", string.Empty, NumPts("General", (0, "6.9891449789917401E-5"), (1, "0.96000000000000008"))),
            ValueSer("money", string.Empty, NumPts("\"$\"#,##0.00", (0, "1234567.891"), (1, "-5"))),
            ValueSer("odd", string.Empty, NumPts("0.00E+00", (0, "1234.5"), (1, "x"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal(
            "# Slide 1\n\n|  | pct | plain | money | odd |\n| --- | --- | --- | --- | --- |\n| a | 9.7% | 0.0000698914497899174 | $1,234,567.89 | 1234.5 |\n| b | 96.0% | 0.9600000000000001 | -$5.00 | x |\n",
            markdown);
    }

    [Fact]
    public void PS_CHT_09_AFormatCodeOfThePointWinsOverTheOneOfTheSeriesAndTextThatIsNoNumberStays()
    {
        string cache = NumPts("0", (0, "2.5")).Replace("<c:pt idx=\"0\">", "<c:pt idx=\"0\" formatCode=\"0.00\">", StringComparison.Ordinal) + Pt(1, "2.5") + Pt(2, "n/a");
        string chart = ChartPart(null, null, ValueSer("v", Points(Pt(0, "a"), Pt(1, "b"), Pt(2, "c")), cache));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | v |\n| --- | --- |\n| a | 2.50 |\n| b | 3 |\n| c | n/a |\n", markdown);
    }

    [Fact]
    public void PS_CHT_09_NumbersOfAChartWithoutFormatCodeAreWrittenAsGeneralButTextCategoriesAreNeverChanged()
    {
        string chart = ChartPart(null, null, ValueSer("v", Points(Pt(0, "1.0"), Pt(1, "007")), Points(Pt(0, "1.50"), Pt(1, "2"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | v |\n| --- | --- |\n| 1.0 | 1.5 |\n| 007 | 2 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_10_SeriesWithValuesButNoCategoriesWriteARowForEachValueIndexUnderAnEmptyFirstColumn()
    {
        string chart = ChartPart(
            null,
            null,
            ValueSer("one", string.Empty, NumPts(null, (0, "1"), (2, "3"))),
            ValueSer("two", string.Empty, NumPts(null, (0, "4"), (1, "5"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | one | two |\n| --- | --- | --- |\n|  | 1 | 4 |\n|  |  | 5 |\n|  | 3 |  |\n", markdown);
    }

    [Fact]
    public void PS_CHT_03_AnAxisTitleIsNeverTheTitleOfTheChart()
    {
        string axisOnly = "<c:valAx><c:title><c:tx><c:rich><a:p><a:r><a:t>Euros</a:t></a:r></a:p></c:rich></c:tx></c:title></c:valAx>";
        string chart = ChartPart(null, null, Ser("v", Points(Pt(0, "a")), Points(Pt(0, "1")))).Replace("<c:catAx>", axisOnly + "<c:catAx><c:title><c:tx><c:rich><a:p><a:r><a:t>Region</a:t></a:r></a:p></c:rich></c:tx></c:title>", StringComparison.Ordinal);

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n| Region | v |\n| --- | --- |\n| a | 1 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_02_TheRowsLineCountsThePointsThatWereLeftOutAndNotTheDistanceOfTheIndex()
    {
        string chart = ChartPart(null, null, Ser("v", Points(Pt(0, "a"), Pt(2000000000, "z")), Points(Pt(0, "1"), Pt(2000000000, "9"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | v |\n| --- | --- |\n| a | 1 |\n\n> **[PptSight: 1 more chart rows not written]**\n", markdown);
    }

    [Fact]
    public void PS_CHT_13_SeriesOfAFilteredListAreNotReadAndTheirCountIsWrittenInALine()
    {
        string hidden = $"<c:extLst><c:ext uri=\"{{x}}\"><c15:filteredBarSeries xmlns:c15=\"http://schemas.microsoft.com/office/drawing/2012/chart\"><c15:ser>{Name("Hidden")}<c:val><c:numRef><c:numCache>{Pt(0, "99")}</c:numCache></c:numRef></c:val></c15:ser></c15:filteredBarSeries></c:ext></c:extLst>";
        string chart = ChartPart(null, null, Ser("Shown", Points(Pt(0, "a")), Points(Pt(0, "1"))) + hidden);

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | Shown |\n| --- | --- |\n| a | 1 |\n\n> **[PptSight: 1 hidden chart series not written]**\n", markdown);
    }

    private static string HiddenList(string kind, int count) =>
        $"<c:extLst><c:ext uri=\"{{x}}\"><c15:{kind} xmlns:c15=\"http://schemas.microsoft.com/office/drawing/2012/chart\">"
        + string.Concat(Enumerable.Range(0, count).Select(static i => $"<c15:ser>{Name("H" + i.ToString(CultureInfo.InvariantCulture))}<c:val><c:numRef><c:numCache>{Pt(0, "99")}</c:numCache></c:numRef></c:val></c15:ser>"))
        + $"</c15:{kind}></c:ext></c:extLst>";

    [Fact]
    public void PS_CHT_13_HiddenSeriesOfSeveralFilteredListsAreCountedTogetherAndAChartWithOnlyHiddenSeriesWritesItsAltTextAndTheLine()
    {
        string lists = HiddenList("filteredBarSeries", 2) + HiddenList("filteredScatterSeries", 3);

        string markdown = Convert(Deck(ChartFrame("descr=\"Hidden\""), ChartPart(null, null, lists)));

        Assert.Equal("# Slide 1\n\nHidden\n\n> **[PptSight: 5 hidden chart series not written]**\n", markdown);
    }

    [Fact]
    public void PS_CHT_13_TheLinesAfterAChartComeInTheOrderSeriesRowsScatterRowsHiddenSeriesLevels()
    {
        string nine = MultiLevelCategories(Enumerable.Range(0, 9).Select(static level => Level((0, "L" + level.ToString(CultureInfo.InvariantCulture)), (1, "x"))).ToArray());
        string chart = ChartPart(
            null,
            null,
            XySer("P", NumPts(null, (0, "1"), (1, "2")), NumPts(null, (0, "3"), (1, "4"))),
            ValueSer("A", nine, NumPts(null, (0, "1"), (1, "2")), strCategories: false),
            ValueSer("B", string.Empty, NumPts(null, (0, "5"))) + HiddenList("filteredBarSeries", 1));

        string markdown = Convert(Deck(ChartFrame(), chart), new PptxLimits { MaxChartRows = 1, MaxChartSeries = 1 });

        Assert.Equal(
            "# Slide 1\n\n|  |  |  |  |  |  |  |  | A |\n| --- | --- | --- | --- | --- | --- | --- | --- | --- |\n| L7 | L6 | L5 | L4 | L3 | L2 | L1 | L0 | 1 |\n\n"
            + "| Series | x | y |\n| --- | --- | --- |\n| P | 1 | 3 |\n\n"
            + "> **[PptSight: 1 more chart series not written]**\n\n> **[PptSight: 1 more chart rows not written]**\n\n> **[PptSight: 1 more chart scatter rows not written]**\n\n"
            + "> **[PptSight: 1 hidden chart series not written]**\n\n> **[PptSight: 1 more chart category levels not written]**\n",
            markdown);
    }

    [Fact]
    public void PS_CHT_07_ASparseSeriesDoesNotUseTheRowsOfTheSeriesAfterIt()
    {
        string chart = ChartPart(
            null,
            null,
            XySer("A", NumPts(null, (0, "1"), (2000000000, "2")), NumPts(null, (0, "10"), (2000000000, "20"))),
            XySer("B", NumPts(null, (0, "3"), (1, "4")), NumPts(null, (0, "30"), (1, "40"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n| Series | x | y |\n| --- | --- | --- |\n| A | 1 | 10 |\n| B | 3 | 30 |\n| B | 4 | 40 |\n\n> **[PptSight: 1 more chart scatter rows not written]**\n", markdown);
    }

    [Fact]
    public void PS_CHT_07_RowsOfASeriesThatNoPointReachesAreClosedUpBeforeTheNextSeries()
    {
        string chart = ChartPart(
            null,
            null,
            XySer("A", NumPts(null, (0, "1"), (4, "2")), NumPts(null, (0, "10"), (4, "20"))),
            XySer("B", NumPts(null, (0, "3"), (1, "4"), (2, "5")), NumPts(null, (0, "30"), (1, "40"), (2, "50"))));

        string markdown = Convert(Deck(ChartFrame(), chart), new PptxLimits { MaxChartRows = 6 });

        Assert.Equal("# Slide 1\n\n| Series | x | y |\n| --- | --- | --- |\n| A | 1 | 10 |\n| A | 2 | 20 |\n| B | 3 | 30 |\n| B | 4 | 40 |\n| B | 5 | 50 |\n", markdown);
    }

    // A point whose idx is spelled as the test gives it.
    private static string PtAt(string idx, string text) => $"<c:pt idx=\"{idx}\"><c:v>{Pml.Xml(text)}</c:v></c:pt>";

    [Fact]
    public void PS_CHT_07_AScatterSeriesPastTheCapDoesNotGiveItsNameToTheNextCategorySeries()
    {
        string chart = ChartPart(
            null,
            null,
            XySer("Plot A", NumPts(null, (0, "1")), NumPts(null, (0, "2"))),
            XySer("Plot B", NumPts(null, (0, "3")), NumPts(null, (0, "4"))),
            XySer("Dropped", NumPts(null, (0, "5")), NumPts(null, (0, "6"))),
            Ser("Revenue", Points(Pt(0, "US")), Points(Pt(0, "5"))));

        string markdown = Convert(Deck(ChartFrame(), chart), new PptxLimits { MaxChartSeries = 2 });

        Assert.Equal(
            "# Slide 1\n\n|  | Revenue |\n| --- | --- |\n| US | 5 |\n\n| Series | x | y |\n| --- | --- | --- |\n| Plot A | 1 | 2 |\n| Plot B | 3 | 4 |\n\n> **[PptSight: 1 more chart series not written]**\n",
            markdown);
    }

    [Fact]
    public void PS_CHT_07_ASeriesWhoseScatterPartsComeFirstStaysACategorySeriesWhenCategoriesAndValuesFollow()
    {
        string reversed = $"<c:ser>{Name("S")}<c:xVal><c:numRef><c:numCache>{Pt(0, "1")}{Pt(1, "2")}</c:numCache></c:numRef></c:xVal><c:yVal><c:numRef><c:numCache>{Pt(0, "10")}</c:numCache></c:numRef></c:yVal>"
            + $"<c:cat><c:strRef><c:strCache>{Pt(0, "US")}</c:strCache></c:strRef></c:cat><c:val><c:numRef><c:numCache>{Pt(0, "5")}</c:numCache></c:numRef></c:val></c:ser>";

        string markdown = Convert(Deck(ChartFrame(), ChartPart(null, null, reversed, XySer("P", NumPts(null, (0, "7")), NumPts(null, (0, "8"))))));

        Assert.Equal("# Slide 1\n\n|  | S |\n| --- | --- |\n| US | 5 |\n\n| Series | x | y |\n| --- | --- | --- |\n| P | 7 | 8 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_07_TheNameOfASeriesThatBecomesACategorySeriesIsKeptWhenTheScatterCapIsFull()
    {
        string cat = $"<c:cat><c:strRef><c:strCache>{Pt(0, "US")}</c:strCache></c:strRef></c:cat><c:val><c:numRef><c:numCache>{Pt(0, "5")}</c:numCache></c:numRef></c:val>";
        string mixed = $"<c:ser><c:xVal><c:numRef><c:numCache>{Pt(0, "1")}</c:numCache></c:numRef></c:xVal><c:yVal><c:numRef><c:numCache>{Pt(0, "2")}</c:numCache></c:numRef></c:yVal>{Name("Revenue")}{cat}</c:ser>";
        string[] scatter = [.. Enumerable.Range(0, 2).Select(static i => XySer("Plot" + i, NumPts(null, (0, "1")), NumPts(null, (0, "2"))))];

        string markdown = Convert(Deck(ChartFrame(), ChartPart(null, null, [.. scatter, mixed])), new PptxLimits { MaxChartSeries = 2 });

        Assert.Contains("|  | Revenue |\n| --- | --- |\n| US | 5 |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_CHT_07_TheNameOfASeriesThatBecomesACategorySeriesIsKeptWhenItsScatterPointsUsedUpTheText()
    {
        string filler = new('x', 250);
        string points = NumPts(null, [.. Enumerable.Range(0, 512).Select(i => (i, filler))]);
        string mixed = $"<c:ser><c:xVal><c:numRef><c:numCache>{points}</c:numCache></c:numRef></c:xVal><c:yVal><c:numRef><c:numCache>{points}</c:numCache></c:numRef></c:yVal>"
            + $"<c:bubbleSize><c:numRef><c:numCache>{points}</c:numCache></c:numRef></c:bubbleSize>{Name("Revenue")}"
            + $"<c:cat><c:strRef><c:strCache>{Pt(0, "US")}</c:strCache></c:strRef></c:cat><c:val><c:numRef><c:numCache>{Pt(0, "5")}</c:numCache></c:numRef></c:val></c:ser>";

        string markdown = Convert(Deck(ChartFrame(), ChartPart(null, null, mixed)));

        Assert.Equal("# Slide 1\n\n|  | Revenue |\n| --- | --- |\n| US | 5 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_07_TheNameOfAScatterSeriesThatComesBeforeItsPointsIsKeptWhenThePointsUseUpTheText()
    {
        string filler = new('x', 250);
        string points = NumPts(null, [.. Enumerable.Range(0, 512).Select(i => (i, filler))]);

        string markdown = Convert(Deck(ChartFrame(), ChartPart(null, null, XySer("Revenue", points, points, points))));

        Assert.Contains("\n| Revenue | ", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_CHT_07_TheNameOfASeriesIsKeptWhateverTheOrderOfItsNameAndItsParts()
    {
        string name = Name("N");
        string cat = $"<c:cat><c:strRef><c:strCache>{Pt(0, "US")}</c:strCache></c:strRef></c:cat>";
        string val = $"<c:val><c:numRef><c:numCache>{Pt(0, "5")}</c:numCache></c:numRef></c:val>";
        string xy = $"<c:xVal><c:numRef><c:numCache>{Pt(0, "1")}</c:numCache></c:numRef></c:xVal><c:yVal><c:numRef><c:numCache>{Pt(0, "2")}</c:numCache></c:numRef></c:yVal>";
        string[] orders = [$"{xy}{name}{cat}{val}", $"{xy}{cat}{val}{name}", $"{cat}{xy}{val}{name}", $"{val}{name}{cat}{xy}"];

        foreach (string order in orders)
        {
            string markdown = Convert(Deck(ChartFrame(), ChartPart(null, null, $"<c:ser>{order}</c:ser>")));

            Assert.Equal("# Slide 1\n\n|  | N |\n| --- | --- |\n| US | 5 |\n", markdown);
        }

        string scatter = Convert(Deck(ChartFrame(), ChartPart(null, null, $"<c:ser>{xy}{name}</c:ser>")));

        Assert.Equal("# Slide 1\n\n| Series | x | y |\n| --- | --- | --- |\n| N | 1 | 2 |\n", scatter);
    }

    [Fact]
    public void PS_CHT_04_APointIndexPastTheSignedRangeNamesARowPastTheCapAndOnlyAMalformedIndexTakesItsPlaceInTheList()
    {
        string categories = Points(Pt(0, "A"), PtAt("2147483648", "B"), PtAt("4294967295", "C"), PtAt("99999999999999999999", "D"), PtAt("x", "E"), PtAt("-1", "F"));
        string values = Points(Pt(0, "100"), PtAt("2147483648", "200"), PtAt("4294967295", "300"), PtAt("99999999999999999999", "400"), PtAt("x", "500"), PtAt("-1", "600"));

        string markdown = Convert(Deck(ChartFrame(), ChartPart(null, null, Ser("v", categories, values))));

        Assert.Equal(
            "# Slide 1\n\n|  | v |\n| --- | --- |\n| A | 100 |\n| E | 500 |\n| F | 600 |\n\n> **[PptSight: 3 more chart rows not written]**\n",
            markdown);
    }

    [Fact]
    public void PS_CHT_07_AScatterPointIndexPastTheSignedRangeIsPastTheRowCapAndIsCounted()
    {
        string chart = ChartPart(null, null, XySer("S", NumPts(null, (0, "1"), (1, "2")).Replace("idx=\"1\"", "idx=\"2147483648\"", StringComparison.Ordinal), NumPts(null, (0, "10"), (1, "20")).Replace("idx=\"1\"", "idx=\"2147483648\"", StringComparison.Ordinal)));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n| Series | x | y |\n| --- | --- | --- |\n| S | 1 | 10 |\n\n> **[PptSight: 1 more chart scatter rows not written]**\n", markdown);
    }

    [Fact]
    public void PS_CHT_09_AFormatCodeThatNeedsACharacterReferenceForAControlCharacterIsNotAFormatAndKeepsTheStoredText()
    {
        string cache = "<c:formatCode>0\"&#10;kg\"</c:formatCode>" + Pt(0, "1.7");
        string chart = ChartPart(null, null, ValueSer("v", Points(Pt(0, "a")), cache));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | v |\n| --- | --- |\n| a | 1.7 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_09_AFormatCodeWithACharacterReferenceForAnAllowedCharacterIsApplied()
    {
        string cache = "<c:formatCode>0.0&quot; kg&quot;</c:formatCode>" + Pt(0, "1.74");
        string chart = ChartPart(null, null, ValueSer("v", Points(Pt(0, "a")), cache));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | v |\n| --- | --- |\n| a | 1.7 kg |\n", markdown);
    }

    [Fact]
    public void PS_CHT_09_AFormatCodeWhoseCharacterReferencesHaveLeadingZerosIsAppliedWhenItsDecodedTextFits()
    {
        string cache = $"<c:formatCode>0\"{string.Concat(Enumerable.Repeat("&#00000000097;", 70))}\"</c:formatCode>" + Pt(0, "1.7");
        string chart = ChartPart(null, null, ValueSer("v", Points(Pt(0, "a")), cache));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal($"# Slide 1\n\n|  | v |\n| --- | --- |\n| a | 2{new string('a', 70)} |\n", markdown);
    }

    [Fact]
    public void PS_CHT_08_AnExplicitlyEmptyOuterValueEndsTheGroupBeforeIt()
    {
        string categories = MultiLevelCategories(Level((0, "a"), (1, "b"), (2, "c")), Level((0, "X"), (1, string.Empty)));
        string chart = ChartPart(null, null, ValueSer("v", categories, NumPts(null, (0, "1"), (1, "2"), (2, "3")), strCategories: false));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  |  | v |\n| --- | --- | --- |\n| X | a | 1 |\n|  | b | 2 |\n|  | c | 3 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_09_AFormatCodeOfAPointThatCleaningWouldChangeIsNoFormatAndKeepsTheStoredText()
    {
        // A C1 control and a no-break space inside the quotes: the element of a series rejects both, so the attribute of a point rejects them too.
        string cache = NumPts("0.00", (0, "1.7"), (1, "1.74"), (2, "1.234"))
            .Replace("<c:pt idx=\"0\">", "<c:pt idx=\"0\" formatCode=\"0&quot;&#133;kg&quot;\">", StringComparison.Ordinal)
            .Replace("<c:pt idx=\"1\">", "<c:pt idx=\"1\" formatCode=\"0.0&quot;&#160;kg&quot;\">", StringComparison.Ordinal);
        string chart = ChartPart(null, null, ValueSer("v", Points(Pt(0, "a"), Pt(1, "b"), Pt(2, "c")), cache));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | v |\n| --- | --- |\n| a | 1.7 |\n| b | 1.74 |\n| c | 1.23 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_07_PointIndexIsAnUnsignedIntegerWithSurroundingWhiteSpaceAndAMinusBeforeZeros()
    {
        string categories = PtAt(" 2\n", "c") + PtAt("1", "b") + PtAt("-0", "a");
        string values = PtAt(" 2\n", "3") + PtAt("1", "2") + PtAt("-0", "1");

        string markdown = Convert(Deck(ChartFrame(), ChartPart(null, null, Ser("v", categories, values))));

        Assert.Equal("# Slide 1\n\n|  | v |\n| --- | --- |\n| a | 1 |\n| b | 2 |\n| c | 3 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_09_AFormatCodeOfAPointOver128BytesGivesTheStoredTextAndNotTheCodeOfTheSeries()
    {
        string longCode = "0.00" + new string(' ', 140);
        string cache = NumPts("0.00", (0, "1.234")).Replace("<c:pt idx=\"0\">", $"<c:pt idx=\"0\" formatCode=\"{longCode}\">", StringComparison.Ordinal) + Pt(1, "1.234");
        string chart = ChartPart(null, null, ValueSer("v", Points(Pt(0, "a"), Pt(1, "b")), cache));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | v |\n| --- | --- |\n| a | 1.234 |\n| b | 1.23 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_12_ExtendedChartNumbersWithoutAFormatCodeAreWrittenAsGeneral()
    {
        string data = "<cx:data id=\"0\">"
            + ExtendedDim("str", "cat", ExtendedLevel(null, (0, "a")))
            + ExtendedDim("num", "val", ExtendedLevel(null, (0, "4.2999999999999998")))
            + "</cx:data>";

        string markdown = Convert(ExtendedDeck(ExtendedPart(data)));

        Assert.Equal("# Slide 1\n\n|  |  |\n| --- | --- |\n| a | 4.3 |\n", markdown);
    }

    // The part of an extended chart: the data blocks, and the chart with its series.
    private static string ExtendedPart(string data, string? title = "", string series = "<cx:series layoutId=\"waterfall\"><cx:dataId val=\"0\"/></cx:series>") =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><cx:chartSpace xmlns:a=\"{Pml.DrawingNamespace}\" xmlns:r=\"{Pml.RelationshipNamespace}\" xmlns:cx=\"{ExtendedNamespace}\">"
        + $"<cx:chartData><cx:externalData r:id=\"rId1\"/>{data}</cx:chartData><cx:chart>{title}<cx:plotArea><cx:plotAreaRegion>{series}</cx:plotAreaRegion></cx:plotArea></cx:chart></cx:chartSpace>";

    private static string ExtendedDim(string kind, string type, string levels) => $"<cx:{kind}Dim type=\"{type}\"><cx:f>S!A1</cx:f>{levels}</cx:{kind}Dim>";

    private static string ExtendedLevel(string? formatCode, params (int Index, string Text)[] points) =>
        $"<cx:lvl ptCount=\"{points.Length.ToString(CultureInfo.InvariantCulture)}\"{(formatCode is null ? string.Empty : $" formatCode=\"{formatCode}\"")}>"
        + string.Concat(points.Select(static p => $"<cx:pt idx=\"{p.Index.ToString(CultureInfo.InvariantCulture)}\">{Pml.Xml(p.Text)}</cx:pt>")) + "</cx:lvl>";

    private static DeckBuilder ExtendedDeck(string part, string cNvPr = "") =>
        new DeckBuilder()
            .Slide($"""<mc:AlternateContent><mc:Choice xmlns:cx1="http://schemas.microsoft.com/office/drawing/2015/9/8/chartex" Requires="cx1">{Pml.Frame($"<cx:chart xmlns:cx=\"{ExtendedNamespace}\" r:id=\"rId2\"/>", ExtendedNamespace, cNvPr)}</mc:Choice><mc:Fallback>{Pml.TextBox("This chart isn't available.")}</mc:Fallback></mc:AlternateContent>""")
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf([Pml.LayoutRelationship(), Pml.Rel("rId2", "chartEx", "../charts/chartEx1.xml")]))
            .Part("ppt/charts/chartEx1.xml", part);

    private static string WaterfallData() =>
        "<cx:data id=\"0\">"
        + ExtendedDim("str", "cat", ExtendedLevel(null, (0, "Budget"), (1, "Pay"), (2, "Forecast")))
        + ExtendedDim("num", "val", ExtendedLevel("General", (0, "-20"), (1, "216"), (2, "4.2999999999999998")))
        + "</cx:data>";

    [Fact]
    public void PS_CHT_12_ExtendedChartWritesItsTitleAndTheTableOfItsInlineData()
    {
        string title = "<cx:title pos=\"t\"><cx:tx><cx:txData><cx:f>S!A1</cx:f><cx:v>Variance to budget</cx:v></cx:txData></cx:tx><cx:txPr><a:p><a:r><a:t>SAMPLE</a:t></a:r></a:p></cx:txPr></cx:title>";
        string series = "<cx:series layoutId=\"waterfall\"><cx:tx><cx:txData><cx:f>S!B1</cx:f><cx:v>GBP</cx:v></cx:txData></cx:tx><cx:dataId val=\"0\"/></cx:series>";

        string markdown = Convert(ExtendedDeck(ExtendedPart(WaterfallData(), title, series), "descr=\"Waterfall\""));

        Assert.Equal("# Slide 1\n\nWaterfall\n\n**Variance to budget**\n\n|  | GBP |\n| --- | --- |\n| Budget | -20 |\n| Pay | 216 |\n| Forecast | 4.3 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_12_ExtendedChartWithRichTitleAndSeveralLevelsWritesOneColumnForEachLevel()
    {
        string title = "<cx:title><cx:tx><cx:rich><a:p><a:r><a:t>Tree</a:t></a:r></a:p><a:p><a:r><a:t>of leaves</a:t></a:r></a:p></cx:rich></cx:tx></cx:title>";
        string data = "<cx:data id=\"0\">"
            + ExtendedDim("str", "cat", ExtendedLevel(null, (0, "Leaf 1"), (1, "Leaf 2"), (2, "Leaf 3")) + ExtendedLevel(null, (0, "Stem 1"), (2, "Stem 2")))
            + ExtendedDim("num", "size", ExtendedLevel("General", (0, "1"), (1, "2"), (2, "3")))
            + "</cx:data>";

        string markdown = Convert(ExtendedDeck(ExtendedPart(data, title)));

        Assert.Equal("# Slide 1\n\n**Tree of leaves**\n\n|  |  |  |\n| --- | --- | --- |\n| Stem 1 | Leaf 1 | 1 |\n| Stem 1 | Leaf 2 | 2 |\n| Stem 2 | Leaf 3 | 3 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_06_ExtendedChartWithoutInlineDataWritesTheLine()
    {
        string markdown = Convert(ExtendedDeck(ExtendedPart(string.Empty, "<cx:title><cx:tx><cx:txData><cx:v>Hidden</cx:v></cx:txData></cx:tx></cx:title>"), "descr=\"Funnel\""));

        Assert.Equal("# Slide 1\n\nFunnel\n\n> **[PptSight: extended chart not read]**\n", markdown);
    }

    [Fact]
    public void PS_CHT_06_ExtendedChartWithoutAPartWritesTheLineAndOneThatIsDamagedWritesItWithTheNotice()
    {
        DeckBuilder missing = ExtendedDeck(ExtendedPart(WaterfallData())).Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf([Pml.LayoutRelationship(), Pml.Rel("rId2", "chartEx", "../charts/missing.xml")]));
        string cut = ExtendedPart(WaterfallData());
        cut = cut[..cut.IndexOf("</cx:lvl>", StringComparison.Ordinal)];

        Assert.Equal("# Slide 1\n\n> **[PptSight: extended chart not read]**\n", Convert(missing));
        Assert.Equal("# Slide 1\n\n> **[PptSight: extended chart not read]**\n\n" + Notice + "\n", Convert(ExtendedDeck(cut)));
    }
}
