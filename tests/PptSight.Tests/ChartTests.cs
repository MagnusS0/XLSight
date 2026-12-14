using System.Globalization;
using System.Text;
using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// Charts written as a title and a table: PS-CHT-01 to PS-CHT-06 and PS-EXC-20. Chart parts are built in code.
public sealed partial class ChartTests
{
    private const string ChartUri = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string ChartNamespace = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string ChartExUri = "http://schemas.microsoft.com/office/drawing/2014/chartex";
    private const string Notice = "> **[PptSight: slide 1 could not be read completely]**";

    private static string Pt(int? idx, string text) =>
        $"<c:pt{(idx is null ? string.Empty : $" idx=\"{idx.Value.ToString(CultureInfo.InvariantCulture)}\"")}><c:v>{Pml.Xml(text)}</c:v></c:pt>";

    private static string Points(params string[] points) => string.Concat(points);

    // A series: its name, the points of its categories and the points of its values.
    private static string Ser(string? name, string categories, string values) =>
        "<c:ser>"
        + (name is null ? string.Empty : $"<c:tx><c:strRef><c:f>S!$B$1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>{Pml.Xml(name)}</c:v></c:pt></c:strCache></c:strRef></c:tx>")
        + $"<c:cat><c:strRef><c:f>S!$A$2</c:f><c:strCache>{categories}</c:strCache></c:strRef></c:cat>"
        + $"<c:val><c:numRef><c:f>S!$B$2</c:f><c:numCache>{values}</c:numCache></c:numRef></c:val></c:ser>";

    private static string Title(string text) =>
        $"<c:title><c:tx><c:rich><a:bodyPr/><a:p><a:r><a:t>{Pml.Xml(text)}</a:t></a:r></a:p></c:rich></c:tx></c:title>";

    private static string ChartPart(string? title, string? axisTitle, params string[] series) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><c:chartSpace xmlns:c="{ChartNamespace}" xmlns:a="{Pml.DrawingNamespace}" xmlns:r="{Pml.RelationshipNamespace}"><c:chart>{title}<c:plotArea><c:barChart>{string.Concat(series)}</c:barChart><c:catAx>{axisTitle}</c:catAx></c:plotArea></c:chart></c:chartSpace>""";

    private static string SimpleChart(string title = "Sales") =>
        ChartPart(Title(title), null, Ser("Units", Points(Pt(0, "North"), Pt(1, "South")), Points(Pt(0, "10"), Pt(1, "20"))));

    // A frame that names the chart with rId2, and the part. The slide holds the shapes that the test gives.
    private static DeckBuilder Deck(string shapes, string? chart = null, params string[] relationships) =>
        new DeckBuilder()
            .Slide(shapes)
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf([Pml.LayoutRelationship(), Pml.Rel("rId2", "chart", "../charts/chart1.xml"), .. relationships]))
            .Part("ppt/charts/chart1.xml", chart ?? SimpleChart());

    private static string ChartFrame(string cNvPr = "", string id = "rId2") =>
        Pml.Frame($"<c:chart xmlns:c=\"{ChartNamespace}\" r:id=\"{id}\"/>", ChartUri, cNvPr);

    private static string Convert(DeckBuilder deck, PptxLimits? limits = null) => TestSupport.Convert.ToMarkdown(deck, limits: limits);

    [Fact]
    public void PS_CHT_03_ChartWritesItsTitleInBoldAndATableWithAHeaderRow()
    {
        string markdown = Convert(Deck(ChartFrame()));

        Assert.Equal("# Slide 1\n\n**Sales**\n\n|  | Units |\n| --- | --- |\n| North | 10 |\n| South | 20 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_03_AltTextOfTheFrameComesBeforeTheTitle()
    {
        string markdown = Convert(Deck(Pml.TextBox("before") + ChartFrame("descr=\"Bar chart of sales\"") + Pml.TextBox("after")));

        Assert.Equal("# Slide 1\n\nbefore\n\nBar chart of sales\n\n**Sales**\n\n|  | Units |\n| --- | --- |\n| North | 10 |\n| South | 20 |\n\nafter\n", markdown);
    }

    [Fact]
    public void PS_CHT_03_AxisTitleIsTheTopLeftCellAndEverySeriesHasAColumn()
    {
        string chart = ChartPart(
            Title("Sales"),
            Title("Region"),
            Ser("2023", Points(Pt(0, "North"), Pt(1, "South")), Points(Pt(0, "1"), Pt(1, "2"))),
            Ser("2024", Points(Pt(0, "North"), Pt(1, "South")), Points(Pt(0, "3"), Pt(1, "4"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n**Sales**\n\n| Region | 2023 | 2024 |\n| --- | --- | --- |\n| North | 1 | 3 |\n| South | 2 | 4 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_03_ChartWithoutTitleWritesTheTableOnly_AndOneWithoutBothWritesNothing()
    {
        string noTitle = Convert(Deck(ChartFrame(), ChartPart(null, null, Ser("Units", Points(Pt(0, "North")), Points(Pt(0, "10"))))));
        string empty = Convert(Deck(ChartFrame("descr=\"Empty chart\""), ChartPart(null, null)));

        Assert.Equal("# Slide 1\n\n|  | Units |\n| --- | --- |\n| North | 10 |\n", noTitle);
        Assert.Equal("# Slide 1\n\nEmpty chart\n", empty);
    }

    [Fact]
    public void PS_CHT_03_TextOfTheChartIsEscapedAndACellIsCutAt256Bytes()
    {
        string chart = ChartPart(
            Title("Q*1* [x]"),
            null,
            Ser("a|b", Points(Pt(0, new string('é', 200))), Points(Pt(0, "1 < 2"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n**Q\\*1\\* \\[x]**\n\n|  | a\\|b |\n| --- | --- |\n| " + new string('é', 128) + " | 1 < 2 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_03_ChartInAGroupAndInNotesIsWritten()
    {
        DeckBuilder inGroup = Deck(Pml.Group(ChartFrame()));
        DeckBuilder inNotes = Deck(string.Empty, null, Pml.Rel("rId90", "notesSlide", "../notesSlides/notesSlide1.xml"))
            .Notes(ChartFrame())
            .Part("ppt/notesSlides/_rels/notesSlide1.xml.rels", Pml.RelationshipsOf(Pml.Rel("rId2", "chart", "../charts/chart1.xml")));

        Assert.Equal("# Slide 1\n\n**Sales**\n\n|  | Units |\n| --- | --- |\n| North | 10 |\n| South | 20 |\n", Convert(inGroup));
        Assert.Equal("# Slide 1\n\n## Notes\n\n**Sales**\n\n|  | Units |\n| --- | --- |\n| North | 10 |\n| South | 20 |\n", Convert(inNotes));
    }

    [Fact]
    public void PS_CHT_03_TwoFramesOfOneChartWriteItTwice()
    {
        string markdown = Convert(Deck(ChartFrame() + ChartFrame()));

        Assert.Equal(2, markdown.Split("**Sales**", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public void PS_CHT_03_ChartOfTheStrictNamespaceIsRead()
    {
        string strict = SimpleChart().Replace(ChartNamespace, "http://purl.oclc.org/ooxml/drawingml/chart", StringComparison.Ordinal);
        string frame = Pml.Frame("<c:chart xmlns:c=\"http://purl.oclc.org/ooxml/drawingml/chart\" r:id=\"rId2\"/>", "http://purl.oclc.org/ooxml/drawingml/chart");

        string markdown = Convert(Deck(frame, strict));

        Assert.Equal("# Slide 1\n\n**Sales**\n\n|  | Units |\n| --- | --- |\n| North | 10 |\n| South | 20 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_04_GapInThePointIndexesLeavesTheRowOutAndNoValueMoves()
    {
        string chart = ChartPart(
            Title("T"),
            null,
            Ser("v", Points(Pt(0, "a"), Pt(1, "b"), Pt(3, "d")), Points(Pt(0, "1"), Pt(3, "4"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n**T**\n\n|  | v |\n| --- | --- |\n| a | 1 |\n| b |  |\n| d | 4 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_04_PointsWithoutIndexTakeTheirPlaceInTheList_AndTheFirstPointOfAnIndexWins()
    {
        string chart = ChartPart(
            null,
            null,
            Ser("v", Points(Pt(null, "a"), Pt(null, "b")), Points(Pt(0, "first"), Pt(0, "second"), Pt(1, "x"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | v |\n| --- | --- |\n| a | first |\n| b | x |\n", markdown);
    }

    [Fact]
    public void PS_CHT_04_OnlyTheFirstSeriesWithCategoriesGivesTheRows()
    {
        string chart = ChartPart(
            null,
            null,
            Ser("one", Points(Pt(0, "a")), Points(Pt(0, "1"))),
            Ser("two", Points(Pt(0, "zzz"), Pt(1, "yyy")), Points(Pt(0, "2"), Pt(1, "3"))));

        string markdown = Convert(Deck(ChartFrame(), chart));

        Assert.Equal("# Slide 1\n\n|  | one | two |\n| --- | --- | --- |\n| a | 1 | 2 |\n", markdown);
    }

    [Fact]
    public void PS_CHT_01_SeriesPastTheCapAreNotColumnsAndALineCountsThem()
    {
        string chart = ChartPart(
            null,
            null,
            Ser("s1", Points(Pt(0, "a")), Points(Pt(0, "1"))),
            Ser("s2", Points(Pt(0, "a")), Points(Pt(0, "2"))),
            Ser("s3", Points(Pt(0, "a")), Points(Pt(0, "3"))),
            Ser("s4", Points(Pt(0, "a")), Points(Pt(0, "4"))));

        string markdown = Convert(Deck(ChartFrame(), chart), new PptxLimits { MaxChartSeries = 2 });

        Assert.Equal("# Slide 1\n\n|  | s1 | s2 |\n| --- | --- | --- |\n| a | 1 | 2 |\n\n> **[PptSight: 2 more chart series not written]**\n", markdown);
    }

    [Fact]
    public void PS_CHT_01_ChartAtTheCapWritesNoLine()
    {
        string chart = ChartPart(null, null, Ser("s1", Points(Pt(0, "a")), Points(Pt(0, "1"))), Ser("s2", Points(Pt(0, "a")), Points(Pt(0, "2"))));

        string markdown = Convert(Deck(ChartFrame(), chart), new PptxLimits { MaxChartSeries = 2 });

        Assert.DoesNotContain("PptSight", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_CHT_02_RowsPastTheCapAreNotWrittenAndALineCountsThem()
    {
        string chart = ChartPart(
            null,
            null,
            Ser("v", Points(Pt(0, "a"), Pt(1, "b"), Pt(2, "c"), Pt(7, "h")), Points(Pt(0, "1"), Pt(1, "2"), Pt(2, "3"), Pt(7, "8"))));

        string markdown = Convert(Deck(ChartFrame(), chart), new PptxLimits { MaxChartRows = 3 });

        Assert.Equal("# Slide 1\n\n|  | v |\n| --- | --- |\n| a | 1 |\n| b | 2 |\n| c | 3 |\n\n> **[PptSight: 1 more chart rows not written]**\n", markdown);
    }

    [Fact]
    public void PS_CHT_02_HugeIndexAndHugeSeriesCountStayWithinTheCaps()
    {
        var series = new StringBuilder();
        for (int i = 0; i < 3000; i++)
        {
            series.Append(Ser("s" + i.ToString(CultureInfo.InvariantCulture), Points(Pt(0, "a")), Points(Pt(0, "1"))));
        }

        string huge = ChartPart(null, null, series.ToString(), Ser("last", Points(Pt(2147483646, "x")), Points(Pt(2147483646, "9"))));

        string markdown = Convert(Deck(ChartFrame(), huge));

        Assert.Contains("> **[PptSight: 2937 more chart series not written]**", markdown, StringComparison.Ordinal);
        Assert.Contains("| a | 1 | 1 |", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("s64", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_CHT_05_ChartPartThatIsCutWritesNothingAndTheSlideHasTheNoticeAfterItsOtherContent()
    {
        string cut = SimpleChart();
        cut = cut[..cut.IndexOf("</c:strCache>", StringComparison.Ordinal)];

        string markdown = Convert(Deck(Pml.TextBox("before") + ChartFrame("descr=\"Alt\"") + Pml.TextBox("after"), cut));

        Assert.Equal("# Slide 1\n\nbefore\n\nAlt\n\nafter\n\n" + Notice + "\n", markdown);
    }

    [Fact]
    public void PS_CHT_05_ChartPartThatIsNotXmlOrHasADoctypeWritesNothingAndTheSlideHasTheNotice()
    {
        string notXml = Convert(Deck(ChartFrame(), "not xml at all <<<"));
        string doctype = Convert(Deck(ChartFrame(), "<!DOCTYPE c [<!ENTITY e \"x\">]>" + SimpleChart()));

        Assert.Equal("# Slide 1\n\n" + Notice + "\n", notXml);
        Assert.Equal("# Slide 1\n\n" + Notice + "\n", doctype);
    }

    [Fact]
    public void PS_CHT_05_MissingRelationshipPartOrExternalTargetWritesNothingAndNoNotice()
    {
        string noRelationship = Convert(Deck(ChartFrame(id: "rId9")));
        string noPart = Convert(Deck(ChartFrame()).Remove("ppt/charts/chart1.xml"));
        string wrongKind = Convert(Deck(ChartFrame(), null, Pml.Rel("rId5", "image", "../charts/chart1.xml")).Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId2", "image", "../charts/chart1.xml"))));
        string external = Convert(Deck(ChartFrame()).Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId2", "chart", "https://example.com/chart1.xml", external: true))));

        Assert.Equal("# Slide 1\n", noRelationship);
        Assert.Equal("# Slide 1\n", noPart);
        Assert.Equal("# Slide 1\n", wrongKind);
        Assert.Equal("# Slide 1\n", external);
    }

    [Fact]
    public void PS_CHT_05_ChartThatTheChartBudgetCannotTakeWritesNothingAndTheSlideHasTheNotice()
    {
        string markdown = Convert(Deck(ChartFrame() + ChartFrame()), new PptxLimits { MaxDrawingPartInflateBytes = 6 * 1024 });

        Assert.Equal(1, markdown.Split("**Sales**", StringSplitOptions.None).Length - 1);
        Assert.EndsWith(Notice + "\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_CHT_05_OneChartNamedByTwentyThousandFramesStopsAtTheChartBudgetWithinTheTimeBound()
    {
        // Each frame is charged at least 4 KiB, so the 64 MiB budget takes 16,384 frames and the rest write nothing.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string markdown = Convert(Deck(string.Concat(Enumerable.Repeat(ChartFrame(), 20_000))));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"took {watch.Elapsed}");
        Assert.Equal(16_384, markdown.Split("**Sales**", StringSplitOptions.None).Length - 1);
        Assert.EndsWith(Notice + "\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_CHT_05_ChartPartOverThePartLimitFailsWithLimitExceeded()
    {
        byte[] deck = Deck(ChartFrame()).ToBytes();

        PptSightException exception = TestSupport.Convert.Fails(deck, limits: new PptxLimits { MaxSlidePartBytes = 200 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_CHT_06_ExtendedChartWritesALineAndNeverTheTextOfItsFallback()
    {
        string frame = $"<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice xmlns:cx1=\"http://schemas.microsoft.com/office/drawing/2015/9/8/chartex\" Requires=\"cx1\">"
            + Pml.Frame($"<cx:chart xmlns:cx=\"{ChartExUri}\" r:id=\"rId2\"/>", ChartExUri, "descr=\"Waterfall of costs\"")
            + "</mc:Choice><mc:Fallback>" + Pml.TextBox("This chart isn't available in your version of PowerPoint.") + "</mc:Fallback></mc:AlternateContent>";

        string markdown = Convert(Deck(frame));

        Assert.Equal("# Slide 1\n\nWaterfall of costs\n\n> **[PptSight: extended chart not read]**\n", markdown);
    }

    [Fact]
    public void PS_EXC_20_ChartTitleAndTableAreWrittenButDataLabelsAreNot()
    {
        string withLabels = SimpleChart().Replace("<c:barChart>", "<c:barChart><c:dLbls><c:dLbl><c:idx val=\"0\"/><c:tx><c:rich><a:p><a:r><a:t>LABEL</a:t></a:r></a:p></c:rich></c:tx></c:dLbl></c:dLbls>", StringComparison.Ordinal);

        string markdown = Convert(Deck(ChartFrame(), withLabels));

        Assert.DoesNotContain("LABEL", markdown, StringComparison.Ordinal);
        Assert.Contains("| North | 10 |", markdown, StringComparison.Ordinal);
    }
}
