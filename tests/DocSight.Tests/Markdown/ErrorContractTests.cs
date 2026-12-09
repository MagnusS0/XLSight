using System.Buffers;
using System.Text;
using DocSight.Internal.Package;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

// What a caller sees when a conversion fails: a typed error for the document, and the caller's own exceptions unchanged.
public sealed class ErrorContractTests
{
    // An input stream that throws a defect, not an I/O error, from one of its reads: the converter fails the way a defect in DocSight does.
    private sealed class FaultingStream(byte[] data, int failOnRead, Exception exception) : MemoryStream(data)
    {
        public int Reads { get; private set; }

        // The other read overloads of the stream end in this one.
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (++Reads == failOnRead)
            {
                throw exception;
            }

            return base.Read(buffer, offset, count);
        }
    }

    // The number of reads that a conversion of the document makes. The last one fails, after the package is open.
    private static int LastRead(byte[] docx)
    {
        using var counting = new FaultingStream(docx, failOnRead: -1, new InvalidOperationException());
        DocxMarkdown.Convert(counting, new ArrayBufferWriter<byte>());
        return counting.Reads;
    }

    private static async Task<int> LastReadAsync(byte[] docx)
    {
        using var counting = new FaultingStream(docx, failOnRead: -1, new InvalidOperationException());
        await DocxMarkdown.ConvertAsync(counting, new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        return counting.Reads;
    }

    private sealed class ThrowingWriter(Exception exception) : IBufferWriter<byte>
    {
        public void Advance(int count) => throw exception;

        public Memory<byte> GetMemory(int sizeHint = 0) => new byte[Math.Max(sizeHint, 64)];

        public Span<byte> GetSpan(int sizeHint = 0) => new byte[Math.Max(sizeHint, 64)];
    }

    // More nested content controls than the depth limit allows: reading fails after the paragraphs before it.
    private static string TooDeep => string.Concat(Enumerable.Repeat("<w:sdt><w:sdtContent>", 130)) + PT("deep") + string.Concat(Enumerable.Repeat("</w:sdtContent></w:sdt>", 130));

    private static string Paragraphs(int count) => string.Concat(Enumerable.Range(0, count).Select(static i => PT("paragraph number " + i.ToString(System.Globalization.CultureInfo.InvariantCulture))));

    [Fact]
    public void Convert_DefectInTheConverterIsWrappedAsInternalErrorWithTheOriginalAsInnerException()
    {
        var defect = new KeyNotFoundException("simulated");
        byte[] docx = Docx(PT("a") + PT("b"));
        using var input = new FaultingStream(docx, LastRead(docx), defect);

        DocSightException ex = Assert.Throws<DocSightException>(() => DocxMarkdown.Convert(input, new ArrayBufferWriter<byte>()));

        Assert.Equal(DocSightErrorKind.InternalError, ex.Kind);
        Assert.Same(defect, ex.InnerException);
    }

    [Fact]
    public async Task ConvertAsync_DefectInTheConverterIsWrappedAsInternalError()
    {
        byte[] docx = Docx(PT("a"));
        using var input = new FaultingStream(docx, await LastReadAsync(docx), new InvalidOperationException("simulated"));

        DocSightException ex = await Assert.ThrowsAsync<DocSightException>(async () => await DocxMarkdown.ConvertAsync(input, new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(DocSightErrorKind.InternalError, ex.Kind);
    }

    [Fact]
    public void Convert_ExceptionOfTheCallersWriterKeepsItsType()
    {
        var failure = new InvalidOperationException("the writer is broken");
        using var input = new MemoryStream(Docx(PT("a")));

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => DocxMarkdown.Convert(input, new ThrowingWriter(failure)));

        Assert.Same(failure, ex);
    }

    [Fact]
    public void Convert_IoErrorOnTheCallersWriterKeepsItsType()
    {
        using var input = new MemoryStream(Docx(PT("a")));

        Assert.Throws<IOException>(() => DocxMarkdown.Convert(input, new ThrowingWriter(new IOException("disk full"))));
    }

    [Fact]
    public void Convert_StreamOverloadKeepsTheCompletedOutputWhenALimitErrorEndsTheConversion()
    {
        byte[] docx = Docx(Paragraphs(400) + TooDeep);
        var options = new DocxMarkdownOptions();

        var toWriter = new ArrayBufferWriter<byte>();
        DocSightException first = Assert.Throws<DocSightException>(() => DocxMarkdown.Convert(new MemoryStream(docx), toWriter, options));
        using var toStream = new MemoryStream();
        DocSightException second = Assert.Throws<DocSightException>(() => DocxMarkdown.Convert(new MemoryStream(docx), toStream, options));

        Assert.Equal(DocSightErrorKind.LimitExceeded, first.Kind);
        Assert.Equal(DocSightErrorKind.LimitExceeded, second.Kind);
        string kept = Encoding.UTF8.GetString(toStream.ToArray());
        Assert.NotEmpty(kept);
        Assert.Equal(Encoding.UTF8.GetString(toWriter.WrittenSpan), kept);
        Assert.EndsWith("\n", kept, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_PathToStreamOverloadKeepsTheCompletedOutputWhenALimitErrorEndsTheConversion()
    {
        byte[] docx = Docx(Paragraphs(400) + TooDeep);
        string path = Path.Combine(Path.GetTempPath(), "docsight-error-" + Guid.NewGuid().ToString("N") + ".docx");
        File.WriteAllBytes(path, docx);
        try
        {
            var toWriter = new ArrayBufferWriter<byte>();
            Assert.Throws<DocSightException>(() => DocxMarkdown.Convert(new MemoryStream(docx), toWriter));
            using var toStream = new MemoryStream();

            DocSightException ex = Assert.Throws<DocSightException>(() => DocxMarkdown.Convert(path, toStream));

            Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
            string kept = Encoding.UTF8.GetString(toStream.ToArray());
            Assert.NotEmpty(kept);
            Assert.Equal(Encoding.UTF8.GetString(toWriter.WrittenSpan), kept);
            Assert.EndsWith("\n", kept, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ConvertAsync_KeepsTheCompletedOutputWhenALimitErrorEndsTheConversion()
    {
        byte[] docx = Docx(Paragraphs(400) + TooDeep);
        var options = new DocxMarkdownOptions();
        using var output = new MemoryStream();

        DocSightException ex = await Assert.ThrowsAsync<DocSightException>(async () => await DocxMarkdown.ConvertAsync(new MemoryStream(docx), output, options, TestContext.Current.CancellationToken));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
        string kept = Encoding.UTF8.GetString(output.ToArray());
        Assert.StartsWith("paragraph number 0\n\nparagraph number 1\n", kept, StringComparison.Ordinal);
        Assert.EndsWith("paragraph number 399\n", kept, StringComparison.Ordinal);
        Assert.EndsWith("\n", kept, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_StreamOverloadKeepsOutputOfMoreThanOneFlushUnitWhenALimitErrorEndsTheConversion()
    {
        // The output before the error passes the flush size, so some of it was written before the failing step, and some after.
        byte[] docx = Docx(Paragraphs(4000) + TooDeep);
        var options = new DocxMarkdownOptions { Limits = new DocxLimits { OutputFlushBytes = 1024 } };
        using var toStream = new MemoryStream();
        var toWriter = new ArrayBufferWriter<byte>();

        Assert.Throws<DocSightException>(() => DocxMarkdown.Convert(new MemoryStream(docx), toWriter, options));
        Assert.Throws<DocSightException>(() => DocxMarkdown.Convert(new MemoryStream(docx), toStream, options));

        Assert.True(toStream.Length > 2048);
        Assert.Equal(toWriter.WrittenSpan.ToArray(), toStream.ToArray());
    }

    [Fact]
    public void MD_DOC_09_OnlyTheFirstBodyOfADocumentWithSeveralBodiesIsRead()
    {
        string xml = DocumentXml(PT("first")).Replace("</w:body>", "</w:body><w:body>" + PT("second") + "</w:body><w:body>" + PT("third") + "</w:body>", StringComparison.Ordinal);

        string markdown = Convert(Docx(string.Empty, documentXml: xml));

        Assert.Equal("first\n", markdown);
    }
}
