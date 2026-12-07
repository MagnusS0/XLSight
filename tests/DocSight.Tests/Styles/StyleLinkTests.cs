using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using Xunit;
using static DocSight.Tests.TestSupport.StyleXml;

namespace DocSight.Tests.Styles;

/// <summary>Heading, quote, code and chain behavior of the link step.</summary>
public sealed class StyleLinkTests
{
    private static string Heading(string id, int level, string? basedOn = null) =>
        Style(id, name: $"heading {level}", basedOn: basedOn, paragraphProperties: $"""<w:outlineLvl w:val="{level - 1}"/>""");

    [Theory]
    [InlineData("heading 1", 1)]
    [InlineData("Heading 2", 2)]
    [InlineData("HEADING 9", 9)]
    [InlineData("  heading 3  ", 3)]
    [InlineData("heading   4", 4)]
    [InlineData("Heading&#32;5", 5)]
    public void MD_BLK_01_HeadingNameGivesItsLevel(string name, int level)
    {
        StyleTable table = ReadStyles(Style("X", name: name));

        ref readonly StyleRecord style = ref table[table.Find("X")];

        Assert.Equal(level, style.HeadingLevel);
        Assert.True(style.HeadingFromName);
        Assert.Equal(StyleClass.Heading, style.Class);
    }

    [Theory]
    [InlineData("heading 0")]
    [InlineData("heading 10")]
    [InlineData("heading")]
    [InlineData("heading1")]
    [InlineData("heading x")]
    [InlineData("Heading 1 Char")]
    [InlineData("Subtitle")]
    [InlineData("Normal")]
    public void MD_BLK_01_NamesThatAreNotBuiltInHeadingsGiveNoHeading(string name)
    {
        StyleTable table = ReadStyles(Style("X", name: name));

        Assert.Equal(0, table[table.Find("X")].HeadingLevel);
        Assert.Equal(StyleClass.None, table[table.Find("X")].Class);
    }

    [Fact]
    public void MD_BLK_01_HeadingIsMatchedByNameAndNotByStyleId()
    {
        StyleTable table = ReadStyles(
            Style("Heading1", name: "My Heading")
            + Style("Kop1", name: "heading 1"));

        Assert.Equal(0, table[table.Find("Heading1")].HeadingLevel);
        Assert.Equal(1, table[table.Find("Kop1")].HeadingLevel);
    }

    [Fact]
    public void MD_BLK_05_TitleIsALevelOneHeadingWithItsOwnClass()
    {
        StyleTable table = ReadStyles(Style("Title", name: "Title") + Style("Sub", name: "Subtitle") + Style("Mine", name: "title", basedOn: "Title"));

        Assert.Equal(StyleClass.Title, table[table.Find("Title")].Class);
        Assert.Equal(1, table[table.Find("Title")].HeadingLevel);
        Assert.Equal(StyleClass.None, table[table.Find("Sub")].Class);
        Assert.Equal(StyleClass.Title, table[table.Find("Mine")].Class);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(4, 5)]
    [InlineData(8, 9)]
    [InlineData(9, 0)]
    [InlineData(40, 0)]
    public void MD_BLK_01_OutlineLevelGivesTheHeadingLevelWhenTheNameDoesNot(int outline, int level)
    {
        StyleTable table = ReadStyles(Style("X", name: "Custom", paragraphProperties: $"""<w:outlineLvl w:val="{outline}"/>"""));

        ref readonly StyleRecord style = ref table[table.Find("X")];

        Assert.Equal(level, style.HeadingLevel);
        Assert.False(style.HeadingFromName);
        Assert.Equal(level > 0 ? StyleClass.Heading : StyleClass.None, style.Class);
    }

    [Fact]
    public void MD_BLK_01_AStyleInheritsTheHeadingLevelThroughBasedOn()
    {
        StyleTable table = ReadStyles(Heading("H2", 2) + Style("Mine", basedOn: "H2") + Style("Deeper", basedOn: "Mine"));

        Assert.Equal(2, table[table.Find("Deeper")].HeadingLevel);
        Assert.True(table[table.Find("Deeper")].HeadingFromName);
        Assert.Equal(StyleClass.Heading, table[table.Find("Deeper")].Class);
    }

    [Fact]
    public void MD_BLK_01_TheNearestStyleThatSpecifiesALevelWins()
    {
        StyleTable table = ReadStyles(
            Heading("H1", 1)
            + Style("Mine", name: "My", basedOn: "H1", paragraphProperties: """<w:outlineLvl w:val="3"/>"""));

        ref readonly StyleRecord style = ref table[table.Find("Mine")];

        Assert.Equal(4, style.HeadingLevel);
        Assert.False(style.HeadingFromName);
    }

    [Fact]
    public void MD_BLK_01_OutlineLevelNineStopsInheritanceOfAHeading()
    {
        StyleTable table = ReadStyles(
            Heading("H1", 1)
            + Style("Body", basedOn: "H1", paragraphProperties: """<w:outlineLvl w:val="9"/>""")
            + Style("BodyChild", basedOn: "Body"));

        Assert.Equal(0, table[table.Find("Body")].HeadingLevel);
        Assert.Equal(0, table[table.Find("BodyChild")].HeadingLevel);
        Assert.Equal(StyleClass.None, table[table.Find("BodyChild")].Class);
    }

    [Fact]
    public void MD_BLK_01_ANameInTheStyleItselfBeatsItsOutlineLevel()
    {
        StyleTable table = ReadStyles(Style("X", name: "heading 2", paragraphProperties: """<w:outlineLvl w:val="5"/>"""));

        Assert.Equal(2, table[table.Find("X")].HeadingLevel);
    }

    [Fact]
    public void MD_BLK_01_ADirectOutlineLevelOverridesAStyleLevelFromOutlineLvl()
    {
        StyleTable table = ReadStyles(Style("Custom", name: "Custom", paragraphProperties: """<w:outlineLvl w:val="1"/>"""));
        int style = table.Find("Custom");

        Assert.Equal(2, table.HeadingLevel(style, directHeadingLevel: -1));
        Assert.Equal(5, table.HeadingLevel(style, directHeadingLevel: 5));
        Assert.Equal(0, table.HeadingLevel(style, directHeadingLevel: 0));
    }

    [Fact]
    public void MD_BLK_01_ADirectOutlineLevelMakesAPlainParagraphAHeading()
    {
        StyleTable table = ReadStyles(Style("Normal", isDefault: true, name: "Normal"));

        Assert.True(OoxmlValues.TryParseOutlineAsHeadingLevel("2"u8, out int level));
        Assert.Equal(3, level);
        Assert.Equal(3, table.HeadingLevel(paragraphStyle: -1, directHeadingLevel: level));
        Assert.Equal(0, table.HeadingLevel(paragraphStyle: -1, directHeadingLevel: -1));
    }

    [Fact]
    public void MD_BLK_01_AParagraphInABuiltInHeadingStyleIgnoresADirectOutlineLevel()
    {
        StyleTable table = ReadStyles(Heading("H1", 1) + Style("Mine", basedOn: "H1") + Style("Title", name: "Title"));

        Assert.Equal(1, table.HeadingLevel(table.Find("H1"), directHeadingLevel: 4));
        Assert.Equal(1, table.HeadingLevel(table.Find("Mine"), directHeadingLevel: 0));
        Assert.Equal(1, table.HeadingLevel(table.Find("Title"), directHeadingLevel: 7));
    }

    [Fact]
    public void MD_BLK_01_AnOutlineLevelNineInTheStyleCanBeOverriddenByADirectLevel()
    {
        StyleTable table = ReadStyles(Style("Body", paragraphProperties: """<w:outlineLvl w:val="9"/>"""));

        Assert.Equal(3, table.HeadingLevel(table.Find("Body"), directHeadingLevel: 3));
    }

    [Fact]
    public void MD_BLK_13_ParagraphWithoutAStyleUsesTheDefaultParagraphStyleForHeadings()
    {
        StyleTable table = ReadStyles(Style("Normal", isDefault: true, name: "Normal", paragraphProperties: """<w:outlineLvl w:val="1"/>"""));

        Assert.Equal(2, table.HeadingLevel(paragraphStyle: -1, directHeadingLevel: -1));
    }

    [Fact]
    public void MD_BLK_13_TheFirstStyleThatClaimsToBeTheDefaultWins()
    {
        StyleTable table = ReadStyles(
            Style("A")
            + Style("B", isDefault: true)
            + Style("C", isDefault: true)
            + Style("Char", type: "character", isDefault: true)
            + Style("Table", type: "table", isDefault: true));

        Assert.Equal(table.Find("B"), table.DefaultParagraphStyle);
        Assert.Equal(table.Find("Char"), table.DefaultCharacterStyle);
        Assert.Equal(table.Find("B"), table.EffectiveParagraphStyle(-1));
        Assert.Equal(table.Find("A"), table.EffectiveParagraphStyle(table.Find("A")));
    }

    [Fact]
    public void MD_BLK_13_ADocumentWithoutADefaultParagraphStyleBehavesAsIfTheParagraphHadNoStyle()
    {
        StyleTable table = ReadStyles(Style("A", runProperties: "<w:b/>") + Style("Char", type: "character", isDefault: true));

        Assert.Equal(-1, table.DefaultParagraphStyle);
        Assert.Equal(-1, table.EffectiveParagraphStyle(-1));
        Assert.Equal(RunToggles.None, table.ParagraphBase(-1));
        Assert.Equal(0, table.HeadingLevel(-1, -1));
    }

    [Theory]
    [InlineData("Quote", "Quote")]
    [InlineData("intense quote", "Quote")]
    [InlineData("Block Text", "Quote")]
    [InlineData("quotations", "Quote")]
    [InlineData("Source Code", "Code")]
    [InlineData("Preformatted Text", "Code")]
    [InlineData("HTML Preformatted", "Code")]
    [InlineData("Quote Char", "None")]
    [InlineData("Code", "None")]
    public void MD_BLK_11_MD_BLK_12_QuoteAndCodeStylesAreFoundByName(string name, string expected)
    {
        StyleTable table = ReadStyles(Style("X", name: name));

        Assert.Equal(expected, table[table.Find("X")].Class.ToString());
    }

    [Fact]
    public void MD_BLK_11_AStyleBasedOnAQuoteStyleIsAQuote()
    {
        StyleTable table = ReadStyles(Style("Q", name: "Quote") + Style("Mine", name: "My Quote", basedOn: "Q") + Style("Code", name: "Source Code") + Style("MyCode", basedOn: "Code"));

        Assert.Equal(StyleClass.Quote, table[table.Find("Mine")].Class);
        Assert.Equal(StyleClass.Code, table[table.Find("MyCode")].Class);
    }

    [Fact]
    public void MD_BLK_11_TheNearestQuoteOrCodeNameWinsAlongTheChain()
    {
        StyleTable table = ReadStyles(Style("Q", name: "Quote") + Style("C", name: "Source Code", basedOn: "Q"));

        Assert.Equal(StyleClass.Code, table[table.Find("C")].Class);
    }

    [Fact]
    public void MD_BLK_01_AHeadingStyleIsNotAlsoAQuote()
    {
        StyleTable table = ReadStyles(Style("Q", name: "Quote", paragraphProperties: """<w:outlineLvl w:val="0"/>"""));

        Assert.Equal(StyleClass.Heading, table[table.Find("Q")].Class);
    }

    [Fact]
    public void MD_BLK_13_AQuoteStyleThatIsTheDefaultAppliesToParagraphsWithoutAStyle()
    {
        StyleTable table = ReadStyles(Style("Normal", name: "Quote", isDefault: true));

        Assert.Equal(StyleClass.Quote, table[table.EffectiveParagraphStyle(-1)].Class);
    }

    [Fact]
    public void Link_CutsAChainThatContainsACycleWithoutThrowing()
    {
        StyleTable table = ReadStyles(
            Style("A", basedOn: "B", runProperties: "<w:b/>")
            + Style("B", basedOn: "A", runProperties: "<w:i/>", name: "heading 3")
            + Style("Child", basedOn: "A"));

        ref readonly StyleRecord a = ref table[table.Find("A")];
        ref readonly StyleRecord child = ref table[table.Find("Child")];

        Assert.True(a.IsChainCut);
        Assert.True(child.IsChainCut);
        Assert.Equal(3, table.CyclicStyleCount);
        Assert.Equal(RunToggles.Bold | RunToggles.Italic, a.Parity);
        Assert.Equal(3, a.HeadingLevel);
    }

    [Fact]
    public void Link_CutsAStyleThatIsBasedOnItself()
    {
        StyleTable table = ReadStyles(Style("A", basedOn: "A", runProperties: "<w:b/>"));

        ref readonly StyleRecord style = ref table[table.Find("A")];

        Assert.True(style.IsChainCut);
        Assert.Equal(1, table.CyclicStyleCount);
        Assert.Equal(RunToggles.Bold, style.Parity);
    }

    [Fact]
    public void Link_CutsAChainLongerThanTheDepthLimitAndKeepsTheOthers()
    {
        const int Length = StyleTable.MaxChainDepth + 6;
        string body = string.Concat(Enumerable.Range(0, Length).Select(i =>
            i == Length - 1
                ? Heading($"S{i}", 1)
                : Style($"S{i}", basedOn: $"S{i + 1}")));

        StyleTable table = ReadStyles(body);

        // S5 has 65 styles in its chain, S6 has exactly 64, which reaches the heading at the end.
        Assert.True(table[table.Find("S5")].IsChainCut);
        Assert.Equal(0, table[table.Find("S5")].HeadingLevel);
        Assert.False(table[table.Find("S6")].IsChainCut);
        Assert.Equal(1, table[table.Find("S6")].HeadingLevel);
        Assert.Equal(6, table.OverlongChainCount);
        Assert.Equal(0, table.CyclicStyleCount);
    }

    [Fact]
    public void Link_CountsHeadingStyles()
    {
        StyleTable table = ReadStyles(Heading("H1", 1) + Heading("H2", 2) + Style("Child", basedOn: "H2") + Style("Body"));

        Assert.Equal(3, table.HeadingStyleCount);
    }

    [Fact]
    public void Link_ResolvesFourThousandChainedStylesWithoutRecursion()
    {
        string body = string.Concat(Enumerable.Range(0, 4000).Select(i => Style($"S{i}", basedOn: $"S{i + 1}", runProperties: "<w:b/>")));

        StyleTable table = ReadStyles(body);

        Assert.Equal(4000, table.Count);
        Assert.True(table[0].IsChainCut);
        Assert.False(table[table.Count - 1].IsChainCut);
    }

    [Fact]
    public void MD_BLK_01_TocEntryStyleIsResolvedOnceAsNoHeadingWithTheAnydocLevelKept()
    {
        StyleTable table = ReadStyles(
            Style("Heading11", name: "Heading 11", paragraphProperties: "<w:outlineLvl w:val=\"0\"/>")
            + Style("TOC1", name: "toc 1", basedOn: "Heading11")
            + Style("Child", name: "Contents Child", basedOn: "TOC1"));

        ref readonly StyleRecord toc = ref table[table.Find("TOC1")];
        Assert.True(toc.IsTocEntry);
        Assert.Equal(0, toc.HeadingLevel);
        Assert.False(toc.HeadingFromName);
        Assert.Equal(StyleClass.TocEntry, toc.Class);
        Assert.Equal(11, toc.AnydocHeadingLevel);
        Assert.Equal(0, table.HeadingLevel(table.Find("TOC1"), directHeadingLevel: 3));
    }

    [Fact]
    public void MD_BLK_01_StyleBasedOnATocEntryStyleIsNotItselfATocEntry()
    {
        StyleTable table = ReadStyles(
            Style("TOC1", name: "toc 1", paragraphProperties: "<w:outlineLvl w:val=\"0\"/>")
            + Style("Child", name: "Contents Child", basedOn: "TOC1"));

        Assert.False(table[table.Find("Child")].IsTocEntry);
        Assert.Equal(1, table[table.Find("Child")].HeadingLevel);
    }
}
