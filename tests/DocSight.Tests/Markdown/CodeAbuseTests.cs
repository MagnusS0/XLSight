using System.Text;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;

namespace DocSight.Tests.Markdown;

// A code block of many mebibytes is streamed, so it costs no more memory than a small one (MD-BLK-12, MD-LIM-02).
public sealed class CodeAbuseTests
{
    private static string Line(int i) => "    line " + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of code { }";

    private static string Body(int bytes, bool oneParagraph)
    {
        var text = new StringBuilder();
        int i = 0;
        while (text.Length < bytes)
        {
            text.Append(oneParagraph ? R(Line(i)) + "<w:r><w:br/></w:r>" : CodeTests.C(Line(i)));
            i++;
        }

        return oneParagraph ? PWith(CodeTests.UseCode, text.ToString()) : text.ToString();
    }

    private static long Allocated(byte[] docx)
    {
        using var stream = new MemoryStream(docx);
        var sink = new DiscardingWriter();
        long before = GC.GetAllocatedBytesForCurrentThread();
        DocxMarkdown.Convert(stream, sink);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MD_LIM_02_CodeBlockOfTenMebibytesAllocatesLikeASmallBlock(bool oneParagraph)
    {
        byte[] big = Docx(Body(10 * 1024 * 1024, oneParagraph), CodeTests.s_styles);
        byte[] small = Docx(Body(2000, oneParagraph), CodeTests.s_styles);

        _ = Allocated(small);
        _ = Allocated(small);
        long smallBytes = Allocated(small);
        _ = Allocated(big);
        long bigBytes = Allocated(big);

        Assert.True(Math.Abs(bigBytes - smallBytes) < 4 * 1024 * 1024, $"small block: {smallBytes} bytes, 10 MiB block: {bigBytes} bytes");
    }

    [Fact]
    public void MD_BLK_12_StreamedBlockInANoteOfTenMebibytesIsWholeAndClosed()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", Body(10 * 1024 * 1024, oneParagraph: false))), styles: CodeTests.s_styles);
        using var stream = new MemoryStream(docx);

        string markdown = DocxMarkdown.ConvertToString(stream);

        Assert.True(markdown.Length > 2 * 1024 * 1024);
        Assert.StartsWith("a[^1]\n\n[^1]: ```\n        line 0 of code { }\n", markdown, StringComparison.Ordinal);
        Assert.EndsWith("\n    ```\n", markdown, StringComparison.Ordinal);
    }
}
