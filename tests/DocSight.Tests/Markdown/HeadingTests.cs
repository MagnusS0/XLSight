using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class HeadingTests
{
    private const string UseHeading1 = "<w:pStyle w:val=\"Heading1\"/>";

    private static string Styles(params string[] styles) => StyleXml.StylesPart(string.Concat(styles));

    private static string Heading(int level, string runProperties = "") =>
        StyleXml.Style($"Heading{level}", name: $"heading {level}", runProperties: runProperties);

    [Theory]
    [InlineData(1, "# T\n")]
    [InlineData(2, "## T\n")]
    [InlineData(3, "### T\n")]
    [InlineData(6, "###### T\n")]
    public void MD_BLK_01_StyleNamedHeadingNGivesLevelN(int level, string expected)
    {
        string markdown = Convert(PWith($"<w:pStyle w:val=\"Heading{level}\"/>", R("T")), Styles(Heading(level)));

        Assert.Equal(expected, markdown);
    }

    [Fact]
    public void MD_BLK_01_HeadingStyleNameMatchesWithoutRegardToCase()
    {
        string styles = Styles(StyleXml.Style("H", name: "HEADING 2"));

        Assert.Equal("## T\n", Convert(PWith("<w:pStyle w:val=\"H\"/>", R("T")), styles));
    }

    [Fact]
    public void MD_BLK_01_MatchesTheStyleNameNotTheStyleId()
    {
        string styles = Styles(StyleXml.Style("Heading1", name: "Normal"));

        Assert.Equal("T\n", Convert(PWith(UseHeading1, R("T")), styles));
    }

    [Fact]
    public void MD_BLK_01_TitleStyleGivesLevelOne()
    {
        string styles = Styles(StyleXml.Style("Title", name: "Title"));

        Assert.Equal("# T\n", Convert(PWith("<w:pStyle w:val=\"Title\"/>", R("T")), styles));
    }

    [Fact]
    public void MD_BLK_05_TitleStaysLevelOneWhenHeadingOneAlsoOccurs()
    {
        string styles = Styles(StyleXml.Style("Title", name: "Title"), Heading(1));

        string markdown = Convert(PWith("<w:pStyle w:val=\"Title\"/>", R("A")) + PWith(UseHeading1, R("B")), styles);

        Assert.Equal("# A\n\n# B\n", markdown);
    }

    [Theory]
    [InlineData("0", "# T\n")]
    [InlineData("1", "## T\n")]
    [InlineData("8", "###### T\n")]
    [InlineData("9", "T\n")]
    public void MD_BLK_01_StyleOutlineLevelGivesLevelPlusOne(string outline, string expected)
    {
        string styles = Styles(StyleXml.Style("Custom", name: "Custom", paragraphProperties: $"<w:outlineLvl w:val=\"{outline}\"/>"));

        Assert.Equal(expected, Convert(PWith("<w:pStyle w:val=\"Custom\"/>", R("T")), styles));
    }

    [Fact]
    public void MD_BLK_01_OutlineLevelNineStopsInheritance()
    {
        string styles = Styles(
            StyleXml.Style("Base", name: "Base", paragraphProperties: "<w:outlineLvl w:val=\"0\"/>"),
            StyleXml.Style("Body", name: "Body", basedOn: "Base", paragraphProperties: "<w:outlineLvl w:val=\"9\"/>"));

        Assert.Equal("T\n", Convert(PWith("<w:pStyle w:val=\"Body\"/>", R("T")), styles));
    }

    [Fact]
    public void MD_BLK_01_WalkingBasedOnFindsTheHeadingLevelOfAnAncestor()
    {
        string styles = Styles(Heading(2), StyleXml.Style("Child", name: "Child", basedOn: "Heading2"));

        Assert.Equal("## T\n", Convert(PWith("<w:pStyle w:val=\"Child\"/>", R("T")), styles));
    }

    [Fact]
    public void MD_BLK_01_DirectOutlineLevelOverridesTheStyleResult()
    {
        string markdown = Convert(PWith("<w:outlineLvl w:val=\"2\"/>", R("T")));

        Assert.Equal("### T\n", markdown);
    }

    [Fact]
    public void MD_BLK_01_BuiltInHeadingStyleIgnoresADirectOutlineLevel()
    {
        string markdown = Convert(PWith(UseHeading1 + "<w:outlineLvl w:val=\"3\"/>", R("T")), Styles(Heading(1)));

        Assert.Equal("# T\n", markdown);
    }

    [Fact]
    public void MD_BLK_01_DirectOutlineLevelOfIgnoredHeadingStyleIsReportedAsDeviation()
    {
        (string markdown, string[] deviations) = ConvertWithDeviations(
            PWith(UseHeading1 + "<w:outlineLvl w:val=\"3\"/>", R("T")),
            Styles(Heading(1)));

        Assert.Equal("# T\n", markdown);
        Assert.Equal(
            [
                """{"rule":"MD-BLK-01","kind":"structure","feature":"h1","delta":1}""",
                """{"rule":"MD-BLK-01","kind":"structure","feature":"h4","delta":-1}""",
            ],
            deviations);
    }

    [Fact]
    public void MD_BLK_02_LevelsAboveSixRenderAsLevelSix()
    {
        string markdown = Convert(PWith("<w:pStyle w:val=\"Heading7\"/>", R("T")), Styles(Heading(7)));

        Assert.Equal("###### T\n", markdown);
    }

    [Fact]
    public void MD_BLK_02_GapsBetweenLevelsAreKept()
    {
        string markdown = Convert(PWith(UseHeading1, R("A")) + PWith("<w:pStyle w:val=\"Heading3\"/>", R("B")), Styles(Heading(1), Heading(3)));

        Assert.Equal("# A\n\n### B\n", markdown);
    }

    [Fact]
    public void MD_BLK_03_HeadingRendersOnOneLineAndALineBreakBecomesASpace()
    {
        string markdown = Convert(PWith(UseHeading1, R("Alpha"), "<w:r><w:br/></w:r>", R("Beta")), Styles(Heading(1)));

        Assert.Equal("# Alpha Beta\n", markdown);
    }

    [Fact]
    public void MD_BLK_03_EmphasisThatTheHeadingStyleSuppliesIsDropped()
    {
        string markdown = Convert(PWith(UseHeading1, R("Title", "<w:b/>")), Styles(Heading(1, "<w:b/><w:i/>")));

        Assert.Equal("# Title\n", markdown);
    }

    [Fact]
    public void MD_BLK_03_EmphasisBeyondTheHeadingStyleIsKept()
    {
        string markdown = Convert(PWith(UseHeading1, R("Notice", "<w:b/>")), Styles(Heading(1)));

        Assert.Equal("# **Notice**\n", markdown);
    }

    [Fact]
    public void MD_BLK_03_ItalicAddedToABoldHeadingStyleIsKeptAndBoldIsDropped()
    {
        string markdown = Convert(PWith(UseHeading1, R("Note", "<w:b/><w:i/>")), Styles(Heading(1, "<w:b/>")));

        Assert.Equal("# *Note*\n", markdown);
    }

    [Fact]
    public void MD_BLK_03_HeadingTextGetsNoLineStartEscapes()
    {
        string markdown = Convert(PWith(UseHeading1, R("1. Intro")), Styles(Heading(1)));

        Assert.Equal("# 1. Intro\n", markdown);
    }

    [Fact]
    public void MD_BLK_13_ParagraphWithoutPStyleUsesTheDefaultParagraphStyle()
    {
        string styles = Styles(StyleXml.Style("Normal", name: "Normal", isDefault: true, runProperties: "<w:b/>"));

        Assert.Equal("**T**\n", Convert(PT("T"), styles));
    }

    [Fact]
    public void MD_BLK_13_FirstDefaultParagraphStyleInTheFileWins()
    {
        string styles = Styles(
            StyleXml.Style("A", name: "A", isDefault: true, runProperties: "<w:i/>"),
            StyleXml.Style("B", name: "B", isDefault: true, runProperties: "<w:b/>"));

        Assert.Equal("*T*\n", Convert(PT("T"), styles));
    }

    [Fact]
    public void MD_BLK_13_DefaultParagraphStyleThatIsAHeadingMakesUnstyledParagraphsHeadings()
    {
        string styles = Styles(StyleXml.Style("Normal", name: "heading 2", isDefault: true));

        Assert.Equal("## T\n", Convert(PT("T"), styles));
    }

    [Fact]
    public void MD_BLK_13_RunWithoutRStyleUsesTheDefaultCharacterStyle()
    {
        string styles = Styles(StyleXml.Style("Default", type: "character", name: "Default Paragraph Font", isDefault: true, runProperties: "<w:i/>"));

        Assert.Equal("*T*\n", Convert(PT("T"), styles));
    }

    [Fact]
    public void MD_BLK_13_DocumentWithoutADefaultStyleBehavesAsIfTheParagraphHadNoStyle()
    {
        string styles = Styles(StyleXml.Style("Other", name: "Other", runProperties: "<w:b/>"));

        Assert.Equal("T\n", Convert(PT("T"), styles));
    }

    [Fact]
    public void MD_TBL_05_HeadingStyledParagraphInADataTableCellIsBoldText()
    {
        string table = "<w:tbl><w:tr><w:tc>" + PWith(UseHeading1, R("Cell title")) + "</w:tc><w:tc>" + PT("other") + "</w:tc></w:tr></w:tbl>";

        Assert.Equal("|  |  |\n| --- | --- |\n| **Cell title** | other |\n", Convert(table, Styles(Heading(1))));
    }

    [Fact]
    public void MD_TBL_08_HeadingStyledParagraphInALayoutCellStaysAHeading()
    {
        string table = "<w:tbl><w:tr><w:tc>" + PWith(UseHeading1, R("Cell title")) + "</w:tc></w:tr></w:tbl>";

        Assert.Equal("# Cell title\n", Convert(table, Styles(Heading(1))));
    }

    [Fact]
    public void MD_BLK_13_HeadingFromTheDefaultStyleIsReportedAsAParagraphInAnydoc()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", name: "heading 2", isDefault: true));

        (string markdown, string[] deviations) = ConvertWithDeviations(PT("Title"), styles);

        Assert.Equal("## Title\n", markdown);
        Assert.Equal(
            ["""{"rule":"MD-BLK-13","kind":"structure","feature":"h2","delta":1}""", """{"rule":"MD-BLK-13","kind":"structure","feature":"paragraphs","delta":-1}"""],
            deviations);
    }

    // The LibreOffice shape: `toc 1` is based on a custom `Heading 11` style whose outlineLvl is 0.
    private static string TocStyles(string tocName = "toc 1", string tocParagraphProperties = "") => Styles(
        StyleXml.Style("Heading11", name: "Heading 11", paragraphProperties: "<w:outlineLvl w:val=\"0\"/>"),
        StyleXml.Style("TOC1", name: tocName, basedOn: "Heading11", paragraphProperties: tocParagraphProperties));

    [Theory]
    [InlineData("toc 1")]
    [InlineData("TOC 1")]
    [InlineData("Toc 9")]
    public void MD_BLK_01_TocEntryStyleThatInheritsAnOutlineLevelIsAnOrdinaryParagraph(string name)
    {
        string markdown = Convert(PWith("<w:pStyle w:val=\"TOC1\"/>", R("Intro")), TocStyles(name));

        Assert.Equal("Intro\n", markdown);
    }

    [Fact]
    public void MD_BLK_01_TocEntryStyleIgnoresItsOwnOutlineLevel()
    {
        string markdown = Convert(
            PWith("<w:pStyle w:val=\"TOC1\"/>", R("Intro")),
            TocStyles(tocParagraphProperties: "<w:outlineLvl w:val=\"1\"/>"));

        Assert.Equal("Intro\n", markdown);
    }

    [Fact]
    public void MD_BLK_01_TocEntryStyleIgnoresADirectOutlineLevel()
    {
        string markdown = Convert(PWith("<w:pStyle w:val=\"TOC1\"/><w:outlineLvl w:val=\"2\"/>", R("Intro")), TocStyles());

        Assert.Equal("Intro\n", markdown);
    }

    [Fact]
    public void MD_BLK_01_TocEntryStyleIsFoundByNameAndNotByStyleId()
    {
        string styles = Styles(
            StyleXml.Style("Verzeichnis1", name: "toc 1", paragraphProperties: "<w:outlineLvl w:val=\"0\"/>"),
            StyleXml.Style("TOC1", name: "Index entry", paragraphProperties: "<w:outlineLvl w:val=\"0\"/>"));

        Assert.Equal("A\n", Convert(PWith("<w:pStyle w:val=\"Verzeichnis1\"/>", R("A")), styles));
        Assert.Equal("# B\n", Convert(PWith("<w:pStyle w:val=\"TOC1\"/>", R("B")), styles));
    }

    [Theory]
    [InlineData("toc 0")]
    [InlineData("toc 10")]
    [InlineData("toc")]
    [InlineData("toc 1 para")]
    public void MD_BLK_01_StyleNamesThatAreNotBuiltInTocEntriesKeepTheirInheritedLevel(string name)
    {
        string markdown = Convert(PWith("<w:pStyle w:val=\"TOC1\"/>", R("Intro")), TocStyles(name));

        Assert.Equal("# Intro\n", markdown);
    }

    [Fact]
    public void MD_BLK_01_TocHeadingStyleFollowsTheOrdinaryChainRules()
    {
        string withBodyOutline = Styles(
            Heading(1),
            StyleXml.Style("TOCHeading", name: "TOC Heading", basedOn: "Heading1", paragraphProperties: "<w:outlineLvl w:val=\"9\"/>"));
        string inheriting = Styles(
            Heading(1),
            StyleXml.Style("TOCHeading", name: "TOC Heading", basedOn: "Heading1"));

        Assert.Equal("Contents\n", Convert(PWith("<w:pStyle w:val=\"TOCHeading\"/>", R("Contents")), withBodyOutline));
        Assert.Equal("# Contents\n", Convert(PWith("<w:pStyle w:val=\"TOCHeading\"/>", R("Contents")), inheriting));
    }

    [Fact]
    public void MD_BLK_01_TocEntryInATableCellStaysAnOrdinaryParagraph()
    {
        string table = "<w:tbl><w:tr><w:tc>" + PWith("<w:pStyle w:val=\"TOC1\"/>", R("Cell")) + "</w:tc></w:tr></w:tbl>";

        Assert.DoesNotContain('#', Convert(table, TocStyles()));
    }

    [Fact]
    public void MD_BLK_01_TocEntryIsReportedAsAParagraphWhereAnydocWritesAClampedHeading()
    {
        (string markdown, string[] deviations) = ConvertWithDeviations(PWith("<w:pStyle w:val=\"TOC1\"/>", R("Intro")), TocStyles());

        Assert.Equal("Intro\n", markdown);
        Assert.Equal(
            ["""{"rule":"MD-BLK-01","kind":"structure","feature":"paragraphs","delta":1}""", """{"rule":"MD-BLK-01","kind":"structure","feature":"h6","delta":-1}"""],
            deviations);
    }

    [Fact]
    public void MD_BLK_01_TocEntryWithoutAnInheritedLevelReportsNoDeviation()
    {
        string styles = Styles(StyleXml.Style("TOC1", name: "toc 1"));

        (string markdown, string[] deviations) = ConvertWithDeviations(PWith("<w:pStyle w:val=\"TOC1\"/>", R("Intro")), styles);

        Assert.Equal("Intro\n", markdown);
        Assert.Empty(deviations);
    }
}
