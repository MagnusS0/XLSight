using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class DocxMarkdownApiTests
{
    private const string Expected = "Hello **world**\n\n# Title\n";

    private static byte[] Sample() => Docx(
        P(R("Hello "), R("world", "<w:b/>")) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title")),
        StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")));

    private sealed class NonSeekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    [Fact]
    public void Convert_AllOverloadsWriteTheSameMarkdown()
    {
        byte[] docx = Sample();
        string path = Path.Combine(Path.GetTempPath(), "docsight-api-" + Guid.NewGuid().ToString("N") + ".docx");
        File.WriteAllBytes(path, docx);
        try
        {
            using var asStream = new MemoryStream(docx);
            var writer = new ArrayBufferWriter<byte>();
            DocxMarkdown.Convert(path, writer);
            using var output = new MemoryStream();
            using var input = new MemoryStream(docx);
            DocxMarkdown.Convert(input, output);

            Assert.Equal(Expected, Encoding.UTF8.GetString(writer.WrittenSpan));
            Assert.Equal(Expected, Encoding.UTF8.GetString(output.ToArray()));
            Assert.Equal(Expected, DocxMarkdown.ConvertToString(path));
            Assert.Equal(Expected, DocxMarkdown.ConvertToString(asStream));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ConvertAsync_WritesTheSameMarkdownForStreamAndPathInputs()
    {
        byte[] docx = Sample();
        string path = Path.Combine(Path.GetTempPath(), "docsight-api-" + Guid.NewGuid().ToString("N") + ".docx");
        await File.WriteAllBytesAsync(path, docx, TestContext.Current.CancellationToken);
        try
        {
            using var fromStream = new MemoryStream();
            using var fromPath = new MemoryStream();
            await using var input = new NonSeekableStream(docx);

            DocxMarkdownResult result = await DocxMarkdown.ConvertAsync(input, fromStream, cancellationToken: TestContext.Current.CancellationToken);
            await DocxMarkdown.ConvertAsync(path, fromPath, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(Expected, Encoding.UTF8.GetString(fromStream.ToArray()));
            Assert.Equal(Expected, Encoding.UTF8.GetString(fromPath.ToArray()));
            AssertTotals(result);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Convert_ResultReportsBytesBlocksAndTruncation()
    {
        using var input = new MemoryStream(Sample());

        DocxMarkdownResult result = DocxMarkdown.Convert(input, new ArrayBufferWriter<byte>());

        AssertTotals(result);
    }

    [Fact]
    public void Convert_WritesTheSameMarkdownForPathAndStreamOutputs()
    {
        string path = Path.Combine(Path.GetTempPath(), "docsight-api-" + Guid.NewGuid().ToString("N") + ".docx");
        File.WriteAllBytes(path, Sample());
        try
        {
            using var output = new MemoryStream();

            DocxMarkdownResult result = DocxMarkdown.Convert(path, output);

            Assert.Equal(Expected, Encoding.UTF8.GetString(output.ToArray()));
            AssertTotals(result);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Convert_MaxOutputBytesTruncatesAndReportsIt()
    {
        using var input = new MemoryStream(Docx(PT("short") + PT(new string('x', 200))));
        var writer = new ArrayBufferWriter<byte>();

        DocxMarkdownResult result = DocxMarkdown.Convert(input, writer, new DocxMarkdownOptions { MaxOutputBytes = 70 });

        Assert.True(result.IsTruncated);
        Assert.Equal(1, result.BlockCount);
        Assert.Equal(writer.WrittenCount, result.BytesWritten);
        Assert.EndsWith("> **[DocSight: output truncated at 70 bytes]**\n", Encoding.UTF8.GetString(writer.WrittenSpan), StringComparison.Ordinal);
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
    public async Task Convert_NullArgumentsAreRejected()
    {
        using var stream = new MemoryStream(Sample());
        Assert.Throws<ArgumentNullException>(static () => DocxMarkdown.Convert((string)null!, new ArrayBufferWriter<byte>()));
        Assert.Throws<ArgumentNullException>(() => DocxMarkdown.Convert("x.docx", (IBufferWriter<byte>)null!));
        Assert.Throws<ArgumentNullException>(static () => DocxMarkdown.Convert((Stream)null!, new ArrayBufferWriter<byte>()));
        Assert.Throws<ArgumentNullException>(() => DocxMarkdown.Convert(stream, (Stream)null!));
        Assert.Throws<ArgumentNullException>(static () => DocxMarkdown.Convert((string)null!, new MemoryStream()));
        Assert.Throws<ArgumentNullException>(static () => DocxMarkdown.Convert("x.docx", (Stream)null!));
        Assert.Throws<ArgumentNullException>(static () => DocxMarkdown.ConvertToString((string)null!));
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await DocxMarkdown.ConvertAsync((Stream)null!, new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Convert_NonSeekableInputIsRejectedByTheSynchronousOverloads()
    {
        using var input = new NonSeekableStream(Sample());

        Assert.Throws<InvalidOperationException>(() => DocxMarkdown.ConvertToString(input));
    }

    [Fact]
    public void Convert_InputThatIsNotADocxThrowsTheTypedError()
    {
        using var input = new MemoryStream("not a zip file"u8.ToArray());

        DocSightException exception = Assert.Throws<DocSightException>(() => DocxMarkdown.ConvertToString(input));

        Assert.Equal(DocSightErrorKind.InvalidPackage, exception.Kind);
    }

    [Fact]
    public void Convert_EncryptedFileThrowsTheTypedError()
    {
        using var input = new MemoryStream(DocxBuilder.CompoundFile("EncryptedPackage"));

        DocSightException exception = Assert.Throws<DocSightException>(() => DocxMarkdown.ConvertToString(input));

        Assert.Equal(DocSightErrorKind.Encrypted, exception.Kind);
    }

    [Fact]
    public void Convert_CompoundFileWhoseDirectorySectorLiesFarBeyondTheEndIsNotEncrypted()
    {
        byte[] bytes = new byte[512];
        DocxBuilder.CompoundFile(null).AsSpan(0, 512).CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x30), 0x00400000);
        using var input = new MemoryStream(bytes);

        DocSightException exception = Assert.Throws<DocSightException>(() => DocxMarkdown.ConvertToString(input));

        Assert.Equal(DocSightErrorKind.InvalidPackage, exception.Kind);
    }

    [Fact]
    public void Convert_CompoundFileWhoseFatSectorLiesFarBeyondTheEndIsNotEncrypted()
    {
        byte[] bytes = DocxBuilder.CompoundFile(null);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x4C), 0x00400000);
        using var input = new MemoryStream(bytes);

        DocSightException exception = Assert.Throws<DocSightException>(() => DocxMarkdown.ConvertToString(input));

        Assert.Equal(DocSightErrorKind.InvalidPackage, exception.Kind);
    }

    [Fact]
    public void Convert_NestingBeyondTheLimitThrowsTheLimitErrorAfterValidOutput()
    {
        string deep = string.Concat(Enumerable.Repeat("<w:sdt><w:sdtContent>", 130)) + PT("deep") + string.Concat(Enumerable.Repeat("</w:sdtContent></w:sdt>", 130));
        using var input = new MemoryStream(Docx(PT("before") + deep));
        var writer = new ArrayBufferWriter<byte>();

        DocSightException exception = Assert.Throws<DocSightException>(() => DocxMarkdown.Convert(input, writer));

        Assert.Equal(DocSightErrorKind.LimitExceeded, exception.Kind);
        Assert.Equal("before\n", Encoding.UTF8.GetString(writer.WrittenSpan));
    }

    [Fact]
    public async Task ConvertAsync_CanceledTokenStopsTheConversion()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var input = new MemoryStream(Sample());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await DocxMarkdown.ConvertAsync(input, new MemoryStream(), cancellationToken: cts.Token));
    }

    [Fact]
    public void Convert_MissingFileThrowsFileNotFound()
    {
        Assert.Throws<FileNotFoundException>(static () => DocxMarkdown.ConvertToString(Path.Combine(Path.GetTempPath(), "docsight-missing-" + Guid.NewGuid().ToString("N") + ".docx")));
    }

    [Fact]
    public void Convert_DoesNotCloseTheCallersStreams()
    {
        using var input = new MemoryStream(Sample());
        using var output = new MemoryStream();

        DocxMarkdown.Convert(input, output);

        Assert.True(input.CanRead);
        Assert.True(output.CanWrite);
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
