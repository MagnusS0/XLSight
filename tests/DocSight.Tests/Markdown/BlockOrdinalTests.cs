using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class BlockOrdinalTests
{
    private static readonly string s_styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

    private static (string Markdown, BlockLog Log, DocxMarkdownResult Result) Run(string body, DocxMarkdownOptions? options = null)
    {
        var log = new BlockLog();
        using var stream = new MemoryStream(Docx(body, s_styles));
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        DocxMarkdownOptions effective = options is null
            ? Options(observer: log)
            : Options(options.Limits, options.MaxOutputBytes, log);
        DocxMarkdownResult result = DocxMarkdown.Convert(stream, buffer, effective);
        return (System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan), log, result);
    }

    [Fact]
    public void MD_ORD_01_FirstBlockHasOrdinalZeroAndOrdinalsCountUpInDocumentOrder()
    {
        (_, BlockLog log, DocxMarkdownResult result) = Run(PT("a") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("b")) + PT("c"));

        Assert.Equal(
            [(0, BlockKind.Paragraph), (1, BlockKind.Heading), (2, BlockKind.Paragraph)],
            log.Blocks.Select(static b => (b.Ordinal, b.Kind)));
        Assert.Equal(3, result.BlockCount);
    }

    [Fact]
    public void MD_ORD_01_ObserverReportsTheOffsetOfTheFirstByteOfEachBlock()
    {
        (string markdown, BlockLog log, _) = Run(PT("alpha") + PT("beta"));

        Assert.Equal("alpha\n\nbeta\n", markdown);
        Assert.Equal([0L, 7L], log.Blocks.Select(static b => b.Offset));
    }

    [Fact]
    public void MD_ORD_02_BlocksThatProduceNoOutputDoNotCount()
    {
        (_, BlockLog log, DocxMarkdownResult result) = Run("<w:p/>" + PT("a") + P(R("  ")) + PT("b"));

        Assert.Equal([0, 1], log.Blocks.Select(static b => b.Ordinal));
        Assert.Equal(2, result.BlockCount);
    }

    [Fact]
    public void MD_ORD_02_TableIsOneBlock()
    {
        string table = "<w:tbl><w:tr><w:tc>" + PT("a") + "</w:tc><w:tc>" + PT("b") + "</w:tc></w:tr><w:tr><w:tc>" + PT("c") + "</w:tc></w:tr></w:tbl>";

        (string markdown, BlockLog log, DocxMarkdownResult result) = Run(PT("before") + table + PT("after"));

        Assert.Equal("before\n\n|  |  |\n| --- | --- |\n| a | b |\n| c |  |\n\nafter\n", markdown);
        Assert.Equal(
            [(0, BlockKind.Paragraph), (1, BlockKind.Table), (2, BlockKind.Paragraph)],
            log.Blocks.Select(static b => (b.Ordinal, b.Kind)));
        Assert.Equal(3, result.BlockCount);
    }

    [Fact]
    public void MD_ORD_02_NestedTableCountsInsideItsOuterTable()
    {
        string inner = "<w:tbl><w:tr><w:tc>" + PT("inner") + "</w:tc></w:tr></w:tbl>";
        string outer = "<w:tbl><w:tr><w:tc>" + PT("outer") + inner + "</w:tc></w:tr></w:tbl>";

        (_, BlockLog log, _) = Run(outer + PT("after"));

        Assert.Equal([(0, BlockKind.Table), (1, BlockKind.Paragraph)], log.Blocks.Select(static b => (b.Ordinal, b.Kind)));
    }

    [Fact]
    public void MD_ORD_03_OrdinalsDoNotDependOnTheParagraphBufferSize()
    {
        string body = PT("short") + PT(string.Join(' ', Enumerable.Repeat("word", 100))) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("head")) + PT("end");

        (_, BlockLog normal, _) = Run(body);
        (_, BlockLog small, _) = Run(body, Options(new DocxLimits { ParagraphBufferBytes = 64 }));

        Assert.Equal(normal.Blocks.Select(static b => (b.Ordinal, b.Kind)), small.Blocks.Select(static b => (b.Ordinal, b.Kind)));
        Assert.Equal(4, small.Blocks.Count);
    }

    [Fact]
    public void MD_ORD_03_OrdinalsDoNotDependOnTheInputChunkSize()
    {
        string body = PT("a") + PT("b") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("c"));

        (_, BlockLog normal, _) = Run(body);
        (_, BlockLog chunked, _) = Run(body, Options(new DocxLimits { LexerReadSize = 1 }));

        Assert.Equal(normal.Blocks, chunked.Blocks);
    }

    [Fact]
    public void MD_ORD_03_BlocksWrittenBeforeATruncationKeepTheirOrdinals()
    {
        string body = PT("first block") + PT("second block") + PT(new string('z', 100));
        (_, BlockLog all, _) = Run(body);
        const long limit = 80;

        (_, BlockLog cut, DocxMarkdownResult result) = Run(body, Options(maxOutputBytes: limit));

        Assert.True(result.IsTruncated);
        Assert.Equal(cut.Blocks.Count, result.BlockCount);
        Assert.True(cut.Blocks.Count < all.Blocks.Count);
        Assert.Equal(all.Blocks.Take(cut.Blocks.Count), cut.Blocks);
    }
}
