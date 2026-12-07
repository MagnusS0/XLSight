using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class HiddenTextTests
{
    private const string Hidden = "<w:vanish/>";

    [Fact]
    public void MD_DOC_05_RunWithVanishIsDropped()
    {
        Assert.Equal("visible  end\n", Convert(P(R("visible "), R("secret", Hidden), R(" end"))));
    }

    [Fact]
    public void MD_DOC_05_VanishFalseKeepsTheRun()
    {
        Assert.Equal("shown\n", Convert(P(R("shown", "<w:vanish w:val=\"0\"/>"))));
    }

    [Fact]
    public void MD_DOC_05_ParagraphWithOnlyHiddenRunsProducesNoOutput()
    {
        Assert.Equal("after\n", Convert(P(R("a", Hidden), R("b", Hidden)) + PT("after")));
    }

    [Fact]
    public void MD_DOC_05_VanishFromAParagraphStyleHidesTheText()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Hid", name: "Hid", runProperties: Hidden));

        Assert.Equal("after\n", Convert(PWith("<w:pStyle w:val=\"Hid\"/>", R("secret")) + PT("after"), styles));
    }

    [Fact]
    public void MD_DOC_05_VanishFromACharacterStyleHidesTheRun()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Hid", type: "character", name: "Hid", runProperties: Hidden));

        Assert.Equal("a\n", Convert(P(R("a"), R("secret", "<w:rStyle w:val=\"Hid\"/>")), styles));
    }

    [Fact]
    public void MD_DOC_05_DirectVanishFalseOverridesAHiddenStyle()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Hid", name: "Hid", runProperties: Hidden));

        Assert.Equal("shown\n", Convert(PWith("<w:pStyle w:val=\"Hid\"/>", R("shown", "<w:vanish w:val=\"0\"/>")), styles));
    }

    [Fact]
    public void MD_DOC_05_VanishFromTheDefaultParagraphStyleHidesUnstyledParagraphs()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", name: "Normal", isDefault: true, runProperties: Hidden));

        Assert.Equal(string.Empty, Convert(PT("secret"), styles));
    }

    [Fact]
    public void MD_DOC_05_TabsBreaksSymbolsAndHyphensInAHiddenRunAreDropped()
    {
        string hiddenRun = $"<w:r><w:rPr>{Hidden}</w:rPr><w:tab/><w:br/><w:noBreakHyphen/><w:sym w:font=\"Symbol\" w:char=\"F0B7\"/><w:t>x</w:t></w:r>";

        Assert.Equal("ab\n", Convert(P(R("a"), hiddenRun, R("b"))));
    }

    [Fact]
    public void MD_DOC_05_HiddenTextIsReportedAsDroppedAndAdjacentHiddenRunsJoin()
    {
        (string markdown, string[] deviations) = ConvertWithDeviations(P(R("keep "), R("alpha", Hidden), R(" beta", Hidden), R("tail")));

        Assert.Equal("keep tail\n", markdown);
        Assert.Equal(["""{"rule":"MD-DOC-05","kind":"dropped-text","text":"alpha beta"}"""], deviations);
    }

    [Fact]
    public void MD_DOC_05_HiddenRunsSeparatedByVisibleTextAreReportedSeparately()
    {
        (_, string[] deviations) = ConvertWithDeviations(P(R("one", Hidden), R("visible"), R("two", Hidden)));

        Assert.Equal(
            [
                """{"rule":"MD-DOC-05","kind":"dropped-text","text":"one"}""",
                """{"rule":"MD-DOC-05","kind":"dropped-text","text":"two"}""",
            ],
            deviations);
    }

    [Fact]
    public void MD_DOC_05_ParagraphThatVanishesCompletelyChangesTheParagraphCount()
    {
        (string markdown, string[] deviations) = ConvertWithDeviations(P(R("secret words", Hidden)) + PT("shown"));

        Assert.Equal("shown\n", markdown);
        Assert.Equal(["""{"rule":"MD-DOC-05","kind":"dropped-text","text":"secret words","feature":"paragraphs","delta":-1}"""], deviations);
    }

    [Fact]
    public void MD_DOC_05_HeadingThatVanishesCompletelyChangesTheHeadingCount()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading2", name: "heading 2", runProperties: Hidden));

        (_, string[] deviations) = ConvertWithDeviations(PWith("<w:pStyle w:val=\"Heading2\"/>", R("hidden title")), styles);

        Assert.Equal(["""{"rule":"MD-DOC-05","kind":"dropped-text","text":"hidden title","feature":"h2","delta":-1}"""], deviations);
    }

    [Fact]
    public void MD_DOC_05_DocumentWithoutHiddenTextHasAnEmptySidecar()
    {
        (_, string[] deviations) = ConvertWithDeviations(PT("plain"));

        Assert.Empty(deviations);
    }
}
