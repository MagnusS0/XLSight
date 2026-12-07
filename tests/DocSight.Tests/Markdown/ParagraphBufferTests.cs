using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DocSight.Internal.Package;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed partial class ParagraphBufferTests
{
    private static readonly DocxLimits s_small = new() { ParagraphBufferBytes = 64 };
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"\*\*", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Markers();

    private static string[] Words(string markdown) => [.. WordPattern().Matches(markdown).Select(static m => m.Value)];

    private static string ConvertSmall(string body) => Convert(Docx(body), Options(s_small));

    [Fact]
    public void MD_LIM_02_LongParagraphIsWrittenInPiecesWithoutBlankLines()
    {
        string text = string.Join(' ', Enumerable.Range(0, 60).Select(static i => "word" + i.ToString(CultureInfo.InvariantCulture)));

        string markdown = ConvertSmall(PT(text));

        Assert.Equal(text + "\n", markdown);
    }

    [Fact]
    public void MD_LIM_02_PiecesOfSeveralRunsEndAtRunBoundaries()
    {
        string[] runs = [.. Enumerable.Range(0, 40).Select(static i => "run" + i.ToString(CultureInfo.InvariantCulture) + " ")];

        string markdown = ConvertSmall(P([.. runs.Select(static r => R(r))]));

        Assert.Equal(string.Concat(runs).TrimEnd() + "\n", markdown);
    }

    [Fact]
    public void MD_LIM_02_SingleLongRunEndsPiecesAtWhiteSpaceSoNoWordIsCut()
    {
        string text = string.Join(' ', Enumerable.Repeat("separate", 50));

        string markdown = ConvertSmall(P(R(text, "<w:b/>")));

        Assert.Equal(Enumerable.Repeat("separate", 50), Words(markdown));
        Assert.DoesNotContain("\n\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_02_RunWithoutWhiteSpaceIsCutAtACodePointBoundary()
    {
        string text = string.Concat(Enumerable.Repeat("é☃\U0001F600", 60));

        string markdown = ConvertSmall(PT(text));

        Assert.Equal(text + "\n", markdown);
        _ = s_strictUtf8.GetBytes(markdown);
    }

    [Fact]
    public void MD_LIM_02_EmphasisIsClosedAtTheEndOfEachPieceAndOpenedAgain()
    {
        string text = string.Join(' ', Enumerable.Repeat("alpha", 40));

        string markdown = ConvertSmall(P(R(text, "<w:b/>")));

        string line = markdown.TrimEnd('\n');
        Assert.StartsWith("**alpha", line, StringComparison.Ordinal);
        Assert.EndsWith("**", line, StringComparison.Ordinal);
        int markers = Markers().Count(line);
        Assert.True(markers > 2, "the run needs several pieces");
        Assert.Equal(0, markers % 2);
        Assert.Equal(40, Words(line).Length);
    }

    [Fact]
    public void MD_LIM_02_WhiteSpaceAtAPieceBoundaryBecomesOneSpaceAndNeverJoinsWords()
    {
        string markdown = ConvertSmall(P(R(new string('a', 40) + "   "), R(new string('b', 40) + "  "), R(new string('c', 40))));

        Assert.Equal(new string('a', 40) + " " + new string('b', 40) + " " + new string('c', 40) + "\n", markdown);
    }

    [Fact]
    public void MD_LIM_02_ParagraphWithBreaksAndStylesKeepsEveryWordInOrder()
    {
        string[] runs = [.. Enumerable.Range(0, 30).Select(static i => R("item" + i.ToString(CultureInfo.InvariantCulture) + " ", i % 3 == 0 ? "<w:i/>" : string.Empty))];
        string withBreaks = string.Concat(runs.SelectMany(static (r, i) => i % 7 == 6 ? new[] { r, "<w:r><w:br/></w:r>" } : [r]));

        string markdown = ConvertSmall(P(withBreaks));

        Assert.Equal(Enumerable.Range(0, 30).Select(static i => "item" + i.ToString(CultureInfo.InvariantCulture)), Words(markdown));
        Assert.DoesNotContain("\n\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_02_MoreRunsThanTheItemCapAreWrittenInPieces()
    {
        string[] runs = [.. Enumerable.Range(0, 5000).Select(static i => R("x", i % 2 == 0 ? "<w:b/>" : "<w:i/>"))];

        string markdown = Convert(Docx(P(runs)));

        Assert.Equal(5000, markdown.Count(static c => c == 'x'));
        Assert.DoesNotContain("\n\n", markdown, StringComparison.Ordinal);
        Assert.Equal('\n', markdown[^1]);
    }

    [Fact]
    public void MD_LIM_02_MoreBreaksThanTheItemCapAreWrittenInPieces()
    {
        string body = P(R("start"), string.Concat(Enumerable.Repeat("<w:r><w:br/></w:r>" + "<w:r><w:t>x</w:t></w:r>", 5000)));

        string markdown = Convert(Docx(body));

        Assert.Equal(5000, markdown.Count(static c => c == 'x'));
        Assert.DoesNotContain("\n\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_02_HeadingThatOverflowsStaysOnOneLine()
    {
        string styles = DocSight.Tests.TestSupport.StyleXml.StylesPart(DocSight.Tests.TestSupport.StyleXml.Style("Heading1", name: "heading 1"));
        string text = string.Join(' ', Enumerable.Repeat("title", 40));

        string markdown = Convert(Docx(PWith("<w:pStyle w:val=\"Heading1\"/>", R(text)), styles), Options(s_small));

        Assert.Equal("# " + text + "\n", markdown);
    }

    [Fact]
    public void MD_ESC_03_EscapingOfAPieceDoesNotDependOnTheBufferSize()
    {
        string text = string.Join(' ', Enumerable.Repeat("a*b_c d~e", 30));

        string small = ConvertSmall(PT(text));
        string normal = Convert(Docx(PT(text)));

        Assert.Equal(normal, small);
    }

    [Fact]
    public void MD_LIM_02_FixturesGiveTheSameWordsAtEveryBufferSize()
    {
        string body = PT("Intro paragraph with a few words.") + P(R("Mixed "), R("bold words here ", "<w:b/>"), R("and plain text that keeps going on and on.")) + PT(string.Join(' ', Enumerable.Repeat("long", 70)));

        string[] expected = Words(Convert(Docx(body)));

        foreach (int size in new[] { 16, 17, 33, 64, 100, 1000 })
        {
            Assert.Equal(expected, Words(Convert(Docx(body), Options(new DocxLimits { ParagraphBufferBytes = size }))));
        }
    }
}
