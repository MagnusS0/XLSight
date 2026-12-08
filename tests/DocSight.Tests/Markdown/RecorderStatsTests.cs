using System.Text.Json;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NumberingXml;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

/// <summary>The recorder diagnostics: the <c>stats</c> line, the cap entries and the recorder gap fixes. None of them changes the Markdown.</summary>
public sealed class RecorderStatsTests
{
    private const string Bold = "<w:b/>";
    private const string Italic = "<w:i/>";
    private const string Strike = "<w:strike/>";
    private const string Hidden = "<w:vanish/>";

    private static JsonElement Stats(string[] sidecar)
    {
        using JsonDocument document = JsonDocument.Parse(sidecar[^1]);
        Assert.Equal("stats", document.RootElement.GetProperty("kind").GetString());
        return document.RootElement.Clone();
    }

    private static (int Strong, int Em, int Strike, int Links, int Images, int CodeSpans) Markup(JsonElement stats) =>
        (stats.GetProperty("strong").GetInt32(), stats.GetProperty("em").GetInt32(), stats.GetProperty("strike").GetInt32(),
         stats.GetProperty("links").GetInt32(), stats.GetProperty("images").GetInt32(), stats.GetProperty("code_spans").GetInt32());

    private static int Literal(JsonElement stats, string character) => stats.GetProperty("literals").GetProperty(character).GetInt32();

    // ---- The stats line ----

    [Fact]
    public void MD_INL_01_StatsLineCountsTheOpeningMarkersThatTheWriterWrote()
    {
        (string markdown, string[] sidecar) = ConvertWithStats(P(R("a", Bold), R(" b ", Italic), R("c", Strike), R(" d", Bold + Italic)));

        Assert.Equal("**a** *b* ~~c~~ ***d***\n", markdown);
        Assert.Equal((2, 2, 1, 0, 0, 0), Markup(Stats(sidecar)));
    }

    [Fact]
    public void MD_INL_01_StatsLineCountsLinksAndTheLiteralDelimitersOfTheText()
    {
        string relationships = HyperlinkRelationships(("rId1", "https://e.com"));
        string body = P(R("a*b_c~d`e[f$g "), Link("rId1", R("x_y")));
        (string markdown, string[] sidecar) = ConvertWithStats(Docx(body, relationships: relationships));

        Assert.Equal("a\\*b_c\\~d\\`e\\[f\\$g [x_y](https://e.com)\n", markdown);
        JsonElement stats = Stats(sidecar);
        Assert.Equal((0, 0, 0, 1, 0, 0), Markup(stats));
        Assert.Equal([1, 2, 1, 1, 1, 1], new[] { Literal(stats, "*"), Literal(stats, "_"), Literal(stats, "~"), Literal(stats, "`"), Literal(stats, "["), Literal(stats, "$") });
    }

    [Fact]
    public void MD_INL_01_StatsLineIsTheLastLineAndHasEveryKey()
    {
        (_, string[] sidecar) = ConvertWithStats(P(R("secret", Hidden)) + PT("shown"));

        Assert.Equal("""{"rule":"MD-DOC-05","kind":"dropped-text","text":"secret","feature":"paragraphs","delta":-1}""", sidecar[0]);
        Assert.Equal(
            """{"kind":"stats","rule":"MD-INL-01","strong":0,"em":0,"strike":0,"links":0,"images":0,"code_spans":0,"emphasis_dropped":0,"math_inline":0,"math_display":0,"literals":{"*":0,"_":0,"~":0,"`":0,"[":0,"$":0}}""",
            sidecar[^1]);
    }

    [Fact]
    public void MD_INL_01_RecorderWithoutStatsWritesNoStatsLine()
    {
        (_, string[] sidecar) = ConvertWithDeviations(P(R("a", Bold)));

        Assert.Empty(sidecar);
    }

    [Fact]
    public void MD_INL_01_StatsCountTheCheckBoxBracketAndTheLabelOfALiteralMarker()
    {
        string numbering = Part(Abstract(0, Level(0, "lowerRoman", text: "[%1]")) + Num(1, 0));
        string checkbox = Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/><w14:checkedState w14:val=\"2612\" w14:font=\"MS Gothic\"/><w14:uncheckedState w14:val=\"2610\" w14:font=\"MS Gothic\"/></w14:checkbox>", R("☒"));
        (string markdown, string[] sidecar) = ConvertWithStats(PWith(NumPr(1, 0), R("item ")) + P(checkbox, R(" done")), numbering: numbering);

        Assert.Equal("- \\[i] item\n\n[x] done\n", markdown);
        Assert.Equal(2, Literal(Stats(sidecar), "["));
    }

    [Fact]
    public void MD_TBL_08_StatsOfALayoutContainerCountTheBlocksOnce()
    {
        (string layout, string[] layoutSidecar) = ConvertWithStats(Table(1, Tr(Tc(P(R("a", Bold)) + P(R("b*", Italic))))));
        (string data, string[] dataSidecar) = ConvertWithStats(Table(2, Tr(Tc(P(R("a", Bold))), Tc(P(R("b*", Italic))))));

        Assert.Equal("**a**\n\n*b\\**\n", layout);
        Assert.StartsWith("|", data, StringComparison.Ordinal);
        Assert.Equal((1, 1, 0, 0, 0, 0), Markup(Stats(layoutSidecar)));
        Assert.Equal((1, 1, 0, 0, 0, 0), Markup(Stats(dataSidecar)));
        Assert.Equal(1, Literal(Stats(layoutSidecar), "*"));
        Assert.Equal(1, Literal(Stats(dataSidecar), "*"));
    }

    [Fact]
    public void MD_TBL_08_StatsOfALayoutContainerWithANestedTableCountTheNestedCellsOnce()
    {
        string nested = Table(2, Tr(Tc(P(R("n", Bold))), Tc(P(R("m", Bold)))));
        (string markdown, string[] sidecar) = ConvertWithStats(Table(1, Tr(Tc(P(R("a", Bold)) + nested + P(R("z", Bold))))));

        int markers = markdown.Split("**", StringSplitOptions.None).Length - 1;
        Assert.True(markers > 0);
        Assert.Equal(markers / 2, Markup(Stats(sidecar)).Strong);
    }

    // ---- The caps of the relationship and style tables (MD-LIM-01) ----

    [Fact]
    public void MD_LIM_01_RelationshipsBeyondTheCapAreCountedAndReported()
    {
        string relationships = HyperlinkRelationships(("rId1", "https://a.com"), ("rId2", "https://b.com"), ("rId3", "https://c.com"), ("rId4", "https://d.com"));
        byte[] docx = Docx(P(Link("rId1", R("one")) + R(" ") + Link("rId4", R("four"))), relationships: relationships);
        using var sidecar = new MemoryStream();
        string markdown;
        using (var recorder = new DocSight.Internal.Diagnostics.DeviationRecorder(sidecar))
        {
            markdown = Convert(docx, Options(new DocxLimits { MaxRelationships = 2 }, deviations: recorder));
        }

        Assert.Equal("[one](https://a.com) four\n", markdown);
        Assert.Equal(["""{"rule":"MD-LIM-01","kind":"structure","feature":"relationships","delta":2}"""], System.Text.Encoding.UTF8.GetString(sidecar.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void MD_LIM_01_StylesBeyondTheCapAreCountedAndReported()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("A", name: "A") + StyleXml.Style("B", name: "B") + StyleXml.Style("C", name: "C") + StyleXml.Style("D", name: "D"));
        using var sidecar = new MemoryStream();
        using (var recorder = new DocSight.Internal.Diagnostics.DeviationRecorder(sidecar))
        {
            Assert.Equal("text\n", Convert(Docx(PT("text"), styles), Options(new DocxLimits { MaxStyles = 2 }, deviations: recorder)));
        }

        Assert.Equal(["""{"rule":"MD-LIM-01","kind":"structure","feature":"styles","delta":2}"""], System.Text.Encoding.UTF8.GetString(sidecar.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void MD_LIM_01_TablesWithinTheirCapsReportNothing()
    {
        (_, string[] sidecar) = ConvertWithDeviations(PT("text"), StyleXml.StylesPart(StyleXml.Style("A", name: "A")));

        Assert.Empty(sidecar);
    }

    // ---- Recorder gaps ----

    [Fact]
    public void MD_DOC_05_HiddenRunsThatTheDocumentSplitsInsideAWordJoinWithoutASpace()
    {
        (string markdown, string[] deviations) = ConvertWithDeviations(P(R("keep "), R("“H", Hidden), R("idden", Hidden), R(" text", Hidden), R("”", Hidden), R("tail")));

        Assert.Equal("keep tail\n", markdown);
        Assert.Equal(["""{"rule":"MD-DOC-05","kind":"dropped-text","text":"“Hidden text”"}"""], deviations);
    }

    [Fact]
    public void MD_DOC_05_WhiteSpaceBetweenHiddenRunsKeepsTheirWordsApart()
    {
        (_, string[] deviations) = ConvertWithDeviations(P(R("keep "), R("one", Hidden), R(" "), R("two", Hidden), "<w:r><w:br/></w:r>", R("three", Hidden), "<w:r><w:rPr><w:vanish/></w:rPr><w:tab/></w:r>", R("four", Hidden)));

        Assert.Equal(["""{"rule":"MD-DOC-05","kind":"dropped-text","text":"one two three four"}"""], deviations);
    }

    [Fact]
    public void MD_BLK_13_ListItemThatOnlyTheDefaultStyleNumbersIsAParagraphInAnydoc()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", name: "Normal", isDefault: true, paragraphProperties: NumPr(1, 0)));

        (string markdown, string[] deviations) = ConvertWithDeviations(PT("Default numbered"), styles, BulletAndDecimal());

        Assert.Equal("- Default numbered\n", markdown);
        Assert.Equal(
            [
                """{"rule":"MD-BLK-13","kind":"structure","feature":"paragraphs","delta":-1}""",
                """{"rule":"MD-LST-05","kind":"structure","feature":"list_items_unordered","delta":1}""",
                """{"rule":"MD-LST-05","kind":"structure","feature":"list_max_depth","delta":1}""",
            ],
            deviations);
    }

    [Fact]
    public void MD_BLK_13_DefaultStyleNumberStepsNoCounterOfAnydoc()
    {
        string numbering = Part(Abstract(0, Level(0, "lowerRoman")) + Num(4, 0));
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", name: "Normal", isDefault: true, paragraphProperties: NumPr(4, 0)));

        (string markdown, string[] deviations) = ConvertWithDeviations(PT("Default one") + PWith(NumPr(4, 0), R("Direct two")), styles, numbering);

        Assert.Equal("- i. Default one\n- ii. Direct two\n", markdown);
        Assert.Equal(
            [
                """{"rule":"MD-BLK-13","kind":"replaced-text","text":"Default one","with":"i. Default one"}""",
                """{"rule":"MD-BLK-13","kind":"structure","feature":"paragraphs","delta":-1}""",
                """{"rule":"MD-LST-02","kind":"replaced-text","text":"i. Direct two","with":"ii. Direct two"}""",
                """{"rule":"MD-LST-05","kind":"structure","feature":"list_items_unordered","delta":1}""",
            ],
            deviations);
    }

    [Fact]
    public void MD_BLK_13_ListItemWithItsOwnNumberingIsNotReported()
    {
        (string markdown, string[] deviations) = ConvertWithDeviations(PWith(NumPr(1, 0), R("Own")), numbering: BulletAndDecimal());

        Assert.Equal("- Own\n", markdown);
        Assert.Empty(deviations);
    }
}
