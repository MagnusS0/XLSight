using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

// The block ordinals are 0 to BlockCount - 1 (MD-ORD-01), so the block count and the Markdown show them.
public sealed class BlockOrdinalTests
{
    private static readonly string s_styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

    private static (string Markdown, int BlockCount) Run(string body, DocxLimits? limits = null, long? maxOutputBytes = null) =>
        Counted(Docx(body, s_styles), limits, maxOutputBytes);

    [Fact]
    public void MD_ORD_01_EachBlockInDocumentOrderCountsOnce()
    {
        (string markdown, int blocks) = Run(PT("a") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("b")) + PT("c"));

        Assert.Equal("a\n\n# b\n\nc\n", markdown);
        Assert.Equal(3, blocks);
    }

    [Fact]
    public void MD_ORD_02_BlocksThatProduceNoOutputDoNotCount()
    {
        (string markdown, int blocks) = Run("<w:p/>" + PT("a") + P(R("  ")) + PT("b"));

        Assert.Equal("a\n\nb\n", markdown);
        Assert.Equal(2, blocks);
    }

    [Fact]
    public void MD_ORD_02_TableIsOneBlock()
    {
        string table = "<w:tbl><w:tr><w:tc>" + PT("a") + "</w:tc><w:tc>" + PT("b") + "</w:tc></w:tr><w:tr><w:tc>" + PT("c") + "</w:tc></w:tr></w:tbl>";

        (string markdown, int blocks) = Run(PT("before") + table + PT("after"));

        Assert.Equal("before\n\n|  |  |\n| --- | --- |\n| a | b |\n| c |  |\n\nafter\n", markdown);
        Assert.Equal(3, blocks);
    }

    [Fact]
    public void MD_ORD_02_NestedTableCountsInsideItsOuterTable()
    {
        string inner = "<w:tbl><w:tr><w:tc>" + PT("inner") + "</w:tc></w:tr></w:tbl>";
        string outer = "<w:tbl><w:tr><w:tc>" + PT("outer") + inner + "</w:tc></w:tr></w:tbl>";

        (_, int blocks) = Run(outer + PT("after"));

        Assert.Equal(2, blocks);
    }

    [Fact]
    public void MD_ORD_03_OrdinalsDoNotDependOnTheParagraphBufferSize()
    {
        string body = PT("short") + PT(string.Join(' ', Enumerable.Repeat("word", 100))) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("head")) + PT("end");

        (_, int normal) = Run(body);
        (_, int small) = Run(body, new DocxLimits { ParagraphBufferBytes = 64 });

        Assert.Equal(4, normal);
        Assert.Equal(4, small);
    }

    [Fact]
    public void MD_ORD_03_OrdinalsDoNotDependOnTheInputChunkSize()
    {
        string body = PT("a") + PT("b") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("c"));

        Assert.Equal(Run(body), Run(body, new DocxLimits { LexerReadSize = 1 }));
    }

    [Fact]
    public void MD_ORD_03_BlocksWrittenBeforeATruncationKeepTheirOrdinals()
    {
        string body = PT("first block") + PT("second block") + PT(new string('z', 100));
        (_, int all) = Run(body);

        (string markdown, int cut) = Run(body, maxOutputBytes: 80);

        Assert.StartsWith("first block\n\nsecond block\n", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("zzz", markdown, StringComparison.Ordinal);
        Assert.Equal(2, cut);
        Assert.Equal(3, all);
    }
}
