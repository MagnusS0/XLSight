using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class EscapingTests
{
    private const string Break = "<w:r><w:br/></w:r>";

    [Fact]
    public void MD_ESC_01_PlainProseStaysUnescaped()
    {
        Assert.Equal("Plain prose, with: punctuation (and) 100% of it; fine.\n", Convert(PT("Plain prose, with: punctuation (and) 100% of it; fine.")));
    }

    [Fact]
    public void MD_ESC_02_BackslashIsAlwaysEscaped()
    {
        Assert.Equal("C:\\\\dir \\\\\n", Convert(PT("C:\\dir \\")));
    }

    [Theory]
    [InlineData("a*b", "a\\*b")]
    [InlineData("2 * 3", "2 * 3")]
    [InlineData("a_b", "a_b")]
    [InlineData("snake_case_name", "snake_case_name")]
    [InlineData("see _this", "see \\_this")]
    [InlineData("a~b", "a\\~b")]
    [InlineData("a ~ b", "a ~ b")]
    [InlineData("use `x` now", "use \\`x\\` now")]
    [InlineData("a [b] c", "a \\[b] c")]
    [InlineData("costs $5", "costs \\$5")]
    [InlineData("costs $ 5", "costs $ 5")]
    public void MD_ESC_03_ConservativeEscaperEscapesPairableDelimitersBeforeNonSpace(string text, string expected)
    {
        Assert.Equal(expected + "\n", Convert(PT(text)));
    }

    [Fact]
    public void MD_ESC_03_DelimitersInsideEmphasisAreEscapedUnconditionally()
    {
        string markdown = Convert(P(R("a*b_c~d`e", "<w:b/>")));

        Assert.Equal("**a\\*b\\_c\\~d\\`e**\n", markdown);
    }

    [Fact]
    public void MD_ESC_03_DelimiterAtTheEndOfARunBeforeAStyledRunIsEscaped()
    {
        string markdown = Convert(P(R("a*"), R("b", "<w:b/>")));

        Assert.Equal("a\\***b**\n", markdown);
    }

    [Fact]
    public void MD_ESC_03_DelimiterAtTheEndOfTheParagraphIsNotEscaped()
    {
        Assert.Equal("a*\n", Convert(PT("a*")));
    }

    [Theory]
    [InlineData("# not a heading", "\\# not a heading")]
    [InlineData("##", "\\##")]
    [InlineData("#hashtag", "#hashtag")]
    [InlineData("- item", "\\- item")]
    [InlineData("-", "\\-")]
    [InlineData("---", "\\---")]
    [InlineData("-x", "-x")]
    [InlineData("+ item", "\\+ item")]
    [InlineData("* item", "\\* item")]
    [InlineData("> quote", "\\> quote")]
    [InlineData("===", "\\===")]
    [InlineData("= x", "= x")]
    [InlineData("1. text", "1\\. text")]
    [InlineData("12) text", "12\\) text")]
    [InlineData("3.", "3\\.")]
    [InlineData("1.5 is a number", "1.5 is a number")]
    [InlineData("2024", "2024")]
    [InlineData("a - b", "a - b")]
    public void MD_ESC_04_LineStartSyntaxIsEscaped(string text, string expected)
    {
        Assert.Equal(expected + "\n", Convert(PT(text)));
    }

    [Fact]
    public void MD_ESC_04_TextAfterAHardBreakStartsANewLine()
    {
        Assert.Equal("a\\\n\\# b\n", Convert(P(R("a"), Break, R("# b"))));
    }

    [Fact]
    public void MD_ESC_04_LeadingWhiteSpaceDoesNotHideLineStartSyntax()
    {
        Assert.Equal("\\- item\n", Convert(PT("   - item")));
    }

    [Fact]
    public void MD_ESC_04_LineStartMarkersInTheMiddleOfAParagraphAreLiteral()
    {
        Assert.Equal("x # y - z > w 1. v\n", Convert(PT("x # y - z > w 1. v")));
    }

    [Theory]
    [InlineData("<a href>", "\\<a href>")]
    [InlineData("</div>", "\\</div>")]
    [InlineData("<!-- c -->", "\\<!-- c -->")]
    [InlineData("<?php", "\\<?php")]
    [InlineData("a < b", "a < b")]
    [InlineData("1<2", "1<2")]
    public void MD_ESC_05_AngleBracketIsEscapedOnlyWhereATagCouldStart(string text, string expected)
    {
        Assert.Equal(expected + "\n", Convert(PT(text)));
    }

    [Theory]
    [InlineData("&amp;", "&amp;amp;")]
    [InlineData("&#123;", "&amp;#123;")]
    [InlineData("AT&T", "AT&T")]
    [InlineData("a & b", "a & b")]
    public void MD_ESC_05_AmpersandIsEscapedOnlyWhenItStartsAnEntity(string text, string expected)
    {
        Assert.Equal(expected + "\n", Convert(PT(text)));
    }

    [Fact]
    public void MD_ESC_05_ExclamationMarkAtTheEndOfARunBeforeStyledTextIsEscaped()
    {
        Assert.Equal("Wow\\!**x**\n", Convert(P(R("Wow!"), R("x", "<w:b/>"))));
        Assert.Equal("Wow!\n", Convert(PT("Wow!")));
    }

    [Fact]
    public void MD_ESC_05_PipeIsNotEscapedOutsideATableCell()
    {
        Assert.Equal("a | b\n", Convert(PT("a | b")));
    }

    [Fact]
    public void MD_ESC_06_FenceMarkersAtTheStartOfALineAreEscaped()
    {
        Assert.Equal("\\`\\`\\`\n", Convert(PT("```")));
        Assert.Equal("\\~\\~~\n", Convert(PT("~~~")));
    }
}
