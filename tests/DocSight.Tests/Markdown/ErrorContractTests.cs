using System.Buffers;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

// What a caller sees when a conversion fails: a typed error for the document, and the caller's own exceptions unchanged.
public sealed class ErrorContractTests
{
    // An input stream that throws a defect, not an I/O error, from every read once it is armed. A fault in the input after the package is open
    // stands in for a defect in the converter: either way the conversion meets an unexpected exception that DocSight must wrap.
    private sealed class FaultingStream(byte[] data, Exception exception) : MemoryStream(data)
    {
        public bool Armed { get; set; }

        // The other synchronous read overloads end in this one.
        public override int Read(byte[] buffer, int offset, int count) =>
            Armed ? throw exception : base.Read(buffer, offset, count);
    }

    // An input stream whose bytes from one offset on cannot be read: the read that starts at the offset throws an I/O error. The bytes after
    // the damaged range, such as the central directory, still read, so the package opens.
    private sealed class DamagedStream(byte[] data, int damageStart, int damageEnd, IOException exception) : MemoryStream(data, 0, data.Length, writable: false, publiclyVisible: true)
    {
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int position = (int)Position;
            if (position >= damageStart && position < damageEnd)
            {
                throw exception;
            }

            if (position < damageStart && position + buffer.Length > damageStart)
            {
                buffer = buffer[..(damageStart - position)];
            }

            int count = Math.Min(buffer.Length, (int)Length - position);
            GetBuffer().AsSpan(position, count).CopyTo(buffer);
            Position += count;
            return count;
        }
    }

    private sealed class ThrowingWriter(Exception exception) : IBufferWriter<byte>
    {
        public void Advance(int count) => throw exception;

        public Memory<byte> GetMemory(int sizeHint = 0) => new byte[Math.Max(sizeHint, 64)];

        public Span<byte> GetSpan(int sizeHint = 0) => new byte[Math.Max(sizeHint, 64)];
    }

    private sealed class CountingFailingWriter(Exception exception) : IBufferWriter<byte>
    {
        public int Calls { get; private set; }

        public int Advances { get; private set; }

        public void Advance(int count)
        {
            Calls++;
            Advances++;
            throw exception;
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            Calls++;
            return new byte[Math.Max(sizeHint, 64)];
        }

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            Calls++;
            return new byte[Math.Max(sizeHint, 64)];
        }
    }

    // More nested content controls than the depth limit allows: reading fails after the paragraphs before it.
    private static string TooDeep => string.Concat(Enumerable.Repeat("<w:sdt><w:sdtContent>", 130)) + PT("deep") + string.Concat(Enumerable.Repeat("</w:sdtContent></w:sdt>", 130));

    private static string Paragraphs(int count) => string.Concat(Enumerable.Range(0, count).Select(static i => PT("paragraph number " + i.ToString(System.Globalization.CultureInfo.InvariantCulture))));

    [Fact]
    public void Open_UnexpectedExceptionWhileReadingThePackageIsWrappedAsInternalErrorWithTheOriginalAsInner()
    {
        var defect = new KeyNotFoundException("simulated");
        byte[] docx = Docx(PT("a") + PT("b"));
        using var input = new FaultingStream(docx, defect);
        DocxPackage package = DocxPackage.Open(input);
        input.Armed = true;

        DocSightException ex = Assert.Throws<DocSightException>(() => DocxConversion.Open(package, new DocxMarkdownOptions()));

        Assert.Equal(DocSightErrorKind.InternalError, ex.Kind);
        Assert.Same(defect, ex.InnerException);
    }

    [Fact]
    public void Convert_ExceptionOfTheCallersWriterKeepsItsType()
    {
        var failure = new InvalidOperationException("the writer is broken");
        using var input = new MemoryStream(Docx(PT("a")));

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => DocxConvert.Convert(input, new ThrowingWriter(failure)));

        Assert.Same(failure, ex);
    }

    [Fact]
    public void Convert_DocSightExceptionOfTheCallersWriterReachesTheCallerAndTheWriterIsNotCalledAgain()
    {
        var failure = new DocSightException(DocSightErrorKind.InternalError, "the writer threw a DocSightException");
        var writer = new CountingFailingWriter(failure);
        using var input = new MemoryStream(Docx(PT("a") + PT("b") + PT("c")));

        DocSightException ex = Assert.Throws<DocSightException>(() => DocxConvert.Convert(input, writer));

        Assert.Same(failure, ex);
        Assert.Equal(1, writer.Advances);
    }

    [Fact]
    public void Convert_IoErrorOnTheCallersWriterKeepsItsType()
    {
        using var input = new MemoryStream(Docx(PT("a")));

        Assert.Throws<IOException>(() => DocxConvert.Convert(input, new ThrowingWriter(new IOException("disk full"))));
    }

    // A stored main part, so that an offset in the file is an offset in the XML. The input breaks right after paragraph number 5 ends.
    private static (byte[] Docx, int DamageStart, int DamageEnd) DocxBrokenAfterParagraph5()
    {
        string xml = DocumentXml(Paragraphs(8000));
        byte[] docx = DocxBuilder.Standard(xml).Remove("word/document.xml").Add("word/document.xml", xml, System.IO.Compression.CompressionLevel.NoCompression).ToBytes();
        int start = docx.AsSpan().IndexOf("paragraph number 5</w:t></w:r></w:p>"u8) + "paragraph number 5</w:t></w:r></w:p>"u8.Length;

        // The checks of the package read the last 64 KiB of the file when it opens, so the damage ends before them.
        int end = docx.AsSpan().IndexOf("</w:body></w:document>"u8) - 70_000;
        return (docx, start, end);
    }

    [Fact]
    public void Convert_StreamOverloadKeepsTheCompletedOutputWhenTheInputFailsWithAnIoError()
    {
        (byte[] docx, int start, int end) = DocxBrokenAfterParagraph5();
        var failure = new IOException("the input is broken");
        using var toStream = new MemoryStream();

        IOException ex = Assert.Throws<IOException>(() => DocxConvert.Convert(new DamagedStream(docx, start, end, failure), toStream));

        Assert.Same(failure, ex);
        Assert.EndsWith("paragraph number 4\n\nparagraph number 5\n", Encoding.UTF8.GetString(toStream.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_WriterOverloadKeepsTheCompletedOutputWhenTheInputFailsWithAnIoError()
    {
        (byte[] docx, int start, int end) = DocxBrokenAfterParagraph5();
        var failure = new IOException("the input is broken");
        var output = new ArrayBufferWriter<byte>();

        IOException ex = Assert.Throws<IOException>(() => DocxConvert.Convert(new DamagedStream(docx, start, end, failure), output));

        Assert.Same(failure, ex);
        Assert.EndsWith("paragraph number 4\n\nparagraph number 5\n", Encoding.UTF8.GetString(output.WrittenSpan), StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_StreamOverloadKeepsTheCompletedOutputWhenALimitErrorEndsTheConversion()
    {
        byte[] docx = Docx(Paragraphs(400) + TooDeep);
        var options = new DocxMarkdownOptions();

        var toWriter = new ArrayBufferWriter<byte>();
        DocSightException first = Assert.Throws<DocSightException>(() => DocxConvert.Convert(new MemoryStream(docx), toWriter, options));
        using var toStream = new MemoryStream();
        DocSightException second = Assert.Throws<DocSightException>(() => DocxConvert.Convert(new MemoryStream(docx), toStream, options));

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
            Assert.Throws<DocSightException>(() => DocxConvert.Convert(new MemoryStream(docx), toWriter));
            using var toStream = new MemoryStream();

            DocSightException ex = Assert.Throws<DocSightException>(() => DocxConvert.Convert(path, toStream));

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

        DocSightException ex = await Assert.ThrowsAsync<DocSightException>(async () => await DocxConvert.ConvertAsync(new MemoryStream(docx), output, options, TestContext.Current.CancellationToken));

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

        Assert.Throws<DocSightException>(() => DocxConvert.Convert(new MemoryStream(docx), toWriter, options));
        Assert.Throws<DocSightException>(() => DocxConvert.Convert(new MemoryStream(docx), toStream, options));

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
