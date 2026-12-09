using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class HiddenTextTests
{
    private const string Hidden = "<w:vanish/>";

    private static readonly string s_hiddenParagraphStyle = StyleXml.StylesPart(StyleXml.Style("Hid", name: "Hid", runProperties: Hidden));

    public static TheoryData<string, string?, string> HiddenCases => new()
    {
        // A run with vanish is dropped.
        { P(R("visible "), R("secret", Hidden), R(" end")), null, "visible  end\n" },
        // Vanish set to false keeps the run.
        { P(R("shown", "<w:vanish w:val=\"0\"/>")), null, "shown\n" },
        // A paragraph with only hidden runs produces no output.
        { P(R("a", Hidden), R("b", Hidden)) + PT("after"), null, "after\n" },
        // Vanish from a paragraph style hides the text.
        { PWith("<w:pStyle w:val=\"Hid\"/>", R("secret")) + PT("after"), s_hiddenParagraphStyle, "after\n" },
        // Vanish from a character style hides the run.
        {
            P(R("a"), R("secret", "<w:rStyle w:val=\"Hid\"/>")),
            StyleXml.StylesPart(StyleXml.Style("Hid", type: "character", name: "Hid", runProperties: Hidden)),
            "a\n"
        },
        // A direct vanish set to false overrides a hidden style.
        { PWith("<w:pStyle w:val=\"Hid\"/>", R("shown", "<w:vanish w:val=\"0\"/>")), s_hiddenParagraphStyle, "shown\n" },
        // Vanish from the default paragraph style hides unstyled paragraphs.
        { PT("secret"), StyleXml.StylesPart(StyleXml.Style("Normal", name: "Normal", isDefault: true, runProperties: Hidden)), string.Empty },
        // Tabs, breaks, symbols and hyphens in a hidden run are dropped.
        {
            P(R("a"), $"<w:r><w:rPr>{Hidden}</w:rPr><w:tab/><w:br/><w:noBreakHyphen/><w:sym w:font=\"Symbol\" w:char=\"F0B7\"/><w:t>x</w:t></w:r>", R("b")),
            null,
            "ab\n"
        },
    };

    [Theory]
    [MemberData(nameof(HiddenCases))]
    public void MD_DOC_05_RunThatIsHiddenDirectlyOrByAStyleIsDropped(string body, string? styles, string expected)
    {
        Assert.Equal(expected, Convert(body, styles));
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
