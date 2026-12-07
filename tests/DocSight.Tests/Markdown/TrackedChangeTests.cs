using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed partial class TrackedChangeTests
{
    private const string DeletedMark = "<w:rPr><w:del w:id=\"1\" w:author=\"a\" w:date=\"2026-01-01T00:00:00Z\"/></w:rPr>";
    private static readonly string s_styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WordPattern();

    private static string Gone(string text) => $"<w:del w:id=\"2\" w:author=\"a\"><w:r><w:delText xml:space=\"preserve\">{text}</w:delText></w:r></w:del>";

    [Fact]
    public void MD_SPC_04_InsertedAndMovedToTextIsKept()
    {
        string body = P(R("a "), "<w:ins w:id=\"1\" w:author=\"a\">" + R("inserted ") + "</w:ins>", "<w:moveTo w:id=\"2\" w:author=\"a\">" + R("moved") + "</w:moveTo>");

        Assert.Equal("a inserted moved\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_04_DeletedAndMovedFromTextIsDropped()
    {
        string moved = "<w:moveFrom w:id=\"3\" w:author=\"a\">" + R("moved away") + "</w:moveFrom>";

        Assert.Equal("a b\n", Convert(P(R("a "), Gone("deleted"), moved, R("b"))));
    }

    [Fact]
    public void MD_SPC_04_DeletedTextWithRunsOfItsOwnDoesNotLeakThroughDelText()
    {
        string del = "<w:del w:id=\"2\" w:author=\"a\"><w:r><w:t>still deleted</w:t></w:r><w:r><w:delText>gone</w:delText></w:r></w:del>";

        Assert.Equal("a\n", Convert(P(R("a"), del)));
    }

    [Fact]
    public void MD_SPC_04_PropertyChangeHistoryIsIgnored()
    {
        string run = "<w:r><w:rPr><w:b/><w:rPrChange w:id=\"1\" w:author=\"a\"><w:rPr><w:i/></w:rPr></w:rPrChange></w:rPr><w:t>text</w:t></w:r>";
        string paragraph = "<w:p><w:pPr><w:pPrChange w:id=\"2\" w:author=\"a\"><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr></w:pPrChange></w:pPr>" + run + "</w:p>";

        Assert.Equal("**text**\n", Convert(paragraph, s_styles));
    }

    [Fact]
    public void MD_SPC_04_DeletedParagraphMarkMergesTheParagraphWithTheNextOne()
    {
        string body = PWith(DeletedMark, R("first ")) + PT("second");

        Assert.Equal("first second\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_04_MergedParagraphTakesThePropertiesOfTheLaterParagraph()
    {
        string body = PWith(DeletedMark, R("Lead ")) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title"));

        Assert.Equal("# Lead Title\n", Convert(body, s_styles));
    }

    [Fact]
    public void MD_SPC_04_MergedParagraphDoesNotTakeThePropertiesOfTheEarlierParagraph()
    {
        string body = PWith("<w:pStyle w:val=\"Heading1\"/>" + DeletedMark, R("Lead ")) + PT("plain");

        Assert.Equal("Lead plain\n", Convert(body, s_styles));
    }

    [Fact]
    public void MD_SPC_04_ChainOfDeletedMarksMergesIntoTheLastParagraphOfTheChain()
    {
        string body = PWith(DeletedMark, R("a ")) + PWith(DeletedMark, R("b ")) + PWith(DeletedMark, R("c ")) + PT("d") + PT("separate");

        Assert.Equal("a b c d\n\nseparate\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_04_ParagraphWithADeletedMarkAtTheEndOfTheBodyIsAnOrdinaryParagraph()
    {
        Assert.Equal("one\n\ntwo\n", Convert(PT("one") + PWith(DeletedMark, R("two"))));
    }

    [Fact]
    public void MD_SPC_04_ParagraphWithADeletedMarkBeforeATableIsAnOrdinaryParagraph()
    {
        string body = PWith(DeletedMark, R("before")) + "<w:tbl><w:tr><w:tc>" + PT("cell") + "</w:tc></w:tr></w:tbl>" + PT("after");

        Assert.Equal("before\n\ncell\n\nafter\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_04_ParagraphWithADeletedMarkLastInACellDoesNotMergeWithTheNextCell()
    {
        string body = "<w:tbl><w:tr><w:tc>" + PWith(DeletedMark, R("cell a")) + "</w:tc><w:tc>" + PT("cell b") + "</w:tc></w:tr></w:tbl>";

        Assert.Equal("|  |  |\n| --- | --- |\n| cell a | cell b |\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_04_MovedFromAndInsertedMarksDoNotMerge()
    {
        string body = PWith("<w:rPr><w:ins w:id=\"1\" w:author=\"a\"/></w:rPr>", R("one")) + PT("two");

        Assert.Equal("one\n\ntwo\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_04_EmptyParagraphWithADeletedMarkAddsNothingToTheMergedParagraph()
    {
        Assert.Equal("text\n", Convert("<w:p><w:pPr>" + DeletedMark + "</w:pPr></w:p>" + PT("text")));
    }

    [Fact]
    public void MD_SPC_04_ChainThatFillsTheParagraphBufferIsWrittenAsSeparateBlocksWithTheLatestProperties()
    {
        var small = new DocxLimits { ParagraphBufferBytes = 64 };
        string[] words = [.. Enumerable.Range(0, 60).Select(static i => "word" + i.ToString(CultureInfo.InvariantCulture))];
        string body = string.Concat(words.Take(59).Select(static w => PWith(DeletedMark, R(w + " ")))) + PWith("<w:pStyle w:val=\"Heading1\"/>", R(words[59]));

        string markdown = Convert(Docx(body, s_styles), Options(small));

        string[] found = [.. WordPattern().Matches(markdown).Select(static m => m.Value)];
        Assert.Equal(words, found);
        Assert.Contains("\n\n", markdown, StringComparison.Ordinal);
        Assert.StartsWith("word0 ", markdown, StringComparison.Ordinal);
        Assert.Contains("# ", markdown[(markdown.LastIndexOf("\n\n", StringComparison.Ordinal) + 2)..], StringComparison.Ordinal);
    }

    [Fact]
    public void MD_ORD_03_ChainThatFillsTheParagraphBufferCountsEachPartAsABlock()
    {
        var small = new DocxLimits { ParagraphBufferBytes = 64 };
        string body = string.Concat(Enumerable.Range(0, 40).Select(static i => PWith(DeletedMark, R("word" + i.ToString(CultureInfo.InvariantCulture) + " ")))) + PT("end");
        var log = new BlockLog();

        string markdown = Convert(Docx(body), Options(small, observer: log));

        int blocks = markdown.Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Length;
        Assert.True(blocks > 1);
        Assert.Equal(blocks, log.Blocks.Count);
        Assert.Equal(Enumerable.Range(0, blocks), log.Blocks.Select(static b => b.Ordinal));
    }

    [Fact]
    public void MD_SPC_04_MergedParagraphIsReportedAsOneParagraphLessInTheSidecar()
    {
        (string markdown, string[] sidecar) = ConvertWithDeviations(PWith(DeletedMark, R("first ")) + PT("second"));

        Assert.Equal("first second\n", markdown);
        string line = Assert.Single(sidecar);
        Assert.Contains("\"MD-SPC-04\"", line, StringComparison.Ordinal);
        Assert.Contains("\"feature\":\"paragraphs\"", line, StringComparison.Ordinal);
        Assert.Contains("\"delta\":-1", line, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_SPC_04_MergingAHeadingIntoAParagraphIsReportedWithBothBlockKinds()
    {
        (_, string[] sidecar) = ConvertWithDeviations(PWith("<w:pStyle w:val=\"Heading1\"/>" + DeletedMark, R("Head ")) + PT("body"), s_styles);

        Assert.Contains(sidecar, static line => line.Contains("\"feature\":\"h1\"", StringComparison.Ordinal) && line.Contains("\"delta\":-1", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_SPC_04_TableRowWithADeletedTrackedRowWritesNoRow()
    {
        string deleted = "<w:tr><w:trPr><w:del w:id=\"1\" w:author=\"a\"/></w:trPr><w:tc>" + PT("removed row") + "</w:tc></w:tr>";
        string kept = "<w:tr><w:tc>" + PT("kept row") + "</w:tc></w:tr>";

        Assert.Equal("|  |\n| --- |\n| kept row |\n", Convert("<w:tbl>" + deleted + kept + "</w:tbl>"));
    }

    [Fact]
    public void MD_SPC_04_DeletedRowOfANestedTableDoesNotHideTheRowsOfTheOuterTable()
    {
        string inner = "<w:tbl><w:tr><w:trPr><w:del w:id=\"1\" w:author=\"a\"/></w:trPr><w:tc>" + PT("inner gone") + "</w:tc></w:tr></w:tbl>";
        string outer = "<w:tbl><w:tr><w:tc>" + PT("outer one") + inner + PT("outer two") + "</w:tc></w:tr></w:tbl>";

        Assert.Equal("outer one\n\nouter two\n", Convert(outer));
    }

    [Fact]
    public void MD_DOC_06_FlushUnitCutNeverSplitsAMergedChain()
    {
        string body = PWith(DeletedMark, R("alpha ")) + PT("beta") + PT(new string('x', 200));
        long limit = Encoding.UTF8.GetByteCount("alpha beta\n") + 80;

        string markdown = Convert(Docx(body), Options(maxOutputBytes: limit));

        Assert.StartsWith("alpha beta\n\n> **[DocSight", markdown, StringComparison.Ordinal);
    }
}
