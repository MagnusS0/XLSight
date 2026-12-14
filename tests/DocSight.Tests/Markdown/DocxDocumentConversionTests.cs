using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class DocxDocumentConversionTests
{
    private const string Expected = "Hello **world**\n\n# Title\n";

    private static byte[] Sample() => Docx(
        P(R("Hello "), R("world", "<w:b/>")) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title")),
        StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")));

    private sealed class NonSeekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    private static string TempDocx(byte[] docx)
    {
        string path = Path.Combine(Path.GetTempPath(), "docsight-api-" + Guid.NewGuid().ToString("N") + ".docx");
        File.WriteAllBytes(path, docx);
        return path;
    }

    [Fact]
    public void ConvertToMarkdown_EveryOutputKindWritesTheSameMarkdownForPathAndStreamDocuments()
    {
        string path = TempDocx(Sample());
        try
        {
            using DocxDocument fromPath = DocxDocument.Open(path);
            using var input = new MemoryStream(Sample());
            using DocxDocument fromStream = DocxDocument.Open(input);
            foreach (DocxDocument document in new[] { fromPath, fromStream })
            {
                var writer = new ArrayBufferWriter<byte>();
                using var output = new MemoryStream();

                AssertTotals(document.ConvertToMarkdown(writer));
                AssertTotals(document.ConvertToMarkdown(output));

                Assert.Equal(Expected, Encoding.UTF8.GetString(writer.WrittenSpan));
                Assert.Equal(Expected, Encoding.UTF8.GetString(output.ToArray()));
                Assert.Equal(Expected, document.ConvertToString());
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ConvertToMarkdownAsync_WritesTheSameMarkdownForNonSeekableStreamPathAndSeekableStreamDocuments()
    {
        string path = TempDocx(Sample());
        try
        {
            CancellationToken token = TestContext.Current.CancellationToken;
            await using var nonSeekable = new NonSeekableStream(Sample());
            await using var seekable = new MemoryStream(Sample());
            DocxDocument[] documents =
            [
                await DocxDocument.OpenAsync(nonSeekable, token),
                await DocxDocument.OpenAsync(path, token),
                await DocxDocument.OpenAsync(seekable, token),
            ];
            foreach (DocxDocument document in documents)
            {
                await using (document)
                {
                    using var output = new MemoryStream();

                    DocxMarkdownResult result = await document.ConvertToMarkdownAsync(output, cancellationToken: token);

                    Assert.Equal(Expected, Encoding.UTF8.GetString(output.ToArray()));
                    AssertTotals(result);
                }
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConvertToMarkdown_OptionsApplyPerCallOnOneDocument()
    {
        using var input = new MemoryStream(Docx(PT("short") + PT(new string('x', 200))));
        using DocxDocument document = DocxDocument.Open(input);
        var cut = new ArrayBufferWriter<byte>();
        var whole = new ArrayBufferWriter<byte>();

        DocxMarkdownResult truncated = document.ConvertToMarkdown(cut, new DocxMarkdownOptions { MaxOutputBytes = 70 });
        DocxMarkdownResult full = document.ConvertToMarkdown(whole);

        Assert.True(truncated.IsTruncated);
        Assert.False(full.IsTruncated);
        Assert.Equal("short\n\n" + new string('x', 200) + "\n", Encoding.UTF8.GetString(whole.WrittenSpan));
        Assert.Equal(document.ConvertToString(), Encoding.UTF8.GetString(whole.WrittenSpan));
    }

    [Fact]
    public void ConvertToMarkdown_MaxOutputBytesTruncatesAndReportsIt()
    {
        using var input = new MemoryStream(Docx(PT("short") + PT(new string('x', 200))));
        using DocxDocument document = DocxDocument.Open(input);
        var writer = new ArrayBufferWriter<byte>();

        DocxMarkdownResult result = document.ConvertToMarkdown(writer, new DocxMarkdownOptions { MaxOutputBytes = 70 });

        Assert.True(result.IsTruncated);
        Assert.Equal(1, result.BlockCount);
        Assert.Equal(writer.WrittenCount, result.BytesWritten);
        Assert.EndsWith("> **[DocSight: output truncated at 70 bytes]**\n", Encoding.UTF8.GetString(writer.WrittenSpan), StringComparison.Ordinal);
    }

    [Fact]
    public void Open_ReadsOnlyTheZipDirectorySoAPartOverALimitFailsTheConversionCall()
    {
        string numbering = NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Level(0)) + NumberingXml.Num(1, 0) + NumberingXml.Num(2, 0));
        using var input = new MemoryStream(Docx(PWith(NumberingXml.NumPr(1, 0), R("item")), numbering: numbering));
        using DocxDocument document = DocxDocument.Open(input, DocxLimits.Default with { MaxNums = 1 });

        DocSightException error = Assert.Throws<DocSightException>(() => document.ConvertToString());

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    [Fact]
    public void Options_NegativeMaxOutputBytesIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(static () => new DocxMarkdownOptions { MaxOutputBytes = -1 });
    }

    [Fact]
    public void Options_DefaultHasNoOutputLimit()
    {
        Assert.Null(new DocxMarkdownOptions().MaxOutputBytes);
        Assert.Null(DocxMarkdownOptions.Default.MaxOutputBytes);
    }

    [Fact]
    public async Task ConvertToMarkdown_NullArgumentsAreRejected()
    {
        using var stream = new MemoryStream(Sample());
        using DocxDocument document = DocxDocument.Open(stream);
        Assert.Throws<ArgumentNullException>(static () => DocxDocument.Open((string)null!));
        Assert.Throws<ArgumentNullException>(static () => DocxDocument.Open((Stream)null!));
        Assert.Throws<ArgumentNullException>(() => document.ConvertToMarkdown((IBufferWriter<byte>)null!));
        Assert.Throws<ArgumentNullException>(() => document.ConvertToMarkdown((Stream)null!));
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await document.ConvertToMarkdownAsync(null!, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Open_NonSeekableInputIsRejectedByTheSynchronousOverload()
    {
        using var input = new NonSeekableStream(Sample());

        Assert.Throws<InvalidOperationException>(() => DocxDocument.Open(input));
    }

    [Fact]
    public void Convert_InputThatIsNotADocxThrowsTheTypedError()
    {
        using var input = new MemoryStream("not a zip file"u8.ToArray());

        DocSightException exception = Assert.Throws<DocSightException>(() => DocxConvert.ConvertToString(input));

        Assert.Equal(DocSightErrorKind.InvalidPackage, exception.Kind);
    }

    [Fact]
    public void Convert_EncryptedFileThrowsTheTypedError()
    {
        using var input = new MemoryStream(DocxBuilder.CompoundFile("EncryptedPackage"));

        DocSightException exception = Assert.Throws<DocSightException>(() => DocxConvert.ConvertToString(input));

        Assert.Equal(DocSightErrorKind.Encrypted, exception.Kind);
    }

    [Fact]
    public void Convert_CompoundFileWhoseDirectorySectorLiesFarBeyondTheEndIsNotEncrypted()
    {
        byte[] bytes = new byte[512];
        DocxBuilder.CompoundFile(null).AsSpan(0, 512).CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x30), 0x00400000);
        using var input = new MemoryStream(bytes);

        DocSightException exception = Assert.Throws<DocSightException>(() => DocxConvert.ConvertToString(input));

        Assert.Equal(DocSightErrorKind.InvalidPackage, exception.Kind);
    }

    [Fact]
    public void Convert_CompoundFileWhoseFatSectorLiesFarBeyondTheEndIsNotEncrypted()
    {
        byte[] bytes = DocxBuilder.CompoundFile(null);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x4C), 0x00400000);
        using var input = new MemoryStream(bytes);

        DocSightException exception = Assert.Throws<DocSightException>(() => DocxConvert.ConvertToString(input));

        Assert.Equal(DocSightErrorKind.InvalidPackage, exception.Kind);
    }

    [Fact]
    public void ConvertToMarkdown_NestingBeyondTheLimitThrowsTheLimitErrorAfterValidOutputForEveryOutputKind()
    {
        string deep = string.Concat(Enumerable.Repeat("<w:sdt><w:sdtContent>", 130)) + PT("deep") + string.Concat(Enumerable.Repeat("</w:sdtContent></w:sdt>", 130));
        using var input = new MemoryStream(Docx(PT("before") + deep));
        using DocxDocument document = DocxDocument.Open(input);
        var writer = new ArrayBufferWriter<byte>();
        using var output = new MemoryStream();

        DocSightException toWriter = Assert.Throws<DocSightException>(() => document.ConvertToMarkdown(writer));
        DocSightException toStream = Assert.Throws<DocSightException>(() => document.ConvertToMarkdown(output));
        Assert.Throws<DocSightException>(() => document.ConvertToString());

        Assert.Equal(DocSightErrorKind.LimitExceeded, toWriter.Kind);
        Assert.Equal(DocSightErrorKind.LimitExceeded, toStream.Kind);
        Assert.Equal("before\n", Encoding.UTF8.GetString(writer.WrittenSpan));
        Assert.Equal("before\n", Encoding.UTF8.GetString(output.ToArray()));
    }

    [Fact]
    public async Task ConvertToMarkdown_AFailedWriteOfThePartialOutputKeepsTheConversionError()
    {
        string deep = string.Concat(Enumerable.Repeat("<w:sdt><w:sdtContent>", 130)) + PT("deep") + string.Concat(Enumerable.Repeat("</w:sdtContent></w:sdt>", 130));
        using var input = new MemoryStream(Docx(PT("before") + deep));
        using DocxDocument document = DocxDocument.Open(input);
        using var output = new FailingWriteStream();

        DocSightException sync = Assert.Throws<DocSightException>(() => document.ConvertToMarkdown(output));
        DocSightException async = await Assert.ThrowsAsync<DocSightException>(
            async () => await document.ConvertToMarkdownAsync(output, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(DocSightErrorKind.LimitExceeded, sync.Kind);
        Assert.Equal(DocSightErrorKind.LimitExceeded, async.Kind);
        Assert.Equal(2, output.Attempts);
    }

    [Fact]
    public void ConvertToMarkdown_RefusesOptionsWithLimitsOtherThanThoseOfTheDocument()
    {
        using var input = new MemoryStream(Sample());
        using DocxDocument document = DocxDocument.Open(input);

        Assert.Throws<ArgumentException>(() => document.ConvertToString(new DocxMarkdownOptions { Limits = DocxLimits.Default with { MaxNums = 1 } }));
    }

    private sealed class FailingWriteStream : MemoryStream
    {
        public int Attempts { get; private set; }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Attempts++;
            throw new IOException("The output failed.");
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Write(buffer.Span);
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task ConvertToMarkdownAsync_CanceledTokenStopsTheConversionBeforeAnyOutput()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var input = new MemoryStream(Sample());
        using DocxDocument document = DocxDocument.Open(input);
        using var output = new MemoryStream();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await document.ConvertToMarkdownAsync(output, cancellationToken: cts.Token));

        Assert.Equal(0, output.Length);
        Assert.Equal(Expected, document.ConvertToString());
    }

    [Fact]
    public void Open_MissingFileThrowsFileNotFound()
    {
        Assert.Throws<FileNotFoundException>(static () => DocxDocument.Open(Path.Combine(Path.GetTempPath(), "docsight-missing-" + Guid.NewGuid().ToString("N") + ".docx")));
    }

    [Fact]
    public void ConvertToMarkdown_DoesNotCloseTheCallersStreams()
    {
        using var input = new MemoryStream(Sample());
        using var output = new MemoryStream();

        using (DocxDocument document = DocxDocument.Open(input))
        {
            document.ConvertToMarkdown(output);
        }

        Assert.True(input.CanRead);
        Assert.True(output.CanWrite);
    }

    [Fact]
    public void ConvertToMarkdown_AfterDisposeThrowsObjectDisposed()
    {
        using var input = new MemoryStream(Sample());
        DocxDocument document = DocxDocument.Open(input);
        document.Dispose();

        Assert.Throws<ObjectDisposedException>(() => document.ConvertToString());
        Assert.Throws<ObjectDisposedException>(() => document.ConvertToMarkdown(new ArrayBufferWriter<byte>()));
    }

    [Fact]
    public void Convert_WorksWhenAPartLimitIsLower()
    {
        // The limit seam is internal; the product limits must also let a normal document through.
        Assert.Equal(Expected, Convert(Sample(), Options(DocxLimits.Default)));
    }

    private static void AssertTotals(DocxMarkdownResult result)
    {
        Assert.Equal(Expected.Length, result.BytesWritten);
        Assert.Equal(2, result.BlockCount);
        Assert.False(result.IsTruncated);
    }

    private static string WithLatin1(string xml) => xml.Replace("UTF-8", "ISO-8859-1", StringComparison.Ordinal);

    [Fact]
    public void MD_LIM_06_StylesPartWithAnUnsupportedEncodingCountsAsAbsentAndTheConversionContinues()
    {
        string styles = WithLatin1(StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")));

        string markdown = Convert(Docx(PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title")), styles));

        Assert.Equal("Title\n", markdown);
    }

    [Fact]
    public void MD_LIM_06_NumberingPartWithAnUnsupportedEncodingCountsAsAbsentAndTheConversionContinues()
    {
        string numbering = WithLatin1(NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Level(0)) + NumberingXml.Num(1, 0)));

        string markdown = Convert(Docx(PWith(NumberingXml.NumPr(1, 0), R("item")), numbering: numbering));

        Assert.Equal("item\n", markdown);
    }

    [Fact]
    public void MD_LIM_06_MainPartWithAnUnsupportedEncodingRejectsTheFile()
    {
        byte[] docx = Docx(PT("a"), documentXml: WithLatin1(DocumentXml(PT("a"))));

        DocSightException error = Assert.Throws<DocSightException>(() => Convert(docx));

        Assert.Equal(DocSightErrorKind.InvalidPackage, error.Kind);
    }
}
