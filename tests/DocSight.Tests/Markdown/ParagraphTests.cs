using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class ParagraphTests
{
    private const string Break = "<w:r><w:br/></w:r>";
    private const string PageBreak = "<w:r><w:br w:type=\"page\"/></w:r>";

    public static TheoryData<string, string> ParagraphCases => new()
    {
        // One paragraph element is one paragraph block.
        { P(R("a "), R("b")) + PT("c"), "a b\n\nc\n" },
        // Leading white space is removed and never makes a code block.
        { PT("        indented text"), "indented text\n" },
        // Trailing white space is removed.
        { PT("text   \t"), "text\n" },
    };

    [Theory]
    [MemberData(nameof(ParagraphCases))]
    public void MD_BLK_07_ParagraphElementIsOneBlockWithoutEdgeWhiteSpace(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    public static TheoryData<string, string> BreakCases => new()
    {
        // A break without a type renders a backslash and a newline.
        { P(R("Line one"), Break, R("line two")), "Line one\\\nline two\n" },
        // A break at the start or the end of a paragraph is dropped.
        { P(Break, R("text"), Break), "text\n" },
        // A paragraph that has only breaks produces no output.
        { P(Break, Break), string.Empty },
        // Consecutive breaks collapse to one, so paragraphs stay one block.
        { P(R("a"), Break, Break, Break, R("b")), "a\\\nb\n" },
        // The leading white space of a line after a break is removed.
        { P(R("a"), Break, R("   b")), "a\\\nb\n" },
        // Trailing white space before a break is kept, so the backslash stays.
        { P(R("a "), Break, R("b")), "a \\\nb\n" },
    };

    [Theory]
    [MemberData(nameof(BreakCases))]
    public void MD_BLK_08_LineBreakInsideTextIsOneBackslashHardBreak(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Theory]
    [InlineData("<w:r><w:br w:type=\"textWrapping\"/></w:r>")]
    [InlineData("<w:r><w:cr/></w:r>")]
    [InlineData("<w:r><w:br w:clear=\"all\"/></w:r>")]
    public void MD_BLK_08_TextWrappingBreakAndCarriageReturnAreHardBreaks(string breakRun)
    {
        Assert.Equal("a\\\nb\n", Convert(P(R("a"), breakRun, R("b"))));
    }

    public static TheoryData<string, string> LayoutBreakCases => new()
    {
        // A page break alone produces no output.
        { P(PageBreak), string.Empty },
        // A page break between two words leaves a single space.
        { P(R("one"), PageBreak, R("two")), "one two\n" },
        // A page break after a space adds no second space.
        { P(R("one "), PageBreak, R("two")), "one two\n" },
        // A column break and a rendered page break are not line breaks.
        { P(R("a"), "<w:r><w:br w:type=\"column\"/></w:r>", R("b"), "<w:r><w:lastRenderedPageBreak/></w:r>", R("c")), "a bc\n" },
        // Section properties produce no output.
        { PT("a") + "<w:sectPr><w:pgSz w:w=\"1\"/></w:sectPr>" + PWith("<w:sectPr/>") + PT("b"), "a\n\nb\n" },
    };

    [Theory]
    [MemberData(nameof(LayoutBreakCases))]
    public void MD_BLK_09_PageColumnAndSectionBreaksWriteNoBlock(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_BLK_10_NoHorizontalRuleIsWrittenForABorderedParagraph()
    {
        Assert.Equal("text\n", Convert(PWith("<w:pBdr><w:bottom w:val=\"single\"/></w:pBdr>", R("text"))));
    }
}
