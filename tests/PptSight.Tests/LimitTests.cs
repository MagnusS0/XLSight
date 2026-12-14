using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

public sealed class LimitTests
{
    private static DeckBuilder Deck(int slides = 3)
    {
        var deck = new DeckBuilder();
        for (int i = 0; i < slides; i++)
        {
            deck.Slide(Pml.Title("T"));
        }

        return deck;
    }

    private static PptSightException OpenFails(byte[] bytes, PptxLimits limits) =>
        Assert.Throws<PptSightException>(() => PptxDocument.Open(new MemoryStream(bytes), limits));

    [Fact]
    public void PS_LIM_01_TooManyZipEntriesFailsTheOpen()
    {
        PptSightException exception = OpenFails(Deck().ToBytes(), new PptxLimits { MaxPackageEntries = 5 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_LIM_01_LargeCentralDirectoryFailsTheOpen()
    {
        PptSightException exception = OpenFails(Deck().ToBytes(), new PptxLimits { MaxCentralDirectoryBytes = 100 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_LIM_01_TooManySlidesFailsTheOpen()
    {
        PptSightException exception = OpenFails(Deck(4).ToBytes(), new PptxLimits { MaxSlides = 3 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_LIM_01_SlideCountAtTheLimitOpens()
    {
        using PptxDocument document = PptxDocument.Open(Deck(3).ToStream(), new PptxLimits { MaxSlides = 3 });

        Assert.Contains("# Slide 3: T", document.ConvertToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void PS_LIM_01_LargePresentationPartFailsTheOpen()
    {
        PptSightException exception = OpenFails(Deck(40).ToBytes(), new PptxLimits { MaxAuxiliaryPartBytes = 512 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_LIM_01_LargeSlidePartFailsTheConversion()
    {
        byte[] bytes = new DeckBuilder().Slide(Pml.Title("T") + Pml.TextBox(new string('x', 5000))).ToBytes();

        PptSightException exception = TestSupport.Convert.Fails(bytes, limits: new PptxLimits { MaxSlidePartBytes = 2000 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_LIM_01_InflateBudgetOfTheConversionIsShared()
    {
        // Each slide is under the part limit. All of them together pass the budget.
        var deck = new DeckBuilder();
        for (int i = 0; i < 6; i++)
        {
            deck.Slide(Pml.TextBox(new string('x', 3000)) + Pml.Title("T"));
        }

        PptSightException exception = TestSupport.Convert.Fails(deck.ToBytes(), limits: new PptxLimits { MaxInflateBytes = 20_000 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_LIM_01_StartTagOverTheLimitInThePresentationPartFailsTheOpen()
    {
        string presentation = $"""<?xml version="1.0"?><p:presentation xmlns:p="{Pml.PresentationNamespace}" note="{new string('x', 5000)}"><p:sldIdLst/></p:presentation>""";
        byte[] bytes = new DeckBuilder().Part("ppt/presentation.xml", presentation).ToBytes();

        PptSightException exception = OpenFails(bytes, new PptxLimits { MaxTagBytes = 2048 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_LIM_01_ElementNestingOverTheLimitFailsTheConversion()
    {
        string nested = string.Concat(Enumerable.Repeat("<a:x>", 40)) + string.Concat(Enumerable.Repeat("</a:x>", 40));
        byte[] bytes = new DeckBuilder().Slide(Pml.Title("T")).ToBytes();
        byte[] deep = new DeckBuilder().Slide(Pml.Title("T")).Part("ppt/slides/slide1.xml", Pml.Slide(Pml.Shape("type=\"body\"", "<p:txBody>" + nested + "</p:txBody>") + Pml.Title("T"))).ToBytes();

        PptSightException exception = TestSupport.Convert.Fails(deep, limits: new PptxLimits { MaxElementDepth = 20 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
        Assert.Equal("# Slide 1: T\n", TestSupport.Convert.ToMarkdown(bytes, limits: new PptxLimits { MaxElementDepth = 20 }));
    }

    [Fact]
    public void PS_LIM_01_GroupNestingOverTheLimitFailsTheConversion()
    {
        string groups = Pml.Group(Pml.Group(Pml.Group(Pml.Title("Deep"))));
        byte[] bytes = new DeckBuilder().Slide(groups).ToBytes();

        PptSightException exception = TestSupport.Convert.Fails(bytes, limits: new PptxLimits { MaxGroupDepth = 2 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
        Assert.Equal("# Slide 1: Deep\n", TestSupport.Convert.ToMarkdown(bytes, limits: new PptxLimits { MaxGroupDepth = 3 }));
    }

    [Fact]
    public void PS_LIM_01_PartThatInflatesByMoreThanTheRatioFails()
    {
        string padding = new(' ', 600_000);
        byte[] bytes = new DeckBuilder().Slide(Pml.Title("T") + Pml.TextBox(padding)).ToBytes();

        PptSightException exception = TestSupport.Convert.Fails(bytes, limits: new PptxLimits { RatioCheckThresholdBytes = 1000, MaxInflateRatio = 8 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public async Task PS_LIM_01_InputThatCannotSeekAndPassesTheCopyLimitFails()
    {
        byte[] bytes = Deck().ToBytes();
        using var stream = new NonSeekableStream(bytes);

        PptSightException exception = await Assert.ThrowsAsync<PptSightException>(
            () => PptxDocument.OpenAsync(stream, new PptxLimits { MaxBufferedInputBytes = bytes.Length - 1 }, CancellationToken.None));

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_LIM_01_DefaultLimitsAreSizedForDecks()
    {
        PptxLimits limits = PptxLimits.Default;

        Assert.Equal(2048, limits.MaxPackageEntries);
        Assert.Equal(1000, limits.MaxSlides);
        Assert.Equal(16L * 1024 * 1024, limits.MaxSlidePartBytes);
        Assert.Equal(128L * 1024 * 1024, limits.MaxInflateBytes);
        Assert.Equal(32, limits.MaxGroupDepth);
        Assert.Equal(64 * 1024, limits.MaxTagBytes);
        Assert.Equal(256, limits.MaxLayoutCacheEntries);
        Assert.Equal(1024, limits.MaxHeadingBytes);
        Assert.Equal(256, limits.MaxSectionNameBytes);
        Assert.Equal(64L * 1024 * 1024, limits.MaxBufferedInputBytes);
    }
}
