using System.IO.Compression;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Internal.Xml;
using DocSight.Tests.TestSupport;
using Xunit;

namespace DocSight.Tests.Package;

// Reading a second part of the package while the main part is open and half read (D10), and the budget end of the part stream (D17, review S5).
public sealed class DrawingPartReadingTests
{
    private static string Text(XmlPart part, int events = int.MaxValue)
    {
        var text = new StringBuilder();
        for (int i = 0; i < events && part.Read(); i++)
        {
            if (part.Lexer.Kind == Sight.Common.Xml.XmlTokenKind.Text)
            {
                text.Append(Encoding.UTF8.GetString(part.Lexer.Text));
            }
        }

        return text.ToString();
    }

    private static string MainXml() =>
        DocxBuilder.DocumentXml(body: string.Concat(Enumerable.Range(0, 3000).Select(static i => $"<w:p><w:r><w:t>main {i}</w:t></w:r></w:p>")));

    private static byte[] Package(CompressionLevel level) =>
        new DocxBuilder()
            .Add("_rels/.rels", DocxBuilder.PackageRelationshipsXml())
            .Add("word/document.xml", MainXml(), level)
            .Add("word/diagrams/data1.xml", "<d>" + string.Concat(Enumerable.Range(0, 2000).Select(static i => $"<t>second {i}</t>")) + "</d>", level)
            .ToBytes();

    [Theory]
    [InlineData(CompressionLevel.Optimal, false)]
    [InlineData(CompressionLevel.NoCompression, false)]
    [InlineData(CompressionLevel.Optimal, true)]
    [InlineData(CompressionLevel.NoCompression, true)]
    public void SecondPartIsReadToItsEndWhileTheMainPartIsHalfReadAndTheMainPartIsThenReadToItsEnd(CompressionLevel level, bool fromFile)
    {
        byte[] bytes = Package(level);
        string? file = fromFile ? Path.GetTempFileName() : null;
        try
        {
            if (file is not null)
            {
                File.WriteAllBytes(file, bytes);
            }

            var limits = new DocxLimits { LexerReadSize = 256 };
            using DocxPackage alone = Open(bytes, file, limits);
            using XmlPart reference = alone.OpenMainPart();
            string expectedMain = Text(reference);

            using DocxPackage package = Open(bytes, file, limits);
            using XmlPart main = package.OpenMainPart();
            string head = Text(main, events: 700);
            using (XmlPart second = package.OpenPart("word/diagrams/data1.xml")!)
            {
                Assert.EndsWith("second 1999", Text(second), StringComparison.Ordinal);
            }

            string tail = Text(main);

            Assert.Equal(expectedMain, head + tail);
        }
        finally
        {
            if (file is not null)
            {
                File.Delete(file);
            }
        }
    }

    private static DocxPackage Open(byte[] bytes, string? file, DocxLimits limits) =>
        file is null ? DocxPackage.Open(new MemoryStream(bytes), limits) : DocxPackage.Open(file, limits);

    private static LimitedPartStream Stream(byte[] zip, long maxBytes, long budget, out ZipArchive archive)
    {
        archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        ZipArchiveEntry entry = archive.GetEntry("p.bin")!;
        return new LimitedPartStream(entry.Open(), entry, maxBytes, new DocxLimits(), budget);
    }

    private static byte[] Zip(int length) => new DocxBuilder().Add("p.bin", new byte[length]).ToBytes();

    private static int Drain(Stream stream)
    {
        byte[] buffer = new byte[1000];
        int total = 0;
        int read;
        while ((read = stream.Read(buffer)) > 0)
        {
            total += read;
        }

        return total;
    }

    [Fact]
    public void PartStreamEndsAtTheBudgetAndStaysEnded()
    {
        using LimitedPartStream stream = Stream(Zip(10_000), maxBytes: 1 << 20, budget: 2500, out ZipArchive archive);
        using (archive)
        {
            Assert.Equal(2500, Drain(stream));
            Assert.True(stream.BudgetEnded);
            Assert.Equal(2500, stream.BytesRead);
            Assert.Equal(0, stream.Read(new byte[10]));
        }
    }

    [Fact]
    public void PartStreamThatFitsTheBudgetExactlyHasNotEndedAtTheBudget()
    {
        using LimitedPartStream stream = Stream(Zip(2500), maxBytes: 1 << 20, budget: 2500, out ZipArchive archive);
        using (archive)
        {
            Assert.Equal(2500, Drain(stream));
            Assert.False(stream.BudgetEnded);
            Assert.Equal(2500, stream.BytesRead);
        }
    }

    [Fact]
    public void PartStreamAboveTheSizeLimitStillFailsWhenTheBudgetIsLarger()
    {
        using LimitedPartStream stream = Stream(Zip(10_000), maxBytes: 4000, budget: 1 << 30, out ZipArchive archive);
        using (archive)
        {
            DocSightException error = Assert.Throws<DocSightException>(() => Drain(stream));

            Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
        }
    }

    [Fact]
    public void DrawingIsChargedTheBytesInflatedAndNotTheSizeTheZipDirectoryDeclares()
    {
        // The entry declares 1 GiB and holds 3 MiB, so a charge by the declared size would end the budget at once. A comment that long makes the reader inflate all of it.
        // (When the declared size is too small, System.IO.Compression ends the stream at that size, so the part cannot inflate past it.)
        byte[] xml = Encoding.UTF8.GetBytes("<d><!--" + new string('x', 3 * 1024 * 1024) + "--></d>");
        using var deflated = new MemoryStream();
        using (var deflate = new DeflateStream(deflated, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(xml);
        }

        byte[] zip = RawZip.Write(
        [
            ("_rels/.rels", Encoding.UTF8.GetBytes(DocxBuilder.PackageRelationshipsXml()), false, 0),
            ("word/document.xml", Encoding.UTF8.GetBytes(DocxBuilder.DocumentXml()), false, 0),
            ("word/diagrams/data1.xml", deflated.ToArray(), true, 1 << 30),
        ]);
        using DocxPackage package = DocxPackage.Open(new MemoryStream(zip), new DocxLimits { RatioCheckThresholdBytes = long.MaxValue });
        using var source = new DrawingPartSource(package);
        long before = source.Remaining;
        var relationship = new Relationship(RelationshipKind.DiagramData, isExternal: false, "diagrams/data1.xml"u8);

        OoxmlReader reader = source.Open("word/document.xml", in relationship)!;
        while (reader.Read())
        {
        }

        source.Close();

        Assert.Equal(xml.Length, before - source.Remaining);
    }
}
