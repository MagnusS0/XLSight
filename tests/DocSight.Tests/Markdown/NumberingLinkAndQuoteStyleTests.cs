using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NumberingXml;

namespace DocSight.Tests.Markdown;

// Numbering style ids, dangling numbering links and quote styles with outline levels (MD-LST-13, MD-LST-14, MD-BLK-11).
public sealed class NumberingLinkAndQuoteStyleTests
{
    private static string Item(string text) => PWith(NumPr(1, 0), R(text));

    [Fact]
    public void MD_LST_14_NumStyleLinkWithAnEscapedAmpersandIdFindsItsStyle()
    {
        const string id = "A&amp;amp;"; // The decoded id is "A&amp;".
        string styles = StyleXml.StylesPart(StyleXml.Style(id, type: "numbering", name: "Linked", paragraphProperties: NumPr(2)));
        string numbering = Part(
            Abstract(0, Levels("bullet"), $"<w:numStyleLink w:val=\"{id}\"/>")
            + Abstract(1, Levels())
            + Num(1, 0)
            + Num(2, 1));

        Assert.Equal("1. linked\n", Md.Convert(Item("linked"), styles, numbering: numbering));
    }

    [Fact]
    public void MD_LST_13_LevelPStyleWithAnEscapedAmpersandIdBindsToItsStyle()
    {
        const string id = "P&amp;amp;";
        string styles = StyleXml.StylesPart(StyleXml.Style(id, name: "Para", paragraphProperties: NumPr(1)));
        string numbering = Part(Abstract(0, Level(0) + Level(1, "bullet", pStyle: id)) + Num(1, 0));

        Assert.Equal("- x\n", Md.Convert(PWith($"<w:pStyle w:val=\"{id}\"/>", R("x")), styles, numbering: numbering));
    }

    [Fact]
    public void MD_LST_14_NumberingStyleThatNamesAMissingNumIdKeepsTheOwnLevels()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Outline", type: "numbering", name: "Outline", paragraphProperties: NumPr(99)));
        string numbering = Part(
            Abstract(0, Levels("bullet"), "<w:numStyleLink w:val=\"Outline\"/>")
            + Abstract(1, Levels(), "<w:styleLink w:val=\"Outline\"/>")
            + Num(1, 0));

        Assert.Equal("- test\n", Md.Convert(Item("test"), styles, numbering: numbering));
    }

    private static readonly string s_quoteWithOutline = StyleXml.StylesPart(
        StyleXml.Style("Q", name: "Quote", paragraphProperties: "<w:outlineLvl w:val=\"0\"/>"));

    [Fact]
    public void MD_BLK_11_DirectOutlineLevelNineLeavesAQuoteStyleAQuote()
    {
        string body = PWith("<w:pStyle w:val=\"Q\"/><w:outlineLvl w:val=\"9\"/>", R("quoted"));

        Assert.Equal("> quoted\n", Md.Convert(body, s_quoteWithOutline));
    }

    [Fact]
    public void MD_BLK_11_QuoteStyleWithOutlineLevelAndNoDirectLevelStaysAHeading()
    {
        Assert.Equal("# quoted\n", Md.Convert(PWith("<w:pStyle w:val=\"Q\"/>", R("quoted")), s_quoteWithOutline));
    }
}
