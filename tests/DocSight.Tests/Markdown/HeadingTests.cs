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

    public static TheoryData<string, string?, string> StyleLevelCases => new()
    {
        // The heading style name matches without regard to case.
        { PWith("<w:pStyle w:val=\"H\"/>", R("T")), Styles(StyleXml.Style("H", name: "HEADING 2")), "## T\n" },
        // The level comes from the style name and not from the style id.
        { PWith(UseHeading1, R("T")), Styles(StyleXml.Style("Heading1", name: "Normal")), "T\n" },
        // The Title style gives level one.
        { PWith("<w:pStyle w:val=\"Title\"/>", R("T")), Styles(StyleXml.Style("Title", name: "Title")), "# T\n" },
        // Outline level nine stops inheritance.
        {
            PWith("<w:pStyle w:val=\"Body\"/>", R("T")),
            Styles(
                StyleXml.Style("Base", name: "Base", paragraphProperties: "<w:outlineLvl w:val=\"0\"/>"),
                StyleXml.Style("Body", name: "Body", basedOn: "Base", paragraphProperties: "<w:outlineLvl w:val=\"9\"/>")),
            "T\n"
        },
        // Walking basedOn finds the heading level of an ancestor.
        { PWith("<w:pStyle w:val=\"Child\"/>", R("T")), Styles(Heading(2), StyleXml.Style("Child", name: "Child", basedOn: "Heading2")), "## T\n" },
        // A direct outline level overrides the style result.
        { PWith("<w:outlineLvl w:val=\"2\"/>", R("T")), null, "### T\n" },
        // A built-in heading style ignores a direct outline level.
        { PWith(UseHeading1 + "<w:outlineLvl w:val=\"3\"/>", R("T")), Styles(Heading(1)), "# T\n" },
        // A TOC entry style ignores its own outline level.
        { PWith("<w:pStyle w:val=\"TOC1\"/>", R("Intro")), TocStyles(tocParagraphProperties: "<w:outlineLvl w:val=\"1\"/>"), "Intro\n" },
        // A TOC entry style ignores a direct outline level.
        { PWith("<w:pStyle w:val=\"TOC1\"/><w:outlineLvl w:val=\"2\"/>", R("Intro")), TocStyles(), "Intro\n" },
        // A TOC entry style is found by name and not by style id: the style named "toc 1" is a TOC entry ...
        { PWith("<w:pStyle w:val=\"Verzeichnis1\"/>", R("A")), TocEntryByNameStyles(), "A\n" },
        // ... and the style with the id TOC1 but another name is not.
        { PWith("<w:pStyle w:val=\"TOC1\"/>", R("B")), TocEntryByNameStyles(), "# B\n" },
        // The TOC Heading style follows the ordinary chain rules: an own outline level of 9 makes it body text ...
        {
            PWith("<w:pStyle w:val=\"TOCHeading\"/>", R("Contents")),
            Styles(Heading(1), StyleXml.Style("TOCHeading", name: "TOC Heading", basedOn: "Heading1", paragraphProperties: "<w:outlineLvl w:val=\"9\"/>")),
            "Contents\n"
        },
        // ... and without one it inherits the heading level.
        { PWith("<w:pStyle w:val=\"TOCHeading\"/>", R("Contents")), Styles(Heading(1), StyleXml.Style("TOCHeading", name: "TOC Heading", basedOn: "Heading1")), "# Contents\n" },
    };

    [Theory]
    [MemberData(nameof(StyleLevelCases))]
    public void MD_BLK_01_HeadingLevelComesFromTheStyleNameOutlineLevelAndBasedOnChain(string body, string? styles, string expected)
    {
        Assert.Equal(expected, Convert(body, styles));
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

    public static TheoryData<string, string, string> HeadingTextCases => new()
    {
        // A heading renders on one line, and a line break becomes a space.
        { PWith(UseHeading1, R("Alpha"), "<w:r><w:br/></w:r>", R("Beta")), Styles(Heading(1)), "# Alpha Beta\n" },
        // Emphasis that the heading style supplies is dropped.
        { PWith(UseHeading1, R("Title", "<w:b/>")), Styles(Heading(1, "<w:b/><w:i/>")), "# Title\n" },
        // Emphasis beyond the heading style is kept.
        { PWith(UseHeading1, R("Notice", "<w:b/>")), Styles(Heading(1)), "# **Notice**\n" },
        // Italic added to a bold heading style is kept, and bold is dropped.
        { PWith(UseHeading1, R("Note", "<w:b/><w:i/>")), Styles(Heading(1, "<w:b/>")), "# *Note*\n" },
        // Heading text gets no line-start escapes.
        { PWith(UseHeading1, R("1. Intro")), Styles(Heading(1)), "# 1. Intro\n" },
    };

    [Theory]
    [MemberData(nameof(HeadingTextCases))]
    public void MD_BLK_03_HeadingIsOneLineWithoutTheEmphasisOfItsStyle(string body, string styles, string expected)
    {
        Assert.Equal(expected, Convert(body, styles));
    }

    public static TheoryData<string, string> DefaultStyleCases => new()
    {
        // A paragraph without pStyle uses the default paragraph style.
        { Styles(StyleXml.Style("Normal", name: "Normal", isDefault: true, runProperties: "<w:b/>")), "**T**\n" },
        // The first default paragraph style in the file wins.
        {
            Styles(
                StyleXml.Style("A", name: "A", isDefault: true, runProperties: "<w:i/>"),
                StyleXml.Style("B", name: "B", isDefault: true, runProperties: "<w:b/>")),
            "*T*\n"
        },
        // A default paragraph style that is a heading makes unstyled paragraphs headings.
        { Styles(StyleXml.Style("Normal", name: "heading 2", isDefault: true)), "## T\n" },
        // A run without rStyle uses the default character style.
        { Styles(StyleXml.Style("Default", type: "character", name: "Default Paragraph Font", isDefault: true, runProperties: "<w:i/>")), "*T*\n" },
        // A document without a default style behaves as if the paragraph had no style.
        { Styles(StyleXml.Style("Other", name: "Other", runProperties: "<w:b/>")), "T\n" },
    };

    [Theory]
    [MemberData(nameof(DefaultStyleCases))]
    public void MD_BLK_13_UnstyledParagraphAndRunUseTheDefaultStyles(string styles, string expected)
    {
        Assert.Equal(expected, Convert(PT("T"), styles));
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

    private static string TocEntryByNameStyles() => Styles(
        StyleXml.Style("Verzeichnis1", name: "toc 1", paragraphProperties: "<w:outlineLvl w:val=\"0\"/>"),
        StyleXml.Style("TOC1", name: "Index entry", paragraphProperties: "<w:outlineLvl w:val=\"0\"/>"));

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
