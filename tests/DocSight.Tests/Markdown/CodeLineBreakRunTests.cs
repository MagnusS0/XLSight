using System.Text;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

// A run of line breaks in a streamed code block waits until text follows. The wait costs no memory in proportion to the run (MD-BLK-12, MD-LIM-02).
public sealed class CodeLineBreakRunTests
{
    private static byte[] DocxWithBreakRun(int breaks)
    {
        var body = new StringBuilder();
        body.Append(CodeTests.C(new string('x', 80 * 1024)));
        body.Append(PWith(CodeTests.UseCode, R("a"), string.Concat(Enumerable.Repeat("<w:r><w:br/></w:r>", breaks)), R("end")));
        return Docx(body.ToString(), CodeTests.s_styles);
    }

    // Keeps nothing, and records the largest buffer that the converter asked for in one write.
    private sealed class LargestWriteWriter : System.Buffers.IBufferWriter<byte>
    {
        private byte[] _buffer = new byte[4096];

        public int LargestRequest { get; private set; }

        public long BytesWritten { get; private set; }

        public void Advance(int count) => BytesWritten += count;

        public Memory<byte> GetMemory(int sizeHint = 0) => GetBuffer(sizeHint);

        public Span<byte> GetSpan(int sizeHint = 0) => GetBuffer(sizeHint);

        private byte[] GetBuffer(int sizeHint)
        {
            LargestRequest = Math.Max(LargestRequest, sizeHint);
            if (_buffer.Length < sizeHint)
            {
                _buffer = new byte[sizeHint];
            }

            return _buffer;
        }
    }

    [Fact]
    public void MD_LIM_02_DeferredLineBreaksOfAStreamedCodeBlockAreWrittenInBoundedUnits()
    {
        var output = new LargestWriteWriter();
        using var stream = new MemoryStream(DocxWithBreakRun(2_000_000));

        DocxMarkdown.Convert(stream, output);

        Assert.True(output.BytesWritten > 2_000_000);
        Assert.True(output.LargestRequest < 256 * 1024, $"largest single write: {output.LargestRequest} bytes");
    }

    [Fact]
    public void MD_DOC_06_DeferredLineBreaksOfAStreamedCodeBlockStopAtTheOutputLimit()
    {
        var output = new LargestWriteWriter();
        using var stream = new MemoryStream(DocxWithBreakRun(2_000_000));

        DocxMarkdownResult result = DocxMarkdown.Convert(stream, output, new DocxMarkdownOptions { MaxOutputBytes = 100_000 });

        Assert.True(result.IsTruncated);
        Assert.True(output.BytesWritten <= 100_000);
    }
}
