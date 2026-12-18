using System.Text;
using Sight.Common.Hashing;
using Sight.Common.Images;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.ImagePackage;

namespace DocSight.Tests.Package;

// DocxDocument: the list of images, the lookup by Markdown destination, and the copy of image bytes.
public sealed class DocxDocumentTests
{
    private const long SixteenMiB = 16L * 1024 * 1024;

    private static DocxDocument Open(ImagePackage package) => DocxDocument.Open(package.ToStream());

    private static string[] Names(DocxDocument document) => [.. document.GetImages().Select(static image => image.PartName)];

    private static byte[] Copy(DocxDocument document, DocxImage image, long maxBytes = SixteenMiB)
    {
        using var output = new MemoryStream();
        long written = document.CopyImageTo(image, output, maxBytes);
        Assert.Equal(output.Length, written);
        return output.ToArray();
    }

    private static DocxImage Get(DocxDocument document, string path)
    {
        Assert.True(document.TryGetImage(path, out DocxImage? image), path);
        return image;
    }

    // A package with one image relationship from the main part to word/media/image1.png.
    private static ImagePackage OneImage(string name = "word/media/image1.png") =>
        new ImagePackage().Image(MainPart, "rIdImg", "/" + name).Entry(name);

    // ---- The list ----

    [Fact]
    public void GetImages_ListsTheImagesOfEveryOwnerPartInOwnerOrder()
    {
        // The owner relationships come in an order unlike the order of the list, which follows the kind of owner.
        ImagePackage package = new ImagePackage()
            .Owner("comments", "comments.xml", StoryXml.CommentsPart())
            .Owner("endnotes", "endnotes.xml", NotesXml.Endnotes())
            .Owner("footer", "footer1.xml", StoryXml.Footer())
            .Owner("footnotes", "footnotes.xml", NotesXml.Footnotes())
            .Owner("header", "header1.xml", StoryXml.Header())
            .Image("word/comments.xml", "rId1", "media/comment.png")
            .Image("word/endnotes.xml", "rId1", "media/endnote.png")
            .Image("word/footer1.xml", "rId1", "media/footer.png")
            .Image("word/footnotes.xml", "rId1", "media/footnote.png")
            .Image("word/header1.xml", "rId1", "media/header.png")
            .Image(MainPart, "rIdMain", "media/main.png");
        foreach (string name in new[] { "main", "header", "footer", "footnote", "endnote", "comment" })
        {
            package.Entry($"word/media/{name}.png");
        }

        using DocxDocument document = Open(package);

        Assert.Equal(
            ["word/media/main.png", "word/media/header.png", "word/media/footer.png", "word/media/footnote.png", "word/media/endnote.png", "word/media/comment.png"],
            Names(document));
        foreach (DocxImage image in document.GetImages())
        {
            Assert.Equal(BytesOf(image.PartName), Copy(document, image));
        }
    }

    [Fact]
    public void GetImages_KeepsTheRelationshipOrderAndTheFirstRelationshipToAPart()
    {
        ImagePackage package = new ImagePackage()
            .Owner("header", "header1.xml", StoryXml.Header())
            .Image(MainPart, "rId1", "media/b.png")
            .Image(MainPart, "rId2", "media/a.png")
            .Image(MainPart, "rId3", "media/b.png")
            .Image("word/header1.xml", "rId1", "media/a.png")
            .Image("word/header1.xml", "rId2", "../word/media/c.png")
            .Entry("word/media/a.png").Entry("word/media/b.png").Entry("word/media/c.png");

        using DocxDocument document = Open(package);

        Assert.Equal(["word/media/b.png", "word/media/a.png", "word/media/c.png"], Names(document));
    }

    [Fact]
    public void GetImages_ReturnsTheSameListOnEveryCall()
    {
        using DocxDocument document = Open(OneImage());

        Assert.Same(document.GetImages(), document.GetImages());
    }

    [Fact]
    public void GetImages_ListsNothingForADocumentWithoutImages()
    {
        using DocxDocument document = Open(new ImagePackage());

        Assert.Empty(document.GetImages());
    }

    [Fact]
    public void GetImages_LeavesOutExternalDanglingAndNonImageRelationships()
    {
        ImagePackage package = new ImagePackage()
            .Image(MainPart, "rIdExternal", "https://example.com/pic.png", external: true)
            .Image(MainPart, "rIdDangling", "media/missing.png")
            .Image(MainPart, "rIdEscape", "../../evil.png")
            .Image(MainPart, "rIdEmpty", "")
            .Relationship(MainPart, "rIdChart", Md.RelationshipNamespace + "/chart", "media/chart.png", external: false)
            .Relationship(MainPart, "rIdOle", Md.RelationshipNamespace + "/oleObject", "embeddings/ole.bin", external: false)
            .Image(MainPart, "rIdGood", "media/good.png")
            .Entry("word/media/chart.png").Entry("word/embeddings/ole.bin").Entry("evil.png").Entry("word/media/good.png");

        using DocxDocument document = Open(package);

        Assert.Equal(["word/media/good.png"], Names(document));
    }

    [Theory]
    [InlineData("document.xml")]
    [InlineData("/[Content_Types].xml")]
    [InlineData("_rels/document.xml.rels")]
    [InlineData("/_rels/.rels")]
    [InlineData("media/image1.XML")]
    [InlineData("media/a.Rels")]
    public void MD_LNK_05_GetImagesLeavesOutXmlAndRelsPartsThatARelationshipLabelsAsImages(string target)
    {
        ImagePackage package = new ImagePackage()
            .Image(MainPart, "rIdBad", target)
            .Entry("[Content_Types].xml").Entry("word/media/image1.XML").Entry("word/media/a.Rels");

        using DocxDocument document = Open(package);

        Assert.Empty(document.GetImages());
        Assert.False(document.TryGetImage("word/document.xml", out _));
    }

    [Fact]
    public void GetImages_ListsImagesOfHeadersAndCommentsWhateverOptionsAConversionUses()
    {
        ImagePackage package = new ImagePackage()
            .Owner("header", "header1.xml", StoryXml.Header())
            .Owner("comments", "comments.xml", StoryXml.CommentsPart())
            .Image("word/header1.xml", "rId1", "media/h.png")
            .Image("word/comments.xml", "rId1", "media/c.png")
            .Entry("word/media/h.png").Entry("word/media/c.png");

        using DocxDocument document = Open(package);

        Assert.Equal(["word/media/h.png", "word/media/c.png"], Names(document));
    }

    [Fact]
    public void MD_LIM_09_GetImagesLeavesOutTheHeadersAndFootersAfterTheStoryBudget()
    {
        // Each header relationships part is about 300 bytes. The budget allows the first one only.
        ImagePackage package = new ImagePackage();
        for (int i = 1; i <= 3; i++)
        {
            package.Owner("header", $"header{i}.xml", StoryXml.Header())
                .Image($"word/header{i}.xml", "rId1", $"media/h{i}.png")
                .Entry($"word/media/h{i}.png");
        }

        package.Owner("footnotes", "footnotes.xml", NotesXml.Footnotes()).Image("word/footnotes.xml", "rId1", "media/fn.png").Entry("word/media/fn.png");
        using DocxDocument unlimited = Open(package);
        using DocxDocument limited = DocxDocument.Open(package.ToStream(), new DocxLimits { MaxStoryPartBytes = 400 });

        Assert.Equal(["word/media/h1.png", "word/media/h2.png", "word/media/h3.png", "word/media/fn.png"], Names(unlimited));
        Assert.Equal(["word/media/h1.png", "word/media/fn.png"], Names(limited));
    }

    [Fact]
    public void GetImages_ThrowsLimitExceededWhenTheMainRelationshipsPartPassesTheLimit()
    {
        // The package relationships part stays under the limit, so the document opens.
        ImagePackage package = OneImage();
        for (int i = 0; i < 30; i++)
        {
            package.Image(MainPart, $"rIdMore{i}", "media/image1.png");
        }

        using DocxDocument document = DocxDocument.Open(package.ToStream(), new DocxLimits { MaxAuxiliaryPartBytes = 1000 });

        DocSightException error = Assert.Throws<DocSightException>(() => document.GetImages());

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    [Fact]
    public void GetImages_KeepsEntriesWhoseNamesDifferOnlyInCaseApartWithTheirOwnBytes()
    {
        ImagePackage package = new ImagePackage()
            .Image(MainPart, "rId1", "media/A.png")
            .Image(MainPart, "rId2", "media/a.png")
            .Entry("word/media/A.png").Entry("word/media/a.png");

        using DocxDocument document = Open(package);

        Assert.Equal(["word/media/A.png", "word/media/a.png"], Names(document));
        Assert.Equal(BytesOf("word/media/A.png"), Copy(document, Get(document, "word/media/A.png")));
        Assert.Equal(BytesOf("word/media/a.png"), Copy(document, Get(document, "word/media/a.png")));
    }

    [Fact]
    public void GetImages_NamesAnEntryWithBackslashesWithSlashes()
    {
        ImagePackage package = new ImagePackage().Image(MainPart, "rId1", "media/b.png").Entry("word\\media\\b.png");

        using DocxDocument document = Open(package);
        DocxImage image = Assert.Single(document.GetImages());

        Assert.Equal("word/media/b.png", image.PartName);
        Assert.Equal(BytesOf("word\\media\\b.png"), Copy(document, image));
    }

    [Theory]
    [InlineData("word/media/x.png", "image/png")]
    [InlineData("word/media/x.PNG", "image/png")]
    [InlineData("word/media/x.jpg", "image/jpeg")]
    [InlineData("word/media/x.jpeg", "image/jpeg")]
    [InlineData("word/media/x.gif", "image/gif")]
    [InlineData("word/media/x.bmp", "image/bmp")]
    [InlineData("word/media/x.tif", "image/tiff")]
    [InlineData("word/media/x.tiff", "image/tiff")]
    [InlineData("word/media/x.webp", "image/webp")]
    [InlineData("word/media/x.svg", "image/svg+xml")]
    [InlineData("word/media/x.emf", "image/emf")]
    [InlineData("word/media/x.wmf", "image/wmf")]
    [InlineData("word/media/x.wdp", "image/vnd.ms-photo")]
    [InlineData("word/media/x.bin", "application/octet-stream")]
    [InlineData("word/media/x", "application/octet-stream")]
    [InlineData("word/media.png/x", "application/octet-stream")]
    [InlineData("word/media/x.png.exe", "application/octet-stream")]
    public void ContentType_ComesFromTheExtensionOfThePartName(string name, string contentType)
    {
        using DocxDocument document = Open(OneImage(name));

        Assert.Equal(contentType, Assert.Single(document.GetImages()).ContentType);
    }

    // ---- TryGetImage ----

    [Theory]
    [InlineData("word/document.xml")]
    [InlineData("[Content_Types].xml")]
    [InlineData("../word/media/image1.png")]
    [InlineData("word/../word/media/image1.png")]
    [InlineData("/word/media/image1.png")]
    [InlineData("https://cdn.example.com/doc/word/media/image1.png")]
    [InlineData("")]
    [InlineData("WORD/MEDIA/IMAGE1.PNG")]
    [InlineData("word/media/image1.png ")]
    [InlineData("<word/media/image1.png>")]
    [InlineData("word%2Fmedia%2Fimage1.png")]
    [InlineData("word\\media\\image1.png")]
    public void TryGetImage_RefusesAnyTextOtherThanAPartNameOrItsDestination(string path)
    {
        using DocxDocument document = Open(OneImage().Entry("[Content_Types].xml"));

        Assert.False(document.TryGetImage(path, out DocxImage? image));
        Assert.Null(image);
        Assert.True(document.TryGetImage("word/media/image1.png", out _));
    }

    [Fact]
    public void TryGetImage_ThrowsForANullPath()
    {
        using DocxDocument document = Open(OneImage());

        Assert.Throws<ArgumentNullException>(() => document.TryGetImage(null!, out _));
    }

    [Theory]
    [InlineData("word/media/my image.png", "<word/media/my image.png>")]
    [InlineData("word/media/a(1).png", "<word/media/a(1).png>")]
    [InlineData("word/media/a<b.png", "word/media/a%3Cb.png")]
    [InlineData("word/media/a|b.png", "word/media/a%7Cb.png")]
    [InlineData("word/media/a b<c.png", "<word/media/a b%3Cc.png>")]
    [InlineData("word/media/b&amp;c.png", "word/media/b&amp;amp;c.png")]
    public void MD_LNK_02_TryGetImageAcceptsThePartNameAndTheDestinationThatTheMarkdownWrites(string name, string destination)
    {
        byte[] docx = new ImagePackage(Md.P(ImageXml.PicRun(null))).Image(MainPart, "rIdImg", "/" + name.Replace("%", "%25", StringComparison.Ordinal)).Entry(name).ToBytes();

        Assert.Equal($"![]({destination})\n", Md.Convert(docx));
        using DocxDocument document = DocxDocument.Open(new MemoryStream(docx));
        Assert.Same(Get(document, name), Get(document, destination));
        if (destination.StartsWith('<'))
        {
            Assert.Same(Get(document, name), Get(document, destination[1..^1]));
        }

        Assert.Equal(BytesOf(name), Copy(document, Get(document, destination)));
    }

    [Fact]
    public void TryGetImage_RefusesTextThatNamesTwoImages()
    {
        // The destination of "a<b.png" is "a%3Cb.png", which is also the part name of the second image.
        ImagePackage package = new ImagePackage()
            .Image(MainPart, "rId1", "media/a<b.png")
            .Image(MainPart, "rId2", "media/a%253Cb.png")
            .Entry("word/media/a<b.png").Entry("word/media/a%3Cb.png");

        using DocxDocument document = Open(package);

        Assert.Equal(["word/media/a<b.png", "word/media/a%3Cb.png"], Names(document));
        Assert.False(document.TryGetImage("word/media/a%3Cb.png", out _));
        Assert.Equal(BytesOf("word/media/a<b.png"), Copy(document, Get(document, "word/media/a<b.png")));
    }

    // ---- Copy ----

    [Fact]
    public void CopyImageTo_RefusesAnImageWhoseDeclaredSizePassesTheCapBeforeWriting()
    {
        ImagePackage package = new ImagePackage().Image(MainPart, "rId1", "media/big.png").Entry("word/media/big.png", new byte[1000]);
        using DocxDocument document = Open(package);
        DocxImage image = Get(document, "word/media/big.png");
        using var output = new MemoryStream();

        DocSightException error = Assert.Throws<DocSightException>(() => document.CopyImageTo(image, output, maxBytes: 999));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
        Assert.Equal(0, output.Length);
        Assert.Equal(1000, Copy(document, image, maxBytes: 1000).Length);
    }

    [Fact]
    public void CopyImageTo_RefusesAnImageWhoseOverstatedSizePassesTheCapBeforeInflating()
    {
        byte[] docx = LyingPackage(content: new byte[10], declaredLength: 5000);
        using DocxDocument document = DocxDocument.Open(new MemoryStream(docx));
        DocxImage image = Get(document, "word/media/image1.png");
        using var output = new MemoryStream();

        DocSightException error = Assert.Throws<DocSightException>(() => document.CopyImageTo(image, output, maxBytes: 1000));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void CopyImageTo_ThrowsInvalidPackageWhenTheDirectoryOverstatesTheSizeUnderTheCap()
    {
        byte[] content = new byte[10];
        byte[] docx = LyingPackage(content, declaredLength: 5000, Crc32.Append(0, content));
        using DocxDocument document = DocxDocument.Open(new MemoryStream(docx));
        DocxImage image = Get(document, "word/media/image1.png");

        DocSightException error = Assert.Throws<DocSightException>(() => document.CopyImageTo(image, new MemoryStream(), maxBytes: 10_000));

        Assert.Equal(DocSightErrorKind.InvalidPackage, error.Kind);
    }

    [Fact]
    public void CopyImageTo_ThrowsInvalidPackageWhenTheDirectoryUnderstatesTheSize()
    {
        // System.IO.Compression ends the entry stream at the declared size, so only 10 of the 3 MiB reach the caller, and their CRC-32 is not
        // the one that the directory declares for the whole content.
        byte[] content = new byte[3 * 1024 * 1024];
        Random.Shared.NextBytes(content);
        byte[] docx = LyingPackage(content, declaredLength: 10, Crc32.Append(0, content));
        using DocxDocument document = DocxDocument.Open(new MemoryStream(docx));
        DocxImage image = Get(document, "word/media/image1.png");
        using var output = new MemoryStream();

        DocSightException error = Assert.Throws<DocSightException>(() => document.CopyImageTo(image, output, maxBytes: 1024));

        Assert.Equal(DocSightErrorKind.InvalidPackage, error.Kind);
        Assert.Equal(10, output.Length);
    }

    [Fact]
    public async Task CopyImageTo_ThrowsInvalidPackageForAStoredEntryWhoseBytesDoNotMatchItsChecksum()
    {
        byte[] content = Encoding.UTF8.GetBytes("the bytes of the image");
        byte[] corrupted = [.. content];
        corrupted[3] ^= 0x20;
        byte[] docx = RawZip.Write(
        [
            ("_rels/.rels", Encoding.UTF8.GetBytes(DocxBuilder.PackageRelationshipsXml()), false, 0, 0u),
            ("word/document.xml", Encoding.UTF8.GetBytes(DocxBuilder.DocumentXml()), false, 0, 0u),
            ("word/_rels/document.xml.rels", Encoding.UTF8.GetBytes(ImageXml.Rels(("rId1", "media/image1.png", false))), false, 0, 0u),
            ("word/media/image1.png", corrupted, false, 0, Crc32.Append(0, content)),
        ]);
        using DocxDocument document = DocxDocument.Open(new MemoryStream(docx));
        DocxImage image = Get(document, "word/media/image1.png");

        Assert.Equal(DocSightErrorKind.InvalidPackage, Assert.Throws<DocSightException>(() => document.CopyImageTo(image, new MemoryStream())).Kind);
        DocSightException error = await Assert.ThrowsAsync<DocSightException>(
            async () => await document.CopyImageToAsync(image, new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(DocSightErrorKind.InvalidPackage, error.Kind);
    }

    [Theory]
    [InlineData(long.MaxValue)]
    [InlineData(long.MaxValue - 1)]
    [InlineData(1001)]
    [InlineData(1000)]
    public async Task CopyImageTo_CopiesTheWholeImageUnderAnyCapFromItsSizeUp(long maxBytes)
    {
        byte[] bytes = new byte[1000];
        Random.Shared.NextBytes(bytes);
        using DocxDocument document = Open(new ImagePackage().Image(MainPart, "rId1", "media/a.png").Entry("word/media/a.png", bytes));
        DocxImage image = Get(document, "word/media/a.png");
        using var output = new MemoryStream();

        Assert.Equal(bytes, Copy(document, image, maxBytes));
        Assert.Equal(1000, await document.CopyImageToAsync(image, output, maxBytes, TestContext.Current.CancellationToken));
        Assert.Equal(bytes, output.ToArray());
    }

    [Theory]
    [InlineData(0, long.MaxValue, 81920)]
    [InlineData(long.MaxValue - 10, long.MaxValue, 11)]
    [InlineData(0, 100, 101)]
    [InlineData(100, 100, 1)]
    public void ReadSize_AsksForOneByteMoreThanTheCapAllowsWithoutOverflow(long total, long maxBytes, int expected)
    {
        Assert.Equal(expected, ImageCopy.ReadSize(total, maxBytes));
    }

    [Fact]
    public void Crc32_MatchesTheChecksumOfTheZipDirectory()
    {
        byte[] bytes = new byte[100_003];
        new Random(7).NextBytes(bytes);
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(DocxBuilder.Standard(Md.DocumentXml("<w:p/>")).Add("x.bin", bytes).ToBytes()));

        Assert.Equal(0xCBF43926u, Crc32.Append(0, "123456789"u8));
        Assert.Equal(zip.GetEntry("x.bin")!.Crc32, Crc32.Append(Crc32.Append(0, bytes.AsSpan(0, 5)), bytes.AsSpan(5)));
        Assert.Equal(0u, Crc32.Append(0, []));
    }

    [Fact]
    public void Copy_StopsWithLimitExceededWhenTheInflatedBytesPassTheCap()
    {
        // The guard that does not depend on the declared size: a source with more bytes than the cap.
        using var source = new MemoryStream(new byte[200_000]);
        using var output = new MemoryStream();

        DocSightException error = Assert.Throws<DocSightException>(() => ImageCopy.Copy(source, output, maxBytes: 100_000, 200_000, 0));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
        Assert.True(output.Length <= 100_000);
        Assert.True(source.Position <= 100_001 + 81920);
    }

    [Fact]
    public async Task CopyAsync_StopsWithLimitExceededWhenTheInflatedBytesPassTheCap()
    {
        using var source = new MemoryStream(new byte[200_000]);
        using var output = new MemoryStream();

        DocSightException error = await Assert.ThrowsAsync<DocSightException>(
            async () => await ImageCopy.CopyAsync(source, output, maxBytes: 100_000, 200_000, 0, TestContext.Current.CancellationToken));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
        Assert.True(output.Length <= 100_000);
    }

    [Fact]
    public void Copy_WritesASourceOfExactlyTheCap()
    {
        byte[] bytes = new byte[100_000];
        using var source = new MemoryStream(bytes);
        using var output = new MemoryStream();

        Assert.Equal(100_000, ImageCopy.Copy(source, output, maxBytes: 100_000, 100_000, Crc32.Append(0, bytes)));
    }

    [Fact]
    public void CopyImageTo_ThrowsInvalidPackageForADamagedEntry()
    {
        byte[] damaged = RawZip.DeflateThenDamage(Encoding.UTF8.GetBytes(new string('x', 1000)));
        byte[] docx = RawZip.Write(
        [
            ("_rels/.rels", Encoding.UTF8.GetBytes(DocxBuilder.PackageRelationshipsXml()), false, 0),
            ("word/document.xml", Encoding.UTF8.GetBytes(DocxBuilder.DocumentXml()), false, 0),
            ("word/_rels/document.xml.rels", Encoding.UTF8.GetBytes(ImageXml.Rels(("rId1", "media/image1.png", false))), false, 0),
            ("word/media/image1.png", damaged, true, 4000),
        ]);
        using DocxDocument document = DocxDocument.Open(new MemoryStream(docx));
        DocxImage image = Get(document, "word/media/image1.png");

        DocSightException error = Assert.Throws<DocSightException>(() => document.CopyImageTo(image, new MemoryStream()));

        Assert.Equal(DocSightErrorKind.InvalidPackage, error.Kind);
    }

    [Fact]
    public void CopyImageTo_ThrowsForAnImageOfAnotherDocument()
    {
        using DocxDocument first = Open(OneImage());
        using DocxDocument second = Open(OneImage());
        DocxImage image = Get(first, "word/media/image1.png");

        ArgumentException error = Assert.Throws<ArgumentException>(() => second.CopyImageTo(image, new MemoryStream()));

        Assert.Equal("image", error.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task CopyImageTo_ThrowsForACapThatIsNotPositive(long maxBytes)
    {
        using DocxDocument document = Open(OneImage());
        DocxImage image = Get(document, "word/media/image1.png");

        Assert.Throws<ArgumentOutOfRangeException>(() => document.CopyImageTo(image, new MemoryStream(), maxBytes));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await document.CopyImageToAsync(image, new MemoryStream(), maxBytes, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void CopyImageTo_ThrowsForNullArguments()
    {
        using DocxDocument document = Open(OneImage());

        Assert.Throws<ArgumentNullException>(() => document.CopyImageTo(null!, new MemoryStream()));
        Assert.Throws<ArgumentNullException>(() => document.CopyImageTo(Get(document, "word/media/image1.png"), null!));
    }

    [Fact]
    public async Task CopyImageToAsync_WritesTheSameBytesAsTheSynchronousCopy()
    {
        using DocxDocument document = Open(OneImage());
        DocxImage image = Get(document, "word/media/image1.png");
        using var output = new MemoryStream();

        long written = await document.CopyImageToAsync(image, output, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(written, output.Length);
        Assert.Equal(Copy(document, image), output.ToArray());
    }

    [Fact]
    public async Task CopyImageToAsync_StopsWhenTheTokenIsCanceled()
    {
        byte[] large = new byte[1024 * 1024];
        Random.Shared.NextBytes(large);
        using DocxDocument document = Open(new ImagePackage().Image(MainPart, "rId1", "media/large.png").Entry("word/media/large.png", large));
        DocxImage image = Get(document, "word/media/large.png");
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        using var midway = new CancellationTokenSource();
        await using var output = new CallbackStream(midway.Cancel);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await document.CopyImageToAsync(image, new MemoryStream(), cancellationToken: canceled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await document.CopyImageToAsync(image, output, cancellationToken: midway.Token));
        Assert.True(output.Length < large.Length);

        // The document stays usable after a canceled copy.
        Assert.Equal(large, Copy(document, image));
    }

    // ---- Opening and disposal ----

    [Fact]
    public async Task OpenAsync_CopiesAStreamThatCannotSeek()
    {
        await using var input = new NonSeekableStream(OneImage().ToBytes());

        await using DocxDocument document = await DocxDocument.OpenAsync(input, TestContext.Current.CancellationToken);

        Assert.Equal(BytesOf("word/media/image1.png"), Copy(document, Get(document, "word/media/image1.png")));
    }

    [Fact]
    public void Open_ThrowsForAStreamThatCannotSeek()
    {
        using var input = new NonSeekableStream(OneImage().ToBytes());

        Assert.Throws<InvalidOperationException>(() => DocxDocument.Open(input));
    }

    [Fact]
    public async Task OpenAsync_RefusesAStreamThatCannotSeekAndPassesTheBufferLimit()
    {
        await using var input = new NonSeekableStream(OneImage().ToBytes());

        DocSightException error = await Assert.ThrowsAsync<DocSightException>(
            () => DocxDocument.OpenAsync(input, new DocxLimits { MaxBufferedInputBytes = 100 }, TestContext.Current.CancellationToken));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    [Fact]
    public void Open_FailsAsAConversionFailsForAFileThatIsNotAWordDocument()
    {
        using var notZip = new MemoryStream(Encoding.UTF8.GetBytes("plain text"));
        using var encrypted = new MemoryStream(DocxBuilder.CompoundFile("EncryptedPackage"));

        Assert.Equal(DocSightErrorKind.InvalidPackage, Assert.Throws<DocSightException>(() => DocxDocument.Open(notZip)).Kind);
        Assert.Equal(DocSightErrorKind.Encrypted, Assert.Throws<DocSightException>(() => DocxDocument.Open(encrypted)).Kind);
    }

    [Fact]
    public void Dispose_LeavesTheCallersStreamOpen()
    {
        using MemoryStream input = OneImage().ToStream();

        DocxDocument document = DocxDocument.Open(input);
        document.Dispose();
        document.Dispose();

        Assert.True(input.CanRead);
        Assert.Throws<ObjectDisposedException>(() => document.GetImages());
    }

    [Fact]
    public async Task Dispose_ClosesTheFileThatTheDocumentOpened()
    {
        using var file = new TempFile(OneImage().ToBytes());

        DocxDocument document = DocxDocument.Open(file.Path);
        Assert.Throws<IOException>(() => new FileStream(file.Path, FileMode.Open, FileAccess.Write, FileShare.None).Dispose());
        document.Dispose();
        new FileStream(file.Path, FileMode.Open, FileAccess.Write, FileShare.None).Dispose();

        DocxDocument asyncDocument = await DocxDocument.OpenAsync(file.Path, TestContext.Current.CancellationToken);
        await asyncDocument.DisposeAsync();
        new FileStream(file.Path, FileMode.Open, FileAccess.Write, FileShare.None).Dispose();
    }

    // ---- Concurrency ----

    [Fact]
    public async Task CopyImageTo_ThrowsForASecondCallWhileAStreamBackedCopyRuns()
    {
        using DocxDocument document = Open(OneImage());
        DocxImage image = Get(document, "word/media/image1.png");
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var blocking = new CallbackStream(() =>
        {
            entered.Set();
            release.Wait(TestContext.Current.CancellationToken);
        });

        Task first = Task.Run(() => document.CopyImageTo(image, blocking), TestContext.Current.CancellationToken);
        entered.Wait(TestContext.Current.CancellationToken);
        try
        {
            Assert.Throws<InvalidOperationException>(() => document.CopyImageTo(image, new MemoryStream()));
        }
        finally
        {
            release.Set();
        }

        await first;
        Assert.Equal(BytesOf("word/media/image1.png"), Copy(document, image));
    }

    [Fact]
    public async Task CopyImageTo_CopiesConcurrentlyFromAFileBackedDocument()
    {
        (byte[] docx, Dictionary<string, byte[]> expected) = ManyImages();
        using var file = new TempFile(docx);
        using DocxDocument document = DocxDocument.Open(file.Path);

        await AssertConcurrentCopies(document, expected);
    }

    [Fact]
    public async Task CopyImageTo_CopiesConcurrentlyFromACallersFileStreamThatSharesNothing()
    {
        (byte[] docx, Dictionary<string, byte[]> expected) = ManyImages();
        using var file = new TempFile(docx);
        await using FileStream stream = File.Open(file.Path, FileMode.Open);
        using DocxDocument document = DocxDocument.Open(stream);

        await AssertConcurrentCopies(document, expected);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task CopyImageTo_CopiesConcurrentlyFromAFileStreamMadeFromAHandle()
    {
        (byte[] docx, Dictionary<string, byte[]> expected) = ManyImages();
        using var file = new TempFile(docx);
        await using var stream = new FileStream(File.OpenHandle(file.Path), FileAccess.Read);
        using DocxDocument document = DocxDocument.Open(stream);

        await AssertConcurrentCopies(document, expected);
    }

    [Fact]
    public void CopyImageTo_ReadsTheFileThatTheDocumentOpenedAfterThePathIsReplaced()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows does not delete a file that is open.");
        using var file = new TempFile(OneImage().ToBytes());
        using DocxDocument document = DocxDocument.Open(file.Path);
        DocxImage image = Get(document, "word/media/image1.png");

        File.Delete(file.Path);
        File.WriteAllBytes(file.Path, OneImage().Entry("word/media/other.png").ToBytes());

        Assert.Equal(BytesOf("word/media/image1.png"), Copy(document, image));
    }

    [Fact]
    public void GetImages_LeavesOutAnOwnerWhoseRelationshipsPartPassesTheLimitWhereAConversionSucceeds()
    {
        // The comments relationships part is larger than the limit, and the main one is not. A conversion with the default options does not
        // read the comments part, so it succeeds, and the list must not fail either.
        ImagePackage package = OneImage().Owner("comments", "comments.xml", StoryXml.CommentsPart()).Entry("word/media/c.png");
        for (int i = 0; i < 40; i++)
        {
            package.Image("word/comments.xml", $"rId{i}", "media/c.png");
        }

        var limits = new DocxLimits { MaxAuxiliaryPartBytes = 2000 };
        byte[] docx = package.ToBytes();
        using DocxDocument document = DocxDocument.Open(new MemoryStream(docx), limits);

        Assert.Equal(["word/media/image1.png"], Names(document));
        Assert.Equal("", Md.Convert(docx, new DocxMarkdownOptions { Limits = limits }));
    }

    [Fact]
    public void GetImages_LeavesOutANotesPartWhoseRelationshipsPartPassesTheLimit()
    {
        // A conversion fails on this part, so its images are in no Markdown. The list leaves them out instead of failing.
        ImagePackage package = OneImage().Owner("footnotes", "footnotes.xml", NotesXml.Footnotes()).Entry("word/media/n.png");
        for (int i = 0; i < 40; i++)
        {
            package.Image("word/footnotes.xml", $"rId{i}", "media/n.png");
        }

        using DocxDocument document = DocxDocument.Open(package.ToStream(), new DocxLimits { MaxAuxiliaryPartBytes = 2000 });

        Assert.Equal(["word/media/image1.png"], Names(document));
    }

    [Fact]
    public void TryGetImage_RefusesAPartNameThatTwoEntriesShare()
    {
        // Another zip reader can take either entry for word/media/x.png.
        ImagePackage package = new ImagePackage()
            .Image(MainPart, "rId1", "media/x.png")
            .Image(MainPart, "rId2", "media/y.png")
            .Entry("word/media/x.png").Entry("word\\media\\x.png").Entry("word/media/y.png");

        using DocxDocument document = Open(package);

        Assert.Equal(["word/media/x.png", "word/media/y.png"], Names(document));
        Assert.False(document.TryGetImage("word/media/x.png", out _));
        Assert.True(document.TryGetImage("word/media/y.png", out _));
    }

    [Theory]
    [InlineData("/C:/x.png", "C:/x.png")]
    [InlineData("media/a:b.png", "word/media/a:b.png")]
    public void MD_LNK_05_GetImagesLeavesOutAPartNameWithAColon(string target, string part)
    {
        using DocxDocument document = Open(new ImagePackage().Image(MainPart, "rId1", target).Entry(part));

        Assert.Empty(document.GetImages());
        Assert.False(document.TryGetImage(part, out _));
    }

    [Fact]
    public void GetImages_ReadsAgainAfterAFirstCallThatFailed()
    {
        ImagePackage package = OneImage();
        for (int i = 0; i < 30; i++)
        {
            package.Image(MainPart, $"rIdMore{i}", "media/image1.png");
        }

        using DocxDocument document = DocxDocument.Open(package.ToStream(), new DocxLimits { MaxAuxiliaryPartBytes = 1000 });

        Assert.Throws<DocSightException>(() => document.GetImages());
        Assert.Throws<DocSightException>(() => document.GetImages());
    }

    [Fact]
    public async Task Dispose_IsSafeToCallFromSeveralThreads()
    {
        using var file = new TempFile(OneImage().ToBytes());
        DocxDocument document = DocxDocument.Open(file.Path);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(
            async () =>
            {
                if (i % 2 == 0)
                {
                    document.Dispose();
                }
                else
                {
                    await document.DisposeAsync();
                }
            },
            TestContext.Current.CancellationToken)));

        Assert.Throws<ObjectDisposedException>(() => document.GetImages());
    }

    private static (byte[] Docx, Dictionary<string, byte[]> Expected) ManyImages()
    {
        ImagePackage package = new();
        var expected = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        for (int i = 0; i < 8; i++)
        {
            byte[] bytes = new byte[200_000 + i];
            new Random(i).NextBytes(bytes);
            string name = $"word/media/image{i}.png";
            package.Image(MainPart, $"rId{i}", "/" + name).Entry(name, bytes);
            expected[name] = bytes;
        }

        return (package.ToBytes(), expected);
    }

    private static async Task AssertConcurrentCopies(DocxDocument document, Dictionary<string, byte[]> expected)
    {
        DocxImage[] images = [.. document.GetImages()];
        byte[][] copies = await Task.WhenAll(Enumerable.Range(0, 32).Select(i => Task.Run(
            async () =>
            {
                using var output = new MemoryStream();
                if (i % 2 == 0)
                {
                    await document.CopyImageToAsync(images[i % images.Length], output, cancellationToken: TestContext.Current.CancellationToken);
                }
                else
                {
                    document.CopyImageTo(images[i % images.Length], output);
                }

                return output.ToArray();
            },
            TestContext.Current.CancellationToken)));

        for (int i = 0; i < copies.Length; i++)
        {
            Assert.Equal(expected[images[i % images.Length].PartName], copies[i]);
        }
    }

    [Fact]
    public async Task GetImages_GivesOneListToConcurrentFirstCallsOnAFileBackedDocument()
    {
        using var file = new TempFile(OneImage().ToBytes());
        using DocxDocument document = DocxDocument.Open(file.Path);

        IReadOnlyList<DocxImage>[] lists = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(document.GetImages, TestContext.Current.CancellationToken)));

        Assert.All(lists, list => Assert.Same(lists[0], list));
    }

    // A package whose image entry is deflated and declares declaredLength bytes and the CRC-32 crc, whatever it holds.
    private static byte[] LyingPackage(byte[] content, int declaredLength, uint crc = 0)
    {
        using var deflated = new MemoryStream();
        using (var deflate = new System.IO.Compression.DeflateStream(deflated, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(content);
        }

        return RawZip.Write(
        [
            ("_rels/.rels", Encoding.UTF8.GetBytes(DocxBuilder.PackageRelationshipsXml()), false, 0, 0u),
            ("word/document.xml", Encoding.UTF8.GetBytes(DocxBuilder.DocumentXml()), false, 0, 0u),
            ("word/_rels/document.xml.rels", Encoding.UTF8.GetBytes(ImageXml.Rels(("rId1", "media/image1.png", false))), false, 0, 0u),
            ("word/media/image1.png", deflated.ToArray(), true, declaredLength, crc),
        ]);
    }

    private sealed class TempFile : IDisposable
    {
        public TempFile(byte[] bytes)
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "docsight-images-" + Guid.NewGuid().ToString("N") + ".docx");
            File.WriteAllBytes(Path, bytes);
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }

    private sealed class NonSeekableStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    // A writable stream that runs a callback on each write, after it stores the bytes.
    private sealed class CallbackStream(Action onWrite) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            base.Write(buffer, offset, count);
            onWrite();
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Write(buffer.Span);
            onWrite();
            return ValueTask.CompletedTask;
        }

        public override void Write(ReadOnlySpan<byte> buffer) => base.Write(buffer);
    }
}
