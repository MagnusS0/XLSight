using System.Text.RegularExpressions;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// The image accessors: GetImages, TryGetImage, CopyImageTo and CopyImageToAsync. The links that the Markdown writes (PS-IMG-01 to PS-IMG-06,
// PS-OBJ-02) must all resolve through TryGetImage.
public sealed partial class ImageTests
{
    private const string Preview = """<p:pic><p:nvPicPr><p:cNvPr id="9" name="preview" descr="Preview"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed="rId5"/></p:blipFill><p:spPr/></p:pic>""";

    [GeneratedRegex(@"!\[[^\]]*\]\((<[^>]*>|[^)\s]*)\)", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex ImageLink();

    private static byte[] RandomBytes(int count)
    {
        byte[] bytes = new byte[count];
        Random.Shared.NextBytes(bytes);
        return bytes;
    }

    private static byte[] BytesOf(string name) => System.Text.Encoding.UTF8.GetBytes("bytes of " + name);

    private static DeckBuilder WithImages(DeckBuilder deck, params string[] names)
    {
        foreach (string name in names)
        {
            deck.Part(name, BytesOf(name));
        }

        return deck;
    }

    private static string SlideRels(params string[] relationships) => Pml.RelationshipsOf([Pml.LayoutRelationship(), .. relationships]);

    private static PptxDocument Open(DeckBuilder deck) => PptxDocument.Open(deck.ToStream());

    private static PptxImage Get(PptxDocument document, string path)
    {
        Assert.True(document.TryGetImage(path, out PptxImage? image), path);
        return image!;
    }

    private static byte[] Copy(PptxDocument document, PptxImage image)
    {
        using var output = new MemoryStream();
        long written = document.CopyImageTo(image, output);
        Assert.Equal(written, output.Length);
        return output.ToArray();
    }

    private static DeckBuilder OneImage() =>
        WithImages(
            new DeckBuilder()
                .Slide(Pml.Picture("descr=\"x\""))
                .Part("ppt/slides/_rels/slide1.xml.rels", SlideRels(Pml.Rel("rId2", "image", "../media/image1.png"))),
            "ppt/media/image1.png");

    private static string[] LinksOf(string markdown) => [.. ImageLink().Matches(markdown).Select(static match => match.Groups[1].Value)];

    // The fixture of every kind of image link: a picture, a picture fill, the preview of an object, a poster, a name with spaces and a notes picture.
    private static DeckBuilder EveryKind() =>
        WithImages(
            new DeckBuilder()
                .Slide(
                    Pml.Picture("descr=\"pic\"")
                    + Pml.PictureFilledShape(Pml.TextBody(Pml.P(Pml.R("fill"))), "descr=\"fill\"", blip: "r:embed=\"rId6\"")
                    + Pml.Frame(
                        $"<p:oleObj name=\"Object\" r:id=\"rId3\" imgW=\"100\" imgH=\"100\" progId=\"Excel.Sheet.12\"><p:embed/>{Preview}</p:oleObj>",
                        "http://schemas.openxmlformats.org/presentationml/2006/ole")
                    + Pml.Picture("descr=\"clip\"", blip: "r:embed=\"rId7\"", nvPr: "<a:videoFile r:link=\"rId8\"/>")
                    + Pml.Picture("descr=\"spaced\"", blip: "r:embed=\"rId9\""))
                .Notes(Pml.Picture("descr=\"in notes\"", blip: "r:embed=\"rId2\""))
                .Part(
                    "ppt/slides/_rels/slide1.xml.rels",
                    Pml.RelationshipsOf(
                        Pml.LayoutRelationship(),
                        Pml.Rel("rId2", "image", "../media/image1.png"),
                        Pml.Rel("rId3", "oleObject", "../embeddings/book.xlsx"),
                        Pml.Rel("rId5", "image", "../media/preview.emf"),
                        Pml.Rel("rId6", "image", "../media/fill.jpg"),
                        Pml.Rel("rId7", "image", "../media/poster.png"),
                        Pml.Rel("rId8", "video", "../media/clip.mp4"),
                        Pml.Rel("rId9", "image", "../media/my image (1).png"),
                        Pml.Rel("rId90", "notesSlide", "../notesSlides/notesSlide1.xml")))
                .Part("ppt/notesSlides/_rels/notesSlide1.xml.rels", Pml.RelationshipsOf(Pml.Rel("rId2", "image", "../media/notes.png"))),
            "ppt/media/image1.png",
            "ppt/media/preview.emf",
            "ppt/media/fill.jpg",
            "ppt/media/poster.png",
            "ppt/media/clip.mp4",
            "ppt/media/my image (1).png",
            "ppt/media/notes.png");

    [Fact]
    public void PS_IMG_03_EveryImageLinkOfTheOutputResolvesThroughTryGetImageAndCopies()
    {
        DeckBuilder deck = EveryKind();
        using PptxDocument document = Open(deck);

        string[] links = LinksOf(document.ConvertToString(new PptxMarkdownOptions { IncludeNotes = true }));

        Assert.Equal(5, links.Length);
        foreach (string link in links)
        {
            Assert.True(document.TryGetImage(link, out PptxImage? image), link);
            Assert.Equal(image!.Length, Copy(document, image).Length);
        }
    }

    [Fact]
    public void PS_OBJ_02_PreviewPictureOfAnObjectIsListed()
    {
        using PptxDocument document = Open(EveryKind());

        Assert.Contains(document.GetImages(), static image => string.Equals(image.PartName, "ppt/media/preview.emf", StringComparison.Ordinal) && string.Equals(image.ContentType, "image/emf", StringComparison.Ordinal));
    }

    [Fact]
    public void GetImages_ListsTheSlideThenItsNotesPageInSlideOrderAndNeverMediaFiles()
    {
        using PptxDocument document = Open(EveryKind());

        string[] names = [.. document.GetImages().Select(static image => image.PartName)];

        Assert.Equal(
            ["ppt/media/image1.png", "ppt/media/preview.emf", "ppt/media/fill.jpg", "ppt/media/poster.png", "ppt/media/my image (1).png", "ppt/media/notes.png"],
            names);
        Assert.False(document.TryGetImage("ppt/media/clip.mp4", out _));
    }

    [Fact]
    public void GetImages_ListsEachPartOnceAcrossSlidesWithTheFirstRelationshipWinning()
    {
        DeckBuilder deck = WithImages(
            new DeckBuilder()
                .Slide(Pml.Picture())
                .Slide(Pml.Picture())
                .Part("ppt/slides/_rels/slide1.xml.rels", SlideRels(Pml.Rel("rId2", "image", "../media/a.png"), Pml.Rel("rId3", "image", "../media/b.png"), Pml.Rel("rId4", "image", "../media/A.PNG")))
                .Part("ppt/slides/_rels/slide2.xml.rels", SlideRels(Pml.Rel("rId2", "image", "../media/b.png"), Pml.Rel("rId3", "image", "../media/c.png"))),
            "ppt/media/a.png",
            "ppt/media/b.png",
            "ppt/media/c.png");
        using PptxDocument document = Open(deck);

        IReadOnlyList<PptxImage> images = document.GetImages();

        Assert.Equal(["ppt/media/a.png", "ppt/media/b.png", "ppt/media/c.png"], images.Select(static image => image.PartName));
        Assert.Same(images, document.GetImages());
        Assert.Equal("image/png", images[0].ContentType);
        Assert.Equal("ppt/media/a.png", images[0].ToString());
    }

    [Fact]
    public void GetImages_LeavesOutExternalDanglingNonImageAndLayoutPictures()
    {
        DeckBuilder deck = WithImages(
            new DeckBuilder()
                .Slide(Pml.Picture())
                .Part(
                    "ppt/slides/_rels/slide1.xml.rels",
                    SlideRels(
                        Pml.Rel("rId2", "image", "https://example.com/x.png", external: true),
                        Pml.Rel("rId3", "image", "../media/missing.png"),
                        Pml.Rel("rId4", "hyperlink", "../media/other.png"),
                        Pml.Rel("rId5", "image", "../media/ok.png"),
                        Pml.Rel("rId6", "image", "../media/hidden.xml"),
                        Pml.Rel("rId7", "image", "../media/hidden.xml.rels"),
                        Pml.Rel("rId8", "image", "../../../outside.png")))
                .Part("ppt/slideLayouts/_rels/slideLayout1.xml.rels", Pml.RelationshipsOf(Pml.Rel("rId2", "image", "../media/layout.png"))),
            "ppt/media/other.png",
            "ppt/media/ok.png",
            "ppt/media/hidden.xml",
            "ppt/media/layout.png");
        using PptxDocument document = Open(deck);

        Assert.Equal(["ppt/media/ok.png"], document.GetImages().Select(static image => image.PartName));
    }

    [Fact]
    public void GetImages_ListsNothingForAPresentationWithoutImages()
    {
        using PptxDocument document = Open(new DeckBuilder().Slide(Pml.TextBox("a")));

        Assert.Empty(document.GetImages());
        Assert.False(document.TryGetImage("ppt/media/image1.png", out PptxImage? image));
        Assert.Null(image);
    }

    [Fact]
    public void GetImages_ListsPicturesOfHiddenSlidesAndOfSlidesOutsideTheRange()
    {
        DeckBuilder deck = WithImages(
            new DeckBuilder()
                .Slide(Pml.TextBox("a"))
                .Slide(Pml.Picture(), hidden: true)
                .Part("ppt/slides/_rels/slide2.xml.rels", SlideRels(Pml.Rel("rId2", "image", "../media/h.png"))),
            "ppt/media/h.png");
        using PptxDocument document = Open(deck);

        Assert.Equal(["ppt/media/h.png"], document.GetImages().Select(static image => image.PartName));
    }

    [Theory]
    [InlineData("/ppt/media/my image (1).png")]
    [InlineData("ppt/media/../media/image1.png")]
    [InlineData("ppt/media/my%20image%20(1).png")]
    [InlineData("PPT/MEDIA/IMAGE1.PNG")]
    [InlineData("ppt/slides/slide1.xml")]
    [InlineData("ppt/media/clip.mp4")]
    [InlineData("")]
    public void TryGetImage_RefusesAnyTextOtherThanAPartNameOrItsDestination(string path)
    {
        using PptxDocument document = Open(EveryKind());

        Assert.False(document.TryGetImage(path, out PptxImage? image));
        Assert.Null(image);
    }

    [Fact]
    public void PS_IMG_03_TryGetImageAcceptsThePartNameAndTheDestinationThatTheMarkdownWrites()
    {
        using PptxDocument document = Open(EveryKind());

        PptxImage byName = Get(document, "ppt/media/my image (1).png");
        PptxImage byDestination = Get(document, "<ppt/media/my image (1).png>");

        Assert.Same(byName, byDestination);
        Assert.Equal(BytesOf("ppt/media/my image (1).png"), Copy(document, byName));
    }

    [Fact]
    public void TryGetImage_ThrowsForANullPath()
    {
        using PptxDocument document = Open(OneImage());

        Assert.Throws<ArgumentNullException>(() => document.TryGetImage(null!, out _));
    }

    [Fact]
    public void PS_IMG_03_CaseAndBackslashNamesGiveTheSlashNameThatTheMarkdownWritesAndOwnBytes()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Picture("descr=\"b\"") + Pml.Picture("descr=\"c\"", blip: "r:embed=\"rId3\""))
            .Part("ppt/slides/_rels/slide1.xml.rels", SlideRels(Pml.Rel("rId2", "image", "../media/back.png"), Pml.Rel("rId3", "image", "../media/Case.png")))
            .Part("ppt\\media\\Back.png", BytesOf("back"))
            .Part("ppt/media/CASE.png", BytesOf("case"))
            .Part("ppt/media/case.PNG", BytesOf("other case"));
        using PptxDocument document = Open(deck);

        string[] links = LinksOf(document.ConvertToString());

        Assert.Equal(["ppt/media/Back.png", "ppt/media/CASE.png"], links);
        Assert.Equal(BytesOf("back"), Copy(document, Get(document, links[0])));
        Assert.Equal(BytesOf("case"), Copy(document, Get(document, links[1])));
        Assert.Equal(["ppt/media/Back.png", "ppt/media/CASE.png"], document.GetImages().Select(static image => image.PartName));
    }

    [Fact]
    public void TryGetImage_RefusesAPartNameThatTwoEntriesShareAndKeepsTheImageInTheList()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Picture())
            .Part("ppt/slides/_rels/slide1.xml.rels", SlideRels(Pml.Rel("rId2", "image", "../media/x.png")))
            .Part("ppt/media/x.png", BytesOf("slash"))
            .Part("ppt\\media\\x.png", BytesOf("backslash"));
        using PptxDocument document = Open(deck);

        Assert.Single(document.GetImages());
        Assert.False(document.TryGetImage("ppt/media/x.png", out _));
    }

    [Fact]
    public void ExternalImageLinksAreNotInTheListAndTheirTextIsRefused()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Picture("descr=\"web\""))
            .Part("ppt/slides/_rels/slide1.xml.rels", SlideRels(Pml.Rel("rId2", "image", "https://example.com/a.png", external: true)));
        using PptxDocument document = Open(deck);

        string[] links = LinksOf(document.ConvertToString());

        Assert.Equal(["https://example.com/a.png"], links);
        Assert.Empty(document.GetImages());
        Assert.False(document.TryGetImage(links[0], out _));
    }

    [Fact]
    public void CopyImageTo_ThrowsInvalidPackageWhenTheChecksumDiffers()
    {
        byte[] zip = OneImage().ToBytes();
        ZipForge.SetCrc(zip, "ppt/media/image1.png", 0x1234);
        using PptxDocument document = PptxDocument.Open(new MemoryStream(zip));
        PptxImage image = Get(document, "ppt/media/image1.png");

        PptSightException error = Assert.Throws<PptSightException>(() => document.CopyImageTo(image, new MemoryStream()));

        Assert.Equal(PptSightErrorKind.InvalidPackage, error.Kind);
    }

    [Fact]
    public void CopyImageTo_ThrowsInvalidPackageWhenTheDirectoryDeclaresAnotherSize()
    {
        byte[] zip = OneImage().ToBytes();
        ZipForge.SetDeclaredSize(zip, "ppt/media/image1.png", 5000);
        using PptxDocument document = PptxDocument.Open(new MemoryStream(zip));
        PptxImage image = Get(document, "ppt/media/image1.png");

        PptSightException error = Assert.Throws<PptSightException>(() => document.CopyImageTo(image, new MemoryStream()));

        Assert.Equal(PptSightErrorKind.InvalidPackage, error.Kind);
    }

    [Fact]
    public void CopyImageTo_ThrowsInvalidPackageForADamagedEntry()
    {
        byte[] large = new byte[200_000];
        new Random(7).NextBytes(large);
        byte[] zip = new DeckBuilder()
            .Slide(Pml.Picture())
            .Part("ppt/slides/_rels/slide1.xml.rels", SlideRels(Pml.Rel("rId2", "image", "../media/large.png")))
            .Part("ppt/media/large.png", large)
            .ToBytes();
        ZipForge.CorruptFirstDeflateBlockHeader(zip, "ppt/media/large.png");
        using PptxDocument document = PptxDocument.Open(new MemoryStream(zip));
        PptxImage image = Get(document, "ppt/media/large.png");

        PptSightException error = Assert.Throws<PptSightException>(() => document.CopyImageTo(image, new MemoryStream()));

        Assert.Equal(PptSightErrorKind.InvalidPackage, error.Kind);
    }

    [Fact]
    public void CopyImageTo_RefusesAnImageWhoseDeclaredSizePassesTheCapBeforeWriting()
    {
        using PptxDocument document = Open(OneImage());
        PptxImage image = Get(document, "ppt/media/image1.png");
        using var output = new MemoryStream();

        PptSightException error = Assert.Throws<PptSightException>(() => document.CopyImageTo(image, output, maxBytes: image.Length - 1));

        Assert.Equal(PptSightErrorKind.LimitExceeded, error.Kind);
        Assert.Equal(0, output.Length);
        Assert.Equal(image.Length, document.CopyImageTo(image, output, maxBytes: image.Length));
    }

    [Fact]
    public async Task CopyImageTo_ThrowsLimitExceededWhenTheInflatedBytesPassTheCapOfAnUnderstatedSize()
    {
        byte[] zip = OneImage().ToBytes();
        byte[] big = new byte[100_000];
        zip = new DeckBuilder()
            .Slide(Pml.Picture())
            .Part("ppt/slides/_rels/slide1.xml.rels", SlideRels(Pml.Rel("rId2", "image", "../media/big.png")))
            .Part("ppt/media/big.png", big)
            .ToBytes();
        using PptxDocument document = PptxDocument.Open(new MemoryStream(zip));
        PptxImage image = Get(document, "ppt/media/big.png");

        PptSightException sync = Assert.Throws<PptSightException>(() => document.CopyImageTo(image, new MemoryStream(), maxBytes: 99_999));
        PptSightException async = await Assert.ThrowsAsync<PptSightException>(async () => await document.CopyImageToAsync(image, new MemoryStream(), 99_999, TestContext.Current.CancellationToken));

        Assert.Equal(PptSightErrorKind.LimitExceeded, sync.Kind);
        Assert.Equal(PptSightErrorKind.LimitExceeded, async.Kind);
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(long.MaxValue)]
    public void CopyImageTo_ThrowsInvalidPackageForAnImageWhoseZip64CompressedSizeCannotFitInThePackage(long compressedSize)
    {
        byte[] zip = ZipForge.SetZip64Sizes(OneImage().ToBytes(), "ppt/media/image1.png", uncompressedSize: 10, compressedSize);
        using PptxDocument document = PptxDocument.Open(new MemoryStream(zip));
        IReadOnlyList<PptxImage> images = document.GetImages();

        Assert.NotEmpty(images);
        foreach (PptxImage image in images)
        {
            PptSightException error = Assert.Throws<PptSightException>(() => document.CopyImageTo(image, Stream.Null));
            Assert.Equal(PptSightErrorKind.InvalidPackage, error.Kind);
        }
    }

    [Fact]
    public void CopyImageTo_ThrowsForAnImageOfAnotherPresentationNullArgumentsAndACapThatIsNotPositive()
    {
        using PptxDocument first = Open(OneImage());
        using PptxDocument second = Open(OneImage());
        PptxImage image = Get(first, "ppt/media/image1.png");

        Assert.Throws<ArgumentException>(() => second.CopyImageTo(image, new MemoryStream()));
        Assert.Throws<ArgumentNullException>(() => first.CopyImageTo(null!, new MemoryStream()));
        Assert.Throws<ArgumentNullException>(() => first.CopyImageTo(image, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => first.CopyImageTo(image, new MemoryStream(), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => first.CopyImageTo(image, new MemoryStream(), -1));
    }

    [Fact]
    public async Task CopyImageToAsync_WritesTheSameBytesAsTheSynchronousCopy()
    {
        using PptxDocument document = Open(OneImage());
        PptxImage image = Get(document, "ppt/media/image1.png");
        using var output = new MemoryStream();

        long written = await document.CopyImageToAsync(image, output, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(written, output.Length);
        Assert.Equal(Copy(document, image), output.ToArray());
    }

    [Fact]
    public async Task CopyImageToAsync_StopsWhenTheTokenIsCanceledAndTheDocumentStaysUsable()
    {
        byte[] large = new byte[1024 * 1024];
        new Random(3).NextBytes(large);
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Picture())
            .Part("ppt/slides/_rels/slide1.xml.rels", SlideRels(Pml.Rel("rId2", "image", "../media/large.png")))
            .Part("ppt/media/large.png", large);
        using PptxDocument document = Open(deck);
        PptxImage image = Get(document, "ppt/media/large.png");
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await document.CopyImageToAsync(image, new MemoryStream(), cancellationToken: canceled.Token));

        Assert.Equal(large, Copy(document, image));
    }

    [Fact]
    public async Task CopyImageTo_ThrowsForASecondOperationWhileAStreamBackedCopyRuns()
    {
        using PptxDocument document = Open(OneImage());
        PptxImage image = Get(document, "ppt/media/image1.png");
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var blocking = new BlockingStream(entered, release);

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
    }

    [Fact]
    public async Task CopyImageTo_CopiesConcurrentlyFromAFileBackedPresentationAndGetImagesAgreesAfterOpen()
    {
        string[] names = [.. Enumerable.Range(0, 12).Select(static i => $"ppt/media/img{i}.png")];
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Picture())
            .Part("ppt/slides/_rels/slide1.xml.rels", SlideRels([.. names.Select(static (name, i) => Pml.Rel($"rId{i + 2}", "image", "../media/" + name[10..]))]));
        foreach (string name in names)
        {
            deck.Part(name, RandomBytes(40_000));
        }

        string path = Path.Combine(Path.GetTempPath(), $"pptsight-images-{Guid.NewGuid():N}.pptx");
        await File.WriteAllBytesAsync(path, deck.ToBytes(), TestContext.Current.CancellationToken);
        try
        {
            using PptxDocument document = PptxDocument.Open(path);

            IReadOnlyList<PptxImage>[] lists = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(document.GetImages, TestContext.Current.CancellationToken)));
            Assert.All(lists, list => Assert.Same(lists[0], list));
            Assert.Equal(names.Length, lists[0].Count);

            await Task.WhenAll(lists[0].SelectMany(image => new[]
            {
                Task.Run(() => Assert.Equal(image.Length, Copy(document, image).Length), TestContext.Current.CancellationToken),
                Task.Run(async () =>
                {
                    using var output = new MemoryStream();
                    Assert.Equal(image.Length, await document.CopyImageToAsync(image, output, cancellationToken: TestContext.Current.CancellationToken));
                }, TestContext.Current.CancellationToken),
            }));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void GetImages_ThrowsObjectDisposedAfterDispose()
    {
        PptxDocument document = Open(OneImage());
        document.Dispose();

        Assert.Throws<ObjectDisposedException>(document.GetImages);
    }

    private sealed class BlockingStream(ManualResetEventSlim entered, ManualResetEventSlim release) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            entered.Set();
            release.Wait();
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            entered.Set();
            release.Wait();
            base.Write(buffer);
        }
    }
}
