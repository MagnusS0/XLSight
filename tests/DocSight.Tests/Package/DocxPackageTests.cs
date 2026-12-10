using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;

namespace DocSight.Tests.Package;

public sealed class DocxPackageTests
{
    private static DocSightException AssertOpenFails(byte[] bytes, DocSightErrorKind expected, DocxLimits? limits = null)
    {
        DocSightException ex = Assert.Throws<DocSightException>(() => DocxPackage.Open(new MemoryStream(bytes), limits));
        Assert.Equal(expected, ex.Kind);
        return ex;
    }

    private static void Drain(XmlPart part)
    {
        while (part.Read())
        {
        }
    }

    public static TheoryData<byte[], string> MainPartCases => new()
    {
        // The main part is the one that the office document relationship names.
        {
            new DocxBuilder()
                .Add("_rels/.rels", DocxBuilder.PackageRelationshipsXml(target: "word/main.xml"))
                .Add("word/main.xml", DocxBuilder.DocumentXml())
                .ToBytes(),
            "word/main.xml"
        },
        // A Strict main part is found.
        {
            new DocxBuilder()
                .Add("_rels/.rels", DocxBuilder.PackageRelationshipsXml("word/strict.xml", DocxBuilder.StrictOfficeDocumentType))
                .Add("word/strict.xml", DocxBuilder.DocumentXml(DocxBuilder.StrictWordNamespace))
                .ToBytes(),
            "word/strict.xml"
        },
        // Without package relationships, the reader falls back to word/document.xml.
        { new DocxBuilder().Add("word/document.xml", DocxBuilder.DocumentXml()).ToBytes(), "word/document.xml" },
        // The reader falls back to word/document.xml when the relationship target does not exist.
        { DocxBuilder.Standard().Replace("_rels/.rels", DocxBuilder.PackageRelationshipsXml("word/missing.xml")).ToBytes(), "word/document.xml" },
        // The reader falls back to word/document.xml when the relationship target leaves the package.
        { DocxBuilder.Standard().Replace("_rels/.rels", DocxBuilder.PackageRelationshipsXml("../../escape.xml")).ToBytes(), "word/document.xml" },
        // An external office document relationship is ignored.
        {
            DocxBuilder.Standard()
                .Replace("_rels/.rels", $"""<Relationships><Relationship Id="rId1" Type="{DocxBuilder.OfficeDocumentType}" Target="word/other.xml" TargetMode="External"/></Relationships>""")
                .Add("word/other.xml", DocxBuilder.DocumentXml())
                .ToBytes(),
            "word/document.xml"
        },
        // Entry names are matched without regard to case.
        { new DocxBuilder().Add("Word/Document.xml", DocxBuilder.DocumentXml()).ToBytes(), "word/document.xml" },
    };

    [Theory]
    [MemberData(nameof(MainPartCases))]
    public void Open_FindsTheMainPartFromTheRelationshipOrFallsBackToWordDocumentXml(byte[] bytes, string expected)
    {
        using var package = DocxPackage.Open(new MemoryStream(bytes));

        Assert.Equal(expected, package.MainPartPath);
    }

    [Theory]
    [InlineData("/word/main.xml")]
    [InlineData("word/./main.xml")]
    [InlineData("word/sub/../main.xml")]
    [InlineData("word/ma%69n.xml")]
    public void Open_ResolvesTheRelationshipTargetToAPartName(string target)
    {
        byte[] bytes = new DocxBuilder()
            .Add("_rels/.rels", DocxBuilder.PackageRelationshipsXml(target))
            .Add("word/main.xml", DocxBuilder.DocumentXml())
            .ToBytes();

        using var package = DocxPackage.Open(new MemoryStream(bytes));

        Assert.Equal("word/main.xml", package.MainPartPath);
    }

    [Theory]
    [InlineData("<w:document xmlns:w=\"" + DocxBuilder.TransitionalWordNamespace + "\"/>")]
    [InlineData("<document xmlns=\"" + DocxBuilder.TransitionalWordNamespace + "\"/>")]
    [InlineData("<x:document xmlns:x='" + DocxBuilder.StrictWordNamespace + "' xmlns:w='other'/>")]
    public void Open_AcceptsADocumentRootWithAnyPrefixInTheWordNamespace(string root)
    {
        byte[] bytes = new DocxBuilder().Add("word/document.xml", root).ToBytes();

        using var package = DocxPackage.Open(new MemoryStream(bytes));

        Assert.Equal("word/document.xml", package.MainPartPath);
    }

    [Theory]
    [InlineData("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/m&#97;in\"/>")]
    [InlineData("<document xmlns='http://schemas.openxmlformats.org/wordprocessingml/2006/m&#x61;in'/>")]
    public void Open_AcceptsAWordNamespaceThatAnEntityReferenceSpells(string root)
    {
        byte[] bytes = new DocxBuilder().Add("word/document.xml", root).ToBytes();

        using var package = DocxPackage.Open(new MemoryStream(bytes));

        Assert.Equal("word/document.xml", package.MainPartPath);
    }

    [Theory]
    [InlineData("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"/>")]
    [InlineData("<w:body xmlns:w=\"" + DocxBuilder.TransitionalWordNamespace + "\"/>")]
    [InlineData("<w:document xmlns:w=\"urn:not-word\"/>")]
    [InlineData("<w:document/>")]
    [InlineData("<document xmlns:w=\"" + DocxBuilder.TransitionalWordNamespace + "\"/>")]
    [InlineData("just text, no markup")]
    [InlineData("")]
    public void Open_RejectsAMainPartThatIsNotAWordDocument(string xml)
    {
        byte[] bytes = new DocxBuilder().Add("word/document.xml", xml).ToBytes();

        AssertOpenFails(bytes, DocSightErrorKind.InvalidPackage);
    }

    [Fact]
    public void Open_RejectsAnExcelPackageWithoutAWordDocumentPart()
    {
        byte[] bytes = new DocxBuilder()
            .Add("_rels/.rels", DocxBuilder.PackageRelationshipsXml("xl/workbook.xml"))
            .Add("xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"/>")
            .ToBytes();

        AssertOpenFails(bytes, DocSightErrorKind.InvalidPackage);
    }

    [Fact]
    public void Open_RejectsAPackageWithoutAMainDocumentPart()
    {
        byte[] bytes = new DocxBuilder()
            .Add("_rels/.rels", DocxBuilder.PackageRelationshipsXml("word/missing.xml"))
            .Add("word/styles.xml", "<w:styles/>")
            .ToBytes();

        DocSightException ex = AssertOpenFails(bytes, DocSightErrorKind.InvalidPackage);

        Assert.Contains("main document", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("this is not a zip file")]
    public void Open_RejectsInputThatIsNotAZipArchive(string text)
    {
        DocSightException ex = AssertOpenFails(Encoding.UTF8.GetBytes(text), DocSightErrorKind.InvalidPackage);

        Assert.IsAssignableFrom<InvalidDataException>(ex.InnerException);
    }

    [Theory]
    [InlineData("EncryptedPackage")]
    [InlineData("EncryptionInfo")]
    public void Open_ReportsAnEncryptedFileWhenACompoundFileNamesAnEncryptionStream(string streamName)
    {
        AssertOpenFails(DocxBuilder.CompoundFile(streamName), DocSightErrorKind.Encrypted);
    }

    [Theory]
    [InlineData(9, 1, 0)]
    [InlineData(9, 100, 0)]
    [InlineData(9, 100, 7)]
    [InlineData(9, 1, 40)]
    [InlineData(12, 1, 0)]
    [InlineData(12, 1, 33)]
    public void Open_ReportsAnEncryptedFileWhenTheDirectoryNamesAnEncryptionStreamInALaterSector(int sectorShift, int directorySector, int fillerEntries)
    {
        byte[] bytes = DocxBuilder.CompoundFile("EncryptedPackage", directorySector, fillerEntries, sectorShift);

        AssertOpenFails(bytes, DocSightErrorKind.Encrypted);
    }

    [Theory]
    [InlineData("EncryptedPackage")]
    [InlineData("EncryptionInfo")]
    public void Open_DoesNotReportEncryptionForAnEncryptionNameThatIsStreamDataAndNoDirectoryEntry(string text)
    {
        byte[] bytes = DocxBuilder.CompoundFile("WordDocument", directorySector: 3, dataText: text);

        AssertOpenFails(bytes, DocSightErrorKind.InvalidPackage);
    }

    [Fact]
    public void Open_DoesNotReportEncryptionForADirectoryEntryWhoseNameOnlyStartsWithAnEncryptionName()
    {
        AssertOpenFails(DocxBuilder.CompoundFile("EncryptedPackage2"), DocSightErrorKind.InvalidPackage);
    }

    [Fact]
    public void Open_ReadsOnlyABoundedPartOfALargeCompoundFileToDecideOnEncryption()
    {
        // A directory of 20000 entries has no encryption stream. A decision cannot need all of it.
        byte[] bytes = DocxBuilder.CompoundFile("EncryptedPackage", directorySector: 40, fillerEntries: 20_000);
        using var stream = new CountingStream(new MemoryStream(bytes));

        DocSightException ex = Assert.Throws<DocSightException>(() => DocxPackage.Open(stream));

        Assert.Equal(DocSightErrorKind.InvalidPackage, ex.Kind);
        Assert.True(stream.BytesRead < 200 * 1024, "the probe read " + stream.BytesRead + " bytes");
    }

    [Fact]
    public void Open_ReportsInvalidPackageForACompoundFileWithoutEncryptionStreams()
    {
        // A legacy .doc file is a compound file too, but it is not encrypted.
        AssertOpenFails(DocxBuilder.CompoundFile("WordDocument"), DocSightErrorKind.InvalidPackage);
    }

    [Fact]
    public void Open_DoesNotReportEncryptionForANameWithoutTheCompoundFileSignature()
    {
        byte[] bytes = DocxBuilder.CompoundFile("EncryptedPackage");
        bytes[0] = 0;

        AssertOpenFails(bytes, DocSightErrorKind.InvalidPackage);
    }

    [Fact]
    public void Open_RejectsAPartThatDeclaresAnEncodingOtherThanUtf8OrUtf16()
    {
        string xml = DocxBuilder.DocumentXml().Replace("UTF-8", "windows-1252", StringComparison.Ordinal);
        byte[] bytes = DocxBuilder.Standard(xml).ToBytes();

        DocSightException ex = AssertOpenFails(bytes, DocSightErrorKind.InvalidPackage);

        Assert.Contains("windows-1252", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("UTF-16")]
    public void Open_AcceptsUtf8AndUtf16EncodingNamesInAnyCase(string encoding)
    {
        string xml = DocxBuilder.DocumentXml().Replace("UTF-8", encoding, StringComparison.Ordinal);
        byte[] bytes = DocxBuilder.Standard(xml).ToBytes();

        using var package = DocxPackage.Open(new MemoryStream(bytes));

        Assert.Equal("word/document.xml", package.MainPartPath);
    }

    [Fact]
    public void Open_ReadsAMainPartStoredAsUtf16()
    {
        string xml = DocxBuilder.DocumentXml().Replace("UTF-8", "UTF-16", StringComparison.Ordinal);
        byte[] utf16 = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml)];
        byte[] bytes = DocxBuilder.Standard().Remove("word/document.xml").Add("word/document.xml", utf16).ToBytes();

        using var package = DocxPackage.Open(new MemoryStream(bytes));
        using XmlPart part = package.OpenMainPart();
        Drain(part);

        Assert.Equal("word/document.xml", package.MainPartPath);
    }

    [Fact]
    public void Open_ReadsAFilePath()
    {
        string path = Path.Combine(Path.GetTempPath(), $"docsight-{Guid.NewGuid():N}.docx");
        File.WriteAllBytes(path, DocxBuilder.Standard().ToBytes());
        try
        {
            using (var package = DocxPackage.Open(path))
            {
                Assert.Equal("word/document.xml", package.MainPartPath);
            }

            // Disposing the package closes the file it opened.
            File.Delete(path);
            Assert.False(File.Exists(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Open_LeavesACallerStreamOpen()
    {
        using MemoryStream stream = DocxBuilder.Standard().ToStream();

        using (DocxPackage.Open(stream))
        {
        }

        Assert.True(stream.CanRead);
    }

    [Fact]
    public void Open_RejectsANonSeekableStream()
    {
        using var stream = new NonSeekableStream(DocxBuilder.Standard().ToBytes());

        Assert.Throws<InvalidOperationException>(() => DocxPackage.Open(stream));
    }

    [Fact]
    public async Task OpenAsync_CopiesANonSeekableStream()
    {
        using var stream = new NonSeekableStream(DocxBuilder.Standard().ToBytes());

        await using DocxPackage package = await DocxPackage.OpenAsync(stream, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("word/document.xml", package.MainPartPath);
    }

    [Fact]
    public async Task OpenAsync_ReportsAnEncryptedNonSeekableStream()
    {
        using var stream = new NonSeekableStream(DocxBuilder.CompoundFile("EncryptionInfo"));

        DocSightException ex = await Assert.ThrowsAsync<DocSightException>(
            async () => await DocxPackage.OpenAsync(stream, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(DocSightErrorKind.Encrypted, ex.Kind);
    }

    [Fact]
    public void OpenMainPart_FailsWithLimitExceededWhenThePartPassesTheSizeLimit()
    {
        string body = new('a', 20_000);
        byte[] bytes = DocxBuilder.Standard(DocxBuilder.DocumentXml(body: $"<w:p><w:r><w:t>{body}</w:t></w:r></w:p>")).ToBytes();
        var limits = new DocxLimits { MaxMainPartBytes = 4096 };

        // The root check reads the first chunk of the part, which already passes the limit.
        AssertOpenFails(bytes, DocSightErrorKind.LimitExceeded, limits);
    }

    [Fact]
    public void OpenMainPart_ReadsAPartThatIsExactlyAtTheSizeLimit()
    {
        byte[] bytes = DocxBuilder.Standard().ToBytes();
        long size = Encoding.UTF8.GetByteCount(DocxBuilder.DocumentXml());
        var limits = new DocxLimits { MaxMainPartBytes = size };

        using var package = DocxPackage.Open(new MemoryStream(bytes), limits);
        using XmlPart part = package.OpenMainPart();
        Drain(part);
    }

    [Fact]
    public void OpenMainPart_FailsWithLimitExceededWhenAPartInflatesBeyondTheRatioLimit()
    {
        const int InflatedBytes = 9 * 1024 * 1024;
        string body = $"<w:p><w:r><w:t>{new string('a', InflatedBytes)}</w:t></w:r></w:p>";
        byte[] bytes = DocxBuilder.Standard(DocxBuilder.DocumentXml(body: body)).ToBytes();

        using var package = DocxPackage.Open(new MemoryStream(bytes));
        using XmlPart part = package.OpenMainPart();
        DocSightException ex = Assert.Throws<DocSightException>(() => Drain(part));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
        Assert.Contains("ratio", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OpenMainPart_ReadsAHighlyCompressedPartThatStaysBelowTheRatioThreshold()
    {
        string body = $"<w:p><w:r><w:t>{new string('a', 4 * 1024 * 1024)}</w:t></w:r></w:p>";
        byte[] bytes = DocxBuilder.Standard(DocxBuilder.DocumentXml(body: body)).ToBytes();

        using var package = DocxPackage.Open(new MemoryStream(bytes));
        using XmlPart part = package.OpenMainPart();
        Drain(part);
    }

    [Fact]
    public void OpenMainPart_ReadsALargePartThatCompressesBelowTheRatioLimit()
    {
        var random = new Random(7);
        var text = new StringBuilder();
        while (text.Length < 10 * 1024 * 1024)
        {
            text.Append(random.Next()).Append(' ');
        }

        byte[] bytes = DocxBuilder.Standard(DocxBuilder.DocumentXml(body: $"<w:p><w:r><w:t>{text}</w:t></w:r></w:p>")).ToBytes();

        using var package = DocxPackage.Open(new MemoryStream(bytes));
        using XmlPart part = package.OpenMainPart();
        Drain(part);
    }

    [Fact]
    public void OpenMainPart_ReportsADamagedCompressedPartAsInvalidPackage()
    {
        byte[] bytes = new DocxBuilder()
            .Add("word/document.xml", DocxBuilder.DocumentXml(body: new string('x', 2000)))
            .ToBytes();
        byte[] damaged = ReplaceWithDamagedDeflate(bytes);

        DocSightException ex = AssertOpenFails(damaged, DocSightErrorKind.InvalidPackage);

        Assert.IsAssignableFrom<InvalidDataException>(ex.InnerException);
    }

    [Fact]
    public void ReadRelationships_PropagatesALimitErrorFromTheRelationshipsPart()
    {
        byte[] bytes = DocxBuilder.Standard()
            .Add("word/_rels/document.xml.rels", $"<Relationships>{new string(' ', 10_000)}</Relationships>")
            .ToBytes();
        var limits = new DocxLimits { MaxAuxiliaryPartBytes = 1024 };

        using var package = DocxPackage.Open(new MemoryStream(bytes), limits);
        DocSightException ex = Assert.Throws<DocSightException>(() => package.ReadMainRelationships());

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
    }

    [Fact]
    public void ReadMainRelationships_ReturnsAnEmptyTableWhenThePartIsAbsent()
    {
        using var package = DocxPackage.Open(DocxBuilder.Standard().ToStream());

        RelationshipTable table = package.ReadMainRelationships();

        Assert.Equal(0, table.Count);
        Assert.False(table.IsIncomplete);
    }

    [Fact]
    public void ReadMainRelationships_ReadsTheRelationshipsOfTheMainPartWhereverItIs()
    {
        byte[] bytes = new DocxBuilder()
            .Add("_rels/.rels", DocxBuilder.PackageRelationshipsXml("word/main.xml"))
            .Add("word/main.xml", DocxBuilder.DocumentXml())
            .Add("word/_rels/main.xml.rels", """<Relationships><Relationship Id="rId9" Type="x/hyperlink" Target="https://example.com" TargetMode="External"/></Relationships>""")
            .ToBytes();

        using var package = DocxPackage.Open(new MemoryStream(bytes));
        RelationshipTable table = package.ReadMainRelationships();

        Assert.True(table.TryGet("rId9"u8, out Relationship relationship));
        Assert.Equal("https://example.com", Encoding.UTF8.GetString(relationship.Target));
    }

    // The entry data follows the 30-byte local header and the file name. Its first byte is a
    // deflate block header, and 0xFF selects the reserved block type 3, which no inflater accepts.
    private static byte[] ReplaceWithDamagedDeflate(byte[] zip)
    {
        byte[] copy = [.. zip];
        byte[] name = "word/document.xml"u8.ToArray();
        copy[copy.AsSpan().IndexOf(name) + name.Length] = 0xFF;
        return copy;
    }

    private sealed class NonSeekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    private sealed class CountingStream(MemoryStream inner) : Stream
    {
        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int read = inner.Read(buffer);
            BytesRead += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void Flush()
        {
        }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
