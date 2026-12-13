using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.Markdown.TruncationTests;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NumberingXml;

namespace DocSight.Tests.Markdown;

// MD-DOC-06 for lists: a cut leaves valid Markdown that ends at a flush unit, and a list item is a unit of its own.
public sealed class ListTruncationTests
{
    private static readonly string s_numbering = NumberingXml.Part(
        NumberingXml.Abstract(0, NumberingXml.Levels("bullet"))
        + NumberingXml.Abstract(1, NumberingXml.Level(0) + NumberingXml.Level(1, "lowerRoman", "%2)") + NumberingXml.Level(2, text: "%1.%2.%3"))
        + NumberingXml.Num(1, 0)
        + NumberingXml.Num(2, 1)
        + NumberingXml.Num(3, 1));

    private static string Item(int numId, int level, string text) => PWith(NumberingXml.NumPr(numId, level), R(text));

    // Nested items, adjacent lists, a hard break inside an item, an empty item, escaped text, and the blocks that end a list.
    private static string Body() =>
        PT("Intro paragraph")
        + Item(2, 0, "First") + Item(2, 1, "Roman child") + Item(2, 2, "Composite grandchild café ☃") + Item(2, 0, "Second")
        + PWith(NumberingXml.NumPr(2, 0), R("Broken"), "<w:r><w:br/></w:r>", R("line two"))
        + PWith(NumberingXml.NumPr(2, 0))
        + Item(3, 0, "Other list") + Item(1, 0, "- looks like a bullet") + Item(1, 1, "child")
        + PT("Middle paragraph")
        + Item(2, 0, "Resumes the count")
        + PWith("<w:pStyle w:val=\"Heading1\"/>", R("A heading"))
        + Item(1, 0, "Last item");

    private static byte[] Document() =>
        Docx(Body(), StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")), numbering: s_numbering);

    // The cut ends a line, and it is not inside the lines of an item that a hard break continues.
    private static void AssertEndsAtAnItem(string full, string content, long limit)
    {
        Assert.StartsWith(content, full, StringComparison.Ordinal);
        Assert.True(content.Length == full.TrimEnd('\n').Length || full[content.Length] == '\n', $"limit {limit}: the cut is inside a line");
        Assert.False(content.EndsWith('\\'), $"limit {limit}: the cut leaves a hard break without its next line");
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsAListAtAnItemAndKeepsTheOutputValid()
    {
        byte[] docx = Document();
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);
        Assert.Contains("   - i) Roman child\n", full, StringComparison.Ordinal);

        for (long limit = 0; limit <= full.Length + 80; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);
            Assert.True(bytes.Length <= limit, $"limit {limit}: wrote {bytes.Length} bytes");
            string text = StrictUtf8.GetString(bytes);
            if (!result.IsTruncated)
            {
                Assert.Equal(full, text);
                continue;
            }

            if (bytes.Length == 0)
            {
                continue;
            }

            string notice = Notice(limit);
            Assert.EndsWith(notice, text, StringComparison.Ordinal);
            string prefix = text[..^notice.Length];
            if (prefix.Length > 0)
            {
                Assert.EndsWith("\n\n", prefix, StringComparison.Ordinal);
                AssertEndsAtAnItem(full, prefix[..^2], limit);
            }
        }
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsAListWithATinyParagraphBufferAtAUnitAndKeepsTheOutputValid()
    {
        byte[] docx = Docx(
            Item(2, 0, string.Join(' ', Enumerable.Repeat("piece of a long item", 12))) + Item(2, 1, "child") + Item(2, 0, "last"),
            numbering: s_numbering);
        var limits = new DocxLimits { ParagraphBufferBytes = 48 };
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue, limits).Bytes);

        for (long limit = 0; limit <= full.Length + 80; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit, limits);
            Assert.True(bytes.Length <= limit, $"limit {limit}: wrote {bytes.Length} bytes");
            string text = StrictUtf8.GetString(bytes);
            if (!result.IsTruncated)
            {
                Assert.Equal(full, text);
                continue;
            }

            string notice = Notice(limit);
            if (bytes.Length > 0)
            {
                Assert.EndsWith(notice, text, StringComparison.Ordinal);
                string prefix = text[..^notice.Length];
                Assert.True(prefix.Length == 0 || prefix.EndsWith("\n\n", StringComparison.Ordinal), $"limit {limit}: no blank line before the notice");
                Assert.StartsWith(prefix.TrimEnd('\n'), full, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void MD_DOC_06_CutInTheMiddleOfAListEndsWithABlankLineAndTheNotice()
    {
        const long limit = 120;
        byte[] docx = Docx(Item(2, 0, "one") + Item(2, 1, "two") + Item(2, 0, new string('x', 300)), numbering: s_numbering);

        string text = Encoding.UTF8.GetString(Run(docx, limit).Bytes);

        Assert.Equal("1. one\n   - i) two\n\n" + Notice(limit), text);
    }

    [Fact]
    public void MD_ORD_03_BlockCountOfATruncatedListCountsTheItemsThatWereWritten()
    {
        const long limit = 150;
        byte[] docx = Docx(Item(2, 0, "one") + Item(2, 1, "two") + Item(2, 0, "three") + Item(2, 0, new string('y', 300)), numbering: s_numbering);

        (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);

        Assert.True(result.IsTruncated);
        Assert.Equal(3, result.BlockCount);
        Assert.StartsWith("1. one\n   - i) two\n2. three\n\n", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    private static readonly DocxLimits s_smallParagraphBuffer = new() { ParagraphBufferBytes = 1024, ParagraphBufferItems = 64 };

    private static string LeadingFiller(bool breaks) =>
        breaks ? string.Concat(Enumerable.Repeat("<w:r><w:br/></w:r>", 200)) : R(new string(' ', 3000));

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void NumberedParagraphThatOverflowsBeforeItsTextIsOneItem(bool code, bool breaks)
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string body = PWith((code ? CodeTests.UseCode : "") + NumPr(1, 0), LeadingFiller(breaks), R("x"));
        byte[] docx = Docx(body, styles: CodeTests.s_styles, numbering: numbering);

        Assert.Equal("1. x\n", ConvertStrict(docx, s_smallParagraphBuffer));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OverflowBeforeTextDoesNotNumberAnchorBeforeBox(bool breaks)
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string box = StoryHarness.Box(PWith(NumPr(1, 0), R("inside")));
        string body = PWith(NumPr(1, 0), LeadingFiller(breaks), box, R("tail"));
        byte[] docx = Docx(body, numbering: numbering);

        Assert.Equal("1. inside\n\n2) tail\n", ConvertStrict(docx, s_smallParagraphBuffer));
    }

    // The held text of a paragraph with a deleted mark is shown content of the numbered paragraph that it joins, so the first piece is the item.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void NumberedParagraphThatJoinsHeldTextAndOverflowsKeepsItsMarker(bool code, bool breaks)
    {
        const string deletedMark = "<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>";
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string body = PWith(deletedMark, R("held")) + PWith((code ? CodeTests.UseCode : "") + NumPr(1, 0), LeadingFiller(breaks), R("x"));
        byte[] docx = Docx(body, styles: CodeTests.s_styles, numbering: numbering);

        Assert.StartsWith("1. held", ConvertStrict(docx, s_smallParagraphBuffer), StringComparison.Ordinal);
    }
}
