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

    // The body, whether the document has a Heading1 style, and the Markdown.
    public static TheoryData<string, bool, string> ChangeCases => new()
    {
        // Inserted and moved-to text is kept.
        {
            P(R("a "), "<w:ins w:id=\"1\" w:author=\"a\">" + R("inserted ") + "</w:ins>", "<w:moveTo w:id=\"2\" w:author=\"a\">" + R("moved") + "</w:moveTo>"),
            false,
            "a inserted moved\n"
        },
        // Deleted and moved-from text is dropped.
        { P(R("a "), Gone("deleted"), "<w:moveFrom w:id=\"3\" w:author=\"a\">" + R("moved away") + "</w:moveFrom>", R("b")), false, "a b\n" },
        // Deleted text with runs of its own does not leak through delText.
        { P(R("a"), "<w:del w:id=\"2\" w:author=\"a\"><w:r><w:t>still deleted</w:t></w:r><w:r><w:delText>gone</w:delText></w:r></w:del>"), false, "a\n" },
        // Property change history is ignored.
        {
            "<w:p><w:pPr><w:pPrChange w:id=\"2\" w:author=\"a\"><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr></w:pPrChange></w:pPr>"
                + "<w:r><w:rPr><w:b/><w:rPrChange w:id=\"1\" w:author=\"a\"><w:rPr><w:i/></w:rPr></w:rPrChange></w:rPr><w:t>text</w:t></w:r></w:p>",
            true,
            "**text**\n"
        },
        // A deleted paragraph mark merges the paragraph with the next one.
        { PWith(DeletedMark, R("first ")) + PT("second"), false, "first second\n" },
        // The merged paragraph takes the properties of the later paragraph.
        { PWith(DeletedMark, R("Lead ")) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title")), true, "# Lead Title\n" },
        // The merged paragraph does not take the properties of the earlier paragraph.
        { PWith("<w:pStyle w:val=\"Heading1\"/>" + DeletedMark, R("Lead ")) + PT("plain"), true, "Lead plain\n" },
        // A chain of deleted marks merges into the last paragraph of the chain.
        { PWith(DeletedMark, R("a ")) + PWith(DeletedMark, R("b ")) + PWith(DeletedMark, R("c ")) + PT("d") + PT("separate"), false, "a b c d\n\nseparate\n" },
        // A paragraph with a deleted mark at the end of the body is an ordinary paragraph.
        { PT("one") + PWith(DeletedMark, R("two")), false, "one\n\ntwo\n" },
        // A paragraph with a deleted mark before a table is an ordinary paragraph.
        { PWith(DeletedMark, R("before")) + "<w:tbl><w:tr><w:tc>" + PT("cell") + "</w:tc></w:tr></w:tbl>" + PT("after"), false, "before\n\ncell\n\nafter\n" },
        // A paragraph with a deleted mark last in a cell does not merge with the next cell.
        {
            "<w:tbl><w:tr><w:tc>" + PWith(DeletedMark, R("cell a")) + "</w:tc><w:tc>" + PT("cell b") + "</w:tc></w:tr></w:tbl>",
            false,
            "|  |  |\n| --- | --- |\n| cell a | cell b |\n"
        },
        // Moved-from and inserted marks do not merge.
        { PWith("<w:rPr><w:ins w:id=\"1\" w:author=\"a\"/></w:rPr>", R("one")) + PT("two"), false, "one\n\ntwo\n" },
        // An empty paragraph with a deleted mark adds nothing to the merged paragraph.
        { "<w:p><w:pPr>" + DeletedMark + "</w:pPr></w:p>" + PT("text"), false, "text\n" },
        // A table row with a deleted tracked row writes no row.
        {
            "<w:tbl><w:tr><w:trPr><w:del w:id=\"1\" w:author=\"a\"/></w:trPr><w:tc>" + PT("removed row") + "</w:tc></w:tr><w:tr><w:tc>" + PT("kept row") + "</w:tc></w:tr></w:tbl>",
            false,
            "|  |\n| --- |\n| kept row |\n"
        },
        // A deleted row of a nested table does not hide the rows of the outer table.
        {
            "<w:tbl><w:tr><w:tc>" + PT("outer one")
                + "<w:tbl><w:tr><w:trPr><w:del w:id=\"1\" w:author=\"a\"/></w:trPr><w:tc>" + PT("inner gone") + "</w:tc></w:tr></w:tbl>"
                + PT("outer two") + "</w:tc></w:tr></w:tbl>",
            false,
            "outer one\n\nouter two\n"
        },
    };

    [Theory]
    [MemberData(nameof(ChangeCases))]
    public void MD_SPC_04_TrackedChangeShowsTheDocumentAsIfAllChangesWereAccepted(string body, bool withHeadingStyle, string expected)
    {
        Assert.Equal(expected, Convert(body, withHeadingStyle ? s_styles : null));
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
    public void MD_DOC_06_FlushUnitCutNeverSplitsAMergedChain()
    {
        string body = PWith(DeletedMark, R("alpha ")) + PT("beta") + PT(new string('x', 200));
        long limit = Encoding.UTF8.GetByteCount("alpha beta\n") + 80;

        string markdown = Convert(Docx(body), Options(maxOutputBytes: limit));

        Assert.StartsWith("alpha beta\n\n> **[DocSight", markdown, StringComparison.Ordinal);
    }
}
