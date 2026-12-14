using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// Packages that a hostile file can have, built in code. Each one ends in a PptSightException, or in output where the contract
// salvages (PS-ERR-02, PS-ERR-03), within a bounded time and bounded memory.
public sealed class AbuseTests
{
    private static readonly TimeSpan s_timeBound = TimeSpan.FromSeconds(30);

    private static DeckBuilder Deck(int slides = 3)
    {
        var deck = new DeckBuilder();
        for (int i = 1; i <= slides; i++)
        {
            deck.Slide(Pml.Title($"Slide {i}") + Pml.TextBox($"body {i}"));
        }

        return deck;
    }

    private static string RandomText(int length) => System.Convert.ToBase64String(RandomNumberGenerator.GetBytes(length * 3 / 4));

    // Converts within the time bound and returns the typed failure.
    private static PptSightException Fails(byte[] deck, PptxLimits? limits = null)
    {
        var watch = Stopwatch.StartNew();
        PptSightException exception = TestSupport.Convert.Fails(deck, limits: limits);
        Assert.True(watch.Elapsed < s_timeBound, $"took {watch.Elapsed}");
        return exception;
    }

    // Converts within the time bound and returns the output.
    private static string Converts(byte[] deck, PptxLimits? limits = null)
    {
        var watch = Stopwatch.StartNew();
        string markdown = TestSupport.Convert.ToMarkdown(deck, limits: limits);
        Assert.True(watch.Elapsed < s_timeBound, $"took {watch.Elapsed}");
        return markdown;
    }

    private static byte[] WithPart(DeckBuilder deck, string name, string content) => deck.Part(name, content).ToBytes();

    [Fact]
    public void PS_LIM_01_SlideThatInflatesByMoreThanTheRatioFailsWithTheDefaultLimits()
    {
        // About 20 MiB of white space in a few kilobytes: under the part limit, over the size where the ratio is checked.
        byte[] bytes = Deck(1).Part("ppt/slides/slide1.xml", Pml.Slide(Pml.Title("T") + Pml.TextBox(new string(' ', 20 * 1024 * 1024)))).ToBytes();

        Assert.Equal(PptSightErrorKind.LimitExceeded, Fails(bytes).Kind);
    }

    [Fact]
    public void PS_LIM_01_SlidesThatShareTheInflateBudgetStopTheConversionAndKeepTheEarlierOutput()
    {
        // Every slide passes the limits of a part. Together they pass the budget.
        var deck = new DeckBuilder();
        for (int i = 1; i <= 8; i++)
        {
            deck.Slide(Pml.Title($"S{i}") + Pml.TextBox(RandomText(1_000_000)));
        }

        using PptxDocument document = PptxDocument.Open(deck.ToStream(), new PptxLimits { MaxInflateBytes = 4_000_000 });
        using var output = new MemoryStream();

        PptSightException exception = Assert.Throws<PptSightException>(() => document.ConvertToMarkdown(output));

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
        Assert.StartsWith("# Slide 1: S1\n", Encoding.UTF8.GetString(output.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public void PS_LIM_01_HugeDeclaredSizeFailsBeforeTheEntryIsRead()
    {
        byte[] bytes = Deck().ToBytes();
        ZipForge.SetDeclaredSize(bytes, "ppt/slides/slide2.xml", 3_000_000_000);

        PptSightException exception = Fails(bytes);

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_ERR_02_DeclaredSizeThatLiesBelowTheRealSizeCutsTheSlideAtTheDeclaredSize()
    {
        // The directory says 100 bytes, and the entry inflates to 2 MB. System.IO.Compression ends the entry stream at the declared size,
        // so the slide is a part that ends inside markup, and the memory of the conversion stays small.
        byte[] bytes = Deck(1).Part("ppt/slides/slide1.xml", Pml.Slide(Pml.Title("T") + Pml.TextBox(RandomText(2_000_000)))).ToBytes();
        ZipForge.SetDeclaredSize(bytes, "ppt/slides/slide1.xml", 100);

        string markdown = Converts(bytes);

        Assert.Equal("# Slide 1\n\n> **[PptSight: slide 1 could not be read completely]**\n", markdown);
    }

    [Fact]
    public void PS_LIM_01_EntryFloodOverTheLimitFailsTheOpen()
    {
        List<(string Name, byte[] Content)> parts = ZipForge.ReadAll(Deck().ToBytes());
        for (int i = 0; i < 5000; i++)
        {
            parts.Add(($"ppt/flood/{i.ToString(CultureInfo.InvariantCulture)}.xml", []));
        }

        Assert.Equal(PptSightErrorKind.LimitExceeded, Fails(DeckBuilder.Zip(parts)).Kind);
    }

    [Fact]
    public void PS_LIM_01_HundredThousandEntriesFailTheOpenWithoutReadingThem()
    {
        List<(string Name, byte[] Content)> parts = ZipForge.ReadAll(Deck().ToBytes());
        for (int i = 0; i < 100_000; i++)
        {
            parts.Add(($"f/{i.ToString(CultureInfo.InvariantCulture)}", []));
        }

        byte[] bytes = DeckBuilder.Zip(parts);

        long before = GC.GetAllocatedBytesForCurrentThread();
        PptSightException exception = Fails(bytes);

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64 * 1024 * 1024, $"{GC.GetAllocatedBytesForCurrentThread() - before} bytes");
    }

    [Fact]
    public void PS_LIM_01_GroupNestingOverTheDefaultLimitFailsTheConversion()
    {
        string groups = Pml.Title("T");
        for (int i = 0; i < 200; i++)
        {
            groups = Pml.Group(groups);
        }

        Assert.Equal(PptSightErrorKind.LimitExceeded, Fails(new DeckBuilder().Slide(groups).ToBytes()).Kind);
    }

    [Fact]
    public void PS_LIM_01_ElementNestingOfTenThousandLevelsFailsTheConversion()
    {
        string nested = string.Concat(Enumerable.Repeat("<a:x>", 10_000));
        byte[] bytes = new DeckBuilder().Slide(Pml.Title("T")).Part("ppt/slides/slide1.xml", Pml.Slide(Pml.Title("T") + Pml.Shape(null, "<p:txBody>" + nested + "</p:txBody>"))).ToBytes();

        Assert.Equal(PptSightErrorKind.LimitExceeded, Fails(bytes).Kind);
    }

    [Fact]
    public void PS_LIM_01_GiantAttributeInASlideIsSkippedWithBoundedMemory()
    {
        // A 4 MiB description in the tag of a shape. The tag is over the tag limit, so its attributes are not read, and the lexer does not keep it.
        string title = Pml.Title("Kept").Replace("<p:cNvPr ", $"<p:cNvPr descr=\"{RandomText(4_000_000)}\" ", StringComparison.Ordinal);
        byte[] bytes = new DeckBuilder().Slide(title).ToBytes();
        using PptxDocument document = PptxDocument.Open(new MemoryStream(bytes));
        using var output = new MemoryStream();
        document.ConvertToMarkdown(output);
        output.SetLength(0);

        long before = GC.GetAllocatedBytesForCurrentThread();
        document.ConvertToMarkdown(output);

        Assert.StartsWith("# Slide 1: Kept\n", Encoding.UTF8.GetString(output.ToArray()), StringComparison.Ordinal);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 2 * 1024 * 1024, $"{GC.GetAllocatedBytesForCurrentThread() - before} bytes");
    }

    [Fact]
    public void PS_LIM_01_GiantStartTagOfThePresentationPartFailsTheOpen()
    {
        string presentation = $"""<?xml version="1.0"?><p:presentation xmlns:p="{Pml.PresentationNamespace}" note="{RandomText(3_000_000)}"><p:sldIdLst/></p:presentation>""";

        Assert.Equal(PptSightErrorKind.LimitExceeded, Fails(WithPart(Deck(), "ppt/presentation.xml", presentation)).Kind);
    }

    [Fact]
    public void PS_LIM_01_MoreSlidesThanTheLimitFailTheOpen()
    {
        Assert.Equal(PptSightErrorKind.LimitExceeded, Fails(Deck(1001).ToBytes()).Kind);
    }

    [Fact]
    public void PS_LIM_01_FiveThousandSlidesFailTheOpen()
    {
        Assert.Equal(PptSightErrorKind.LimitExceeded, Fails(Deck(5000).ToBytes()).Kind);
    }

    [Fact]
    public void PS_LIM_01_OneSlidePartListedTenThousandTimesFailsTheOpen()
    {
        var ids = new StringBuilder("<p:sldIdLst>");
        for (int i = 0; i < 10_000; i++)
        {
            ids.Append(CultureInfo.InvariantCulture, $"<p:sldId id=\"{i + 256}\" r:id=\"rId10\"/>");
        }

        ids.Append("</p:sldIdLst>");
        string presentation = $"""<?xml version="1.0"?><p:presentation xmlns:a="{Pml.DrawingNamespace}" xmlns:r="{Pml.RelationshipNamespace}" xmlns:p="{Pml.PresentationNamespace}">{ids}</p:presentation>""";

        Assert.Equal(PptSightErrorKind.LimitExceeded, Fails(WithPart(Deck(1), "ppt/presentation.xml", presentation)).Kind);
    }

    [Fact]
    public void PS_SLD_08_SlideRelationshipThatLeavesThePackageIsAMissingSlide()
    {
        string relationships = Pml.Relationships(("rId10", "slide", "slides/slide1.xml"), ("rId11", "slide", "../../../../outside.xml"));
        string presentation = Encoding.UTF8.GetString(DeckZip.Read(Deck(1).ToBytes(), "ppt/presentation.xml"))
            .Replace("</p:sldIdLst>", "<p:sldId id=\"300\" r:id=\"rId11\"/></p:sldIdLst>", StringComparison.Ordinal);
        byte[] bytes = Deck(1).Part("ppt/_rels/presentation.xml.rels", relationships).Part("ppt/presentation.xml", presentation).ToBytes();

        string markdown = Converts(bytes);

        Assert.StartsWith("# Slide 1: Slide 1\n", markdown, StringComparison.Ordinal);
        Assert.Contains("# Slide 2", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SLD_08_SlideRelationshipThatNamesThePresentationPartIsADamagedSlide()
    {
        string relationships = Pml.Relationships(("rId10", "slide", "presentation.xml"));
        byte[] bytes = Deck(1).Part("ppt/_rels/presentation.xml.rels", relationships).ToBytes();

        string markdown = Converts(bytes);

        Assert.Equal("# Slide 1\n\n> **[PptSight: slide 1 could not be read completely]**\n", markdown);
    }

    [Fact]
    public void PS_ERR_02_LayoutRelationshipThatNamesTheSlideItselfKeepsTheSlide()
    {
        byte[] bytes = Deck(1).Part("ppt/slides/_rels/slide1.xml.rels", Pml.Relationships(("rId1", "slideLayout", "slide1.xml"))).ToBytes();

        Assert.Equal("# Slide 1: Slide 1\n\nbody 1\n", Converts(bytes));
    }

    [Fact]
    public void PS_ERR_02_LayoutRelationshipOutsideThePackageKeepsTheSlide()
    {
        byte[] bytes = Deck(1).Part("ppt/slides/_rels/slide1.xml.rels", Pml.Relationships(("rId1", "slideLayout", "../../../../etc/passwd"))).ToBytes();

        Assert.Equal("# Slide 1: Slide 1\n\nbody 1\n", Converts(bytes));
    }

    [Fact]
    public void PS_ERR_02_LayoutAndMasterThatNameEachOtherEndTheLookup()
    {
        // Layout 1 names layout 2 as its master, and layout 2 names layout 1.
        byte[] bytes = Deck(2)
            .Layout(2, Pml.Title("x"))
            .Part("ppt/slideLayouts/_rels/slideLayout1.xml.rels", Pml.Relationships(("rId1", "slideMaster", "slideLayout2.xml")))
            .Part("ppt/slideLayouts/_rels/slideLayout2.xml.rels", Pml.Relationships(("rId1", "slideMaster", "slideLayout1.xml")))
            .ToBytes();

        string markdown = Converts(bytes);

        Assert.Contains("body 1", markdown, StringComparison.Ordinal);
        Assert.Contains("body 2", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_ERR_03_NotesRelationshipThatNamesASlidePartIsADamagedNotesPage()
    {
        byte[] bytes = Deck(2)
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.Relationships(("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml"), ("rId2", "notesSlide", "slide2.xml")))
            .ToBytes();

        string markdown = Converts(bytes);

        Assert.Equal("# Slide 1: Slide 1\n\nbody 1\n\n> **[PptSight: slide 1 could not be read completely]**\n\n# Slide 2: Slide 2\n\nbody 2\n", markdown);
    }

    // Pml numbers shapes from a counter shared by all tests. The numbers sit in the bytes that are deflated and then damaged, so they are
    // replaced with fixed ones to make the damaged package the same whatever tests ran before.
    private static string FixedShapeIds(string shapes)
    {
        int next = 2;
        return Regex.Replace(shapes, "(<p:cNvPr id=\")\\d+(\" name=\")[A-Za-z]+ \\d+", match =>
        {
            int id = next++;
            return $"{match.Groups[1].Value}{id}{match.Groups[2].Value}Shape {id}";
        }, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
    }

    // Inflates the damaged entry the way a plain zip reader does, to show which of the outcomes a seed gives.
    private static string SlideTwoXmlAfterInflating(byte[] bytes)
    {
        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(bytes));
        using var reader = new StreamReader(archive.GetEntry("ppt/slides/slide2.xml")!.Open());
        return reader.ReadToEnd();
    }

    // The text is the same for a seed, so the damage and its outcome are the same on every run. PptSight does not check the CRC-32, so damaged
    // deflate data has three outcomes that depend on the damage: a deflate error (a notice), text that is wrong with no notice, and a limit
    // that the garbage XML exceeds (PS-ERR-02). The first two are pinned here.
    private static (byte[] Bytes, string Text) DeckWithCorruptSecondSlide(int seed)
    {
        byte[] raw = new byte[150_000];
        new Random(seed).NextBytes(raw);
        string text = System.Convert.ToBase64String(raw);
        byte[] bytes = new DeckBuilder()
            .Slide(FixedShapeIds(Pml.Title("One")))
            .Slide(FixedShapeIds(Pml.Title("Two") + Pml.TextBox(text)))
            .Slide(FixedShapeIds(Pml.Title("Three")))
            .ToBytes();
        ZipForge.CorruptDataInTheMiddle(bytes, "ppt/slides/slide2.xml");
        return (bytes, text);
    }

    [Fact]
    public void PS_ERR_02_CorruptDataThatDoesNotInflateGivesANoticeAndLeavesTheOtherSlidesWhole()
    {
        (byte[] bytes, string text) = DeckWithCorruptSecondSlide(seed: 2);

        Assert.ThrowsAny<InvalidDataException>(() => SlideTwoXmlAfterInflating(bytes));

        string markdown = Converts(bytes);

        Assert.StartsWith("# Slide 1: One\n\n# Slide 2: Two\n", markdown, StringComparison.Ordinal);
        Assert.Contains("> **[PptSight: slide 2 could not be read completely]**\n\n# Slide 3: Three\n", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain(text, markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_ERR_02_CorruptDataThatStillInflatesGivesWrongTextWithoutANotice()
    {
        (byte[] bytes, string text) = DeckWithCorruptSecondSlide(seed: 1);

        // The case must stay "damaged but still inflates": the package reads without error and slide 2 is damaged.
        Assert.NotEqual(text, SlideTwoXmlAfterInflating(bytes));

        string markdown = Converts(bytes);

        Assert.StartsWith("# Slide 1: One\n\n# Slide 2: Two\n", markdown, StringComparison.Ordinal);
        Assert.EndsWith("# Slide 3: Three\n", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("could not be read", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain(text, markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_LIM_01_Zip64PackageConvertsLikeAClassicOne()
    {
        byte[] classic = Deck().ToBytes();

        Assert.Equal(Converts(classic), Converts(ZipForge.ToZip64(classic)));
    }

    [Fact]
    public void PS_LIM_01_Zip64RecordThatClaimsAHugeEntryCountIsRefusedAsATypedError()
    {
        byte[] bytes = ZipForge.ToZip64(Deck().ToBytes(), entries: 1UL << 40);

        PptSightException exception = Fails(bytes);

        Assert.Contains(exception.Kind, new[] { PptSightErrorKind.LimitExceeded, PptSightErrorKind.InvalidPackage });
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(long.MaxValue)]
    [InlineData(1L << 40)]
    public void PS_ERR_02_SlideWhoseZip64CompressedSizeCannotFitInThePackageIsADamagedSlide(long compressedSize)
    {
        byte[] bytes = ZipForge.SetZip64Sizes(Deck().ToBytes(), "ppt/slides/slide2.xml", uncompressedSize: 100, compressedSize);

        string markdown = Converts(bytes);

        Assert.Contains("# Slide 1: Slide 1\n", markdown, StringComparison.Ordinal);
        Assert.Contains("> **[PptSight: slide 2 could not be read completely]**\n", markdown, StringComparison.Ordinal);
        Assert.Contains("# Slide 3: Slide 3\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_ERR_01_PresentationPartWhoseZip64SizesAreNegativeFailsTheOpenAsAnInvalidPackage()
    {
        byte[] bytes = ZipForge.SetZip64Sizes(Deck().ToBytes(), "ppt/presentation.xml", uncompressedSize: -1, compressedSize: -1);

        Assert.Equal(PptSightErrorKind.InvalidPackage, Fails(bytes).Kind);
    }

    [Fact]
    public void PS_ERR_02_Utf16SlidePartWithAByteOrderMarkConvertsLikeUtf8()
    {
        string slide = Pml.Slide(Pml.Title("Wide") + Pml.TextBox("text")).Replace("encoding=\"UTF-8\"", "encoding=\"UTF-16\"", StringComparison.Ordinal);
        byte[] wide = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(slide)];
        byte[] bytes = new DeckBuilder().Slide(string.Empty).Part("ppt/slides/slide1.xml", wide).ToBytes();

        Assert.Equal("# Slide 1: Wide\n\ntext\n", Converts(bytes));
    }

    [Fact]
    public void PS_ERR_02_Utf16SlidePartWithoutAByteOrderMarkIsADamagedSlide()
    {
        string slide = Pml.Slide(Pml.Title("Wide")).Replace("encoding=\"UTF-8\"", "encoding=\"UTF-16\"", StringComparison.Ordinal);
        byte[] bytes = new DeckBuilder().Slide(string.Empty).Part("ppt/slides/slide1.xml", Encoding.Unicode.GetBytes(slide)).ToBytes();

        Assert.Equal("# Slide 1\n\n> **[PptSight: slide 1 could not be read completely]**\n", Converts(bytes));
    }

    [Fact]
    public void PS_LIM_01_OneNotesPartThatAllSlidesShareIsReadAndChargedForEachSlide()
    {
        var parts = ZipForge.ReadAll(NotesDeck(20).ToBytes());
        for (int i = 2; i <= 20; i++)
        {
            parts.RemoveAll(part => part.Name == $"ppt/notesSlides/notesSlide{i}.xml");
            int index = parts.FindIndex(part => part.Name == $"ppt/slides/_rels/slide{i}.xml.rels");
            parts[index] = (parts[index].Name, Encoding.UTF8.GetBytes(Pml.Relationships(
                ("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml"),
                ("rId90", "notesSlide", "../notesSlides/notesSlide1.xml"))));
        }

        byte[] bytes = DeckBuilder.Zip(parts);
        string markdown = Converts(bytes);

        Assert.Equal(20, markdown.Split("## Notes\n\nshared note", StringSplitOptions.None).Length - 1);
        Assert.Equal(PptSightErrorKind.LimitExceeded, Fails(bytes, new PptxLimits { MaxInflateBytes = 30_000 }).Kind);
    }

    private static DeckBuilder NotesDeck(int slides)
    {
        var deck = new DeckBuilder();
        for (int i = 1; i <= slides; i++)
        {
            deck.Slide(Pml.Title($"S{i}")).Notes(Pml.NotesBody("shared note" + new string(' ', 1500)));
        }

        return deck;
    }

    [Fact]
    public void PS_ERR_02_CrcMismatchOfASlideIsNotCheckedAndTheSlideConverts()
    {
        byte[] bytes = Deck().ToBytes();
        ZipForge.SetCrc(bytes, "ppt/slides/slide2.xml", 0xDEADBEEF);

        Assert.Equal(Converts(Deck().ToBytes()), Converts(bytes));
    }

    [Fact]
    public void PS_ERR_02_DuplicateEntryNamesGiveTheSlideThatZipArchiveFindsFirst()
    {
        List<(string Name, byte[] Content)> parts = ZipForge.ReadAll(Deck(1).ToBytes());
        parts.Add(("ppt/slides/slide1.xml", Encoding.UTF8.GetBytes(Pml.Slide(Pml.Title("Second copy")))));
        byte[] bytes = DeckBuilder.Zip(parts);
        string chosen;
        using (var archive = new System.IO.Compression.ZipArchive(new MemoryStream(bytes)))
        {
            using var reader = new StreamReader(archive.GetEntry("ppt/slides/slide1.xml")!.Open());
            chosen = reader.ReadToEnd();
        }

        string markdown = Converts(bytes);

        string expectedTitle = chosen.Contains("Second copy", StringComparison.Ordinal) ? "Second copy" : "Slide 1";
        Assert.StartsWith($"# Slide 1: {expectedTitle}\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Open_InputThatCannotSeekIsRefusedByTheSynchronousPath()
    {
        using var stream = new NonSeekableStream(Deck().ToBytes());

        Assert.Throws<InvalidOperationException>(() => PptxDocument.Open(stream));
    }

    [Fact]
    public async Task Convert_InputThatCannotSeekGivesTheOutputOfAFile()
    {
        byte[] bytes = Deck().ToBytes();
        using var stream = new NonSeekableStream(bytes, chunk: 7);
        await using PptxDocument document = await PptxDocument.OpenAsync(stream, TestContext.Current.CancellationToken);

        Assert.Equal(TestSupport.Convert.ToMarkdown(bytes), document.ConvertToString());
    }

    [Fact]
    public void Convert_LayoutCacheOfOneEntryGivesTheOutputOfTheDefaultCacheWithManyAlternatingLayouts()
    {
        var deck = new DeckBuilder();
        for (int layout = 1; layout <= 300; layout++)
        {
            deck.Layout(layout, Pml.Title("x") + Pml.Body("y"));
        }

        for (int i = 0; i < 600; i++)
        {
            deck.Slide(Pml.Shape("idx=\"1\"", Pml.TextBody($"item {i}")), layout: (i % 300) + 1);
        }

        byte[] bytes = deck.ToBytes();

        Assert.Equal(Converts(bytes), Converts(bytes, new PptxLimits { MaxLayoutCacheEntries = 1 }));
    }
}
