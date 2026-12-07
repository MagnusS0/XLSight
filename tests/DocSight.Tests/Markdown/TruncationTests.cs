using System.Buffers;
using System.Globalization;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class TruncationTests
{
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    internal static string Notice(long limit) => string.Create(CultureInfo.InvariantCulture, $"> **[DocSight: output truncated at {limit} bytes]**\n");

    private static byte[] Fixture(string? body = null) => Docx(
        body ?? PT("First block of text") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("A heading")) + P(R("line"), "<w:r><w:br/></w:r>", R("two ", "<w:b/>"), R("café ☃ \U0001F600"))
            + PT("Third block") + PT("Fourth block, a little longer than the rest of them"),
        StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")));

    internal static (byte[] Bytes, DocxMarkdownResult Result) Run(byte[] docx, long limit, DocxLimits? limits = null)
    {
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(docx);
        DocxMarkdownResult result = DocxMarkdown.Convert(stream, writer, Options(limits, limit));
        return (writer.WrittenSpan.ToArray(), result);
    }

    // Checks the contract of one limit against the unlimited output of the same document.
    internal static void AssertCutAtFlushUnit(string full, long limit, byte[] bytes, DocxMarkdownResult result)
    {
        Assert.True(bytes.Length <= limit, $"limit {limit}: wrote {bytes.Length} bytes");
        string text = s_strictUtf8.GetString(bytes);
        Assert.Equal(bytes.Length, result.BytesWritten);
        if (limit >= Encoding.UTF8.GetByteCount(full))
        {
            Assert.False(result.IsTruncated, $"limit {limit}: the document fits but was truncated");
        }

        if (!result.IsTruncated)
        {
            Assert.Equal(full, text);
            return;
        }

        string notice = Notice(limit);
        if (bytes.Length == 0)
        {
            Assert.True(limit < notice.Length, $"limit {limit}: nothing written although the notice fits");
            return;
        }

        Assert.EndsWith(notice, text, StringComparison.Ordinal);
        string prefix = text[..^notice.Length];
        if (prefix.Length > 0)
        {
            // The prefix is whole blocks of the full output, then a blank line before the notice.
            Assert.EndsWith("\n\n", prefix, StringComparison.Ordinal);
            string content = prefix[..^2];
            Assert.StartsWith(content, full, StringComparison.Ordinal);
            Assert.True(
                content.Length == full.TrimEnd('\n').Length || full[content.Length..].StartsWith("\n\n", StringComparison.Ordinal),
                $"limit {limit}: the cut is inside a block");
        }
    }

    [Fact]
    public void MD_DOC_06_EveryLimitGivesOutputThatEndsAtAFlushUnitAndNeverExceedsTheLimit()
    {
        byte[] docx = Fixture();
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);

        for (long limit = 0; limit <= full.Length + 80; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);
            AssertCutAtFlushUnit(full, limit, bytes, result);
        }
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsAWholeBlockWhenTextBoxesSplitTheirAnchorParagraphs()
    {
        string box = StoryHarness.Box(PT("boxed") + Tbl.Table(Tbl.Row("a", "b")));
        byte[] docx = Fixture(P(R("before "), box, R(" after")) + P(R("empty "), StoryHarness.Box("<w:p/>"), R("box")) + PT("last"));
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);

        for (long limit = 0; limit <= full.Length + 80; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);
            AssertCutAtFlushUnit(full, limit, bytes, result);
        }
    }

    [Fact]
    public void MD_DOC_06_LargerLimitsNeverWriteLessThanSmallerOnes()
    {
        byte[] docx = Fixture();
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);
        int previousBlocks = 0;

        for (long limit = 0; limit <= full.Length + 80; limit++)
        {
            int blocks = Run(docx, limit).Result.BlockCount;
            Assert.True(blocks >= previousBlocks, $"limit {limit} wrote fewer blocks than a smaller limit");
            previousBlocks = blocks;
        }
    }

    [Fact]
    public void MD_DOC_06_LimitZeroGivesAnEmptyOutputThatIsReportedAsTruncated()
    {
        (byte[] bytes, DocxMarkdownResult result) = Run(Fixture(), 0);

        Assert.Empty(bytes);
        Assert.True(result.IsTruncated);
        Assert.Equal(0, result.BlockCount);
    }

    [Fact]
    public void MD_DOC_06_NoticeAloneIsWrittenWhenNoBlockFitsButTheNoticeDoes()
    {
        long limit = Notice(60).Length;
        string text = Encoding.UTF8.GetString(Run(Fixture(), limit).Bytes);

        Assert.Equal(Notice(limit), text);
    }

    [Fact]
    public void MD_DOC_06_NoticeFollowsTheLastCompleteBlockAfterABlankLine()
    {
        const long limit = 90;
        string text = Encoding.UTF8.GetString(Run(Docx(PT("alpha") + PT("beta") + PT(new string('x', 200))), limit).Bytes);

        Assert.Equal("alpha\n\nbeta\n\n" + Notice(limit), text);
    }

    [Fact]
    public void MD_DOC_06_DocumentWhoseLengthEqualsTheLimitIsNotTruncated()
    {
        byte[] docx = Docx(PT("alpha") + PT("beta"));
        const string expected = "alpha\n\nbeta\n";

        (byte[] bytes, DocxMarkdownResult result) = Run(docx, expected.Length);

        Assert.False(result.IsTruncated);
        Assert.Equal(expected, Encoding.UTF8.GetString(bytes));
        Assert.Equal(2, result.BlockCount);
    }

    [Fact]
    public void MD_DOC_06_DocumentThatIsOneByteOverTheLimitIsTruncatedAtTheLastBlock()
    {
        byte[] docx = Docx(PT("alpha") + PT(new string('b', 80)));

        (byte[] bytes, DocxMarkdownResult result) = Run(docx, 6 + 1 + 80 + 1 - 1);

        Assert.True(result.IsTruncated);
        Assert.Equal(1, result.BlockCount);
        Assert.StartsWith("alpha\n\n> **[DocSight", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_DOC_06_EveryLimitFromTheDocumentLengthUpWritesTheWholeDocument()
    {
        byte[] docx = Fixture();
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);

        long length = Encoding.UTF8.GetByteCount(full);

        for (long limit = length; limit <= length + 40; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);
            Assert.False(result.IsTruncated, $"limit {limit}");
            Assert.Equal(full, Encoding.UTF8.GetString(bytes));
        }
    }

    [Fact]
    public void MD_DOC_06_ResultCountsTheBlocksWrittenBeforeTheCut()
    {
        (_, DocxMarkdownResult result) = Run(Docx(PT("alpha") + PT("beta") + PT(new string('g', 80))), 80);

        Assert.True(result.IsTruncated);
        Assert.Equal(2, result.BlockCount);
    }

    [Fact]
    public void MD_LIM_02_EveryLimitCutsAnOverflowedParagraphAtAPieceBoundaryWithValidUtf8()
    {
        string text = string.Join(' ', Enumerable.Range(0, 40).Select(static i => "wé☃\U0001F600" + i.ToString(CultureInfo.InvariantCulture)));
        byte[] docx = Docx(PT("intro") + P(R(text, "<w:b/>")) + PT("outro"));
        var small = new DocxLimits { ParagraphBufferBytes = 64 };
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue, small).Bytes);
        Assert.DoesNotContain("\n\n\n", full, StringComparison.Ordinal);

        for (long limit = 0; limit <= full.Length + 80; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit, small);
            Assert.True(bytes.Length <= limit);
            string output = s_strictUtf8.GetString(bytes);
            if (result.IsTruncated && bytes.Length > 0 && !string.Equals(output, Notice(limit), StringComparison.Ordinal))
            {
                Assert.EndsWith(Notice(limit), output, StringComparison.Ordinal);
                Assert.Contains("\n\n> **[DocSight", output, StringComparison.Ordinal);
            }
            else if (!result.IsTruncated)
            {
                Assert.Equal(full, output);
            }
        }
    }

    [Fact]
    public void MD_LIM_01_TruncatedOutputOfAnOverflowedParagraphIsAPrefixOfTheFullParagraphWithBalancedEmphasis()
    {
        string text = string.Join(' ', Enumerable.Repeat("word", 80));
        byte[] docx = Docx(P(R(text, "<w:i/>")));
        var small = new DocxLimits { ParagraphBufferBytes = 64 };

        (byte[] bytes, DocxMarkdownResult result) = Run(docx, 200, small);

        string output = Encoding.UTF8.GetString(bytes);
        string paragraph = output[..output.IndexOf("\n\n> **", StringComparison.Ordinal)];
        Assert.True(result.IsTruncated);
        Assert.StartsWith("*word", paragraph, StringComparison.Ordinal);
        Assert.EndsWith("*", paragraph, StringComparison.Ordinal);
    }
}
