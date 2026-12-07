using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class ParagraphTests
{
    private const string Break = "<w:r><w:br/></w:r>";

    [Fact]
    public void MD_BLK_07_OneParagraphElementIsOneParagraphBlock()
    {
        Assert.Equal("a b\n\nc\n", Convert(P(R("a "), R("b")) + PT("c")));
    }

    [Fact]
    public void MD_BLK_07_LeadingWhiteSpaceIsRemovedAndNeverMakesACodeBlock()
    {
        Assert.Equal("indented text\n", Convert(PT("        indented text")));
    }

    [Fact]
    public void MD_BLK_07_TrailingWhiteSpaceIsRemoved()
    {
        Assert.Equal("text\n", Convert(PT("text   \t")));
    }

    [Fact]
    public void MD_BLK_08_BreakWithoutTypeRendersBackslashAndNewline()
    {
        Assert.Equal("Line one\\\nline two\n", Convert(P(R("Line one"), Break, R("line two"))));
    }

    [Theory]
    [InlineData("<w:r><w:br w:type=\"textWrapping\"/></w:r>")]
    [InlineData("<w:r><w:cr/></w:r>")]
    [InlineData("<w:r><w:br w:clear=\"all\"/></w:r>")]
    public void MD_BLK_08_TextWrappingBreakAndCarriageReturnAreHardBreaks(string breakRun)
    {
        Assert.Equal("a\\\nb\n", Convert(P(R("a"), breakRun, R("b"))));
    }

    [Fact]
    public void MD_BLK_08_BreakAtTheStartOrTheEndOfAParagraphIsDropped()
    {
        Assert.Equal("text\n", Convert(P(Break, R("text"), Break)));
    }

    [Fact]
    public void MD_BLK_08_ParagraphThatHasOnlyBreaksProducesNoOutput()
    {
        Assert.Equal(string.Empty, Convert(P(Break, Break)));
    }

    [Fact]
    public void MD_BLK_08_ConsecutiveBreaksCollapseToOneSoParagraphsStayOneBlock()
    {
        Assert.Equal("a\\\nb\n", Convert(P(R("a"), Break, Break, Break, R("b"))));
    }

    [Fact]
    public void MD_BLK_08_LeadingWhiteSpaceOfALineAfterABreakIsRemoved()
    {
        Assert.Equal("a\\\nb\n", Convert(P(R("a"), Break, R("   b"))));
    }

    [Fact]
    public void MD_BLK_08_TrailingWhiteSpaceBeforeABreakIsKeptSoTheBackslashStays()
    {
        Assert.Equal("a \\\nb\n", Convert(P(R("a "), Break, R("b"))));
    }

    [Fact]
    public void MD_BLK_09_PageBreakAloneProducesNoOutput()
    {
        Assert.Equal(string.Empty, Convert(P("<w:r><w:br w:type=\"page\"/></w:r>")));
    }

    [Fact]
    public void MD_BLK_09_PageBreakBetweenTwoWordsLeavesASingleSpace()
    {
        Assert.Equal("one two\n", Convert(P(R("one"), "<w:r><w:br w:type=\"page\"/></w:r>", R("two"))));
    }

    [Fact]
    public void MD_BLK_09_PageBreakAfterASpaceAddsNoSecondSpace()
    {
        Assert.Equal("one two\n", Convert(P(R("one "), "<w:r><w:br w:type=\"page\"/></w:r>", R("two"))));
    }

    [Fact]
    public void MD_BLK_09_ColumnBreakAndRenderedPageBreakAreNotLineBreaks()
    {
        string markdown = Convert(P(R("a"), "<w:r><w:br w:type=\"column\"/></w:r>", R("b"), "<w:r><w:lastRenderedPageBreak/></w:r>", R("c")));

        Assert.Equal("a b<!-- page 2 -->c\n", markdown);
    }

    [Fact]
    public void MD_BLK_09_SectionPropertiesProduceNoOutput()
    {
        string markdown = Convert(PT("a") + "<w:sectPr><w:pgSz w:w=\"1\"/></w:sectPr>" + PWith("<w:sectPr/>") + PT("b"));

        Assert.Equal("a\n\nb\n", markdown);
    }

    [Fact]
    public void MD_BLK_10_NoHorizontalRuleIsWrittenForABorderedParagraph()
    {
        Assert.Equal("text\n", Convert(PWith("<w:pBdr><w:bottom w:val=\"single\"/></w:pBdr>", R("text"))));
    }
}
