using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

public sealed class SlideSelectionTests
{
    private static DeckBuilder FiveSlides()
    {
        var deck = new DeckBuilder();
        for (int i = 1; i <= 5; i++)
        {
            deck.Slide(Pml.Title($"T{i}"));
        }

        return deck;
    }

    private static string Markdown(DeckBuilder deck, PptxMarkdownOptions? options = null) => TestSupport.Convert.ToMarkdown(deck, options);

    [Fact]
    public void PS_DOC_01_OutputStartsWithTheFirstHeadingAndHasNoFrontMatter()
    {
        string markdown = Markdown(FiveSlides());

        Assert.StartsWith("# Slide 1: T1\n", markdown, StringComparison.Ordinal);
        Assert.EndsWith("# Slide 5: T5\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_DOC_01_PresentationWithoutSlidesGivesEmptyOutput()
    {
        var deck = new DeckBuilder();

        PptxMarkdownResult result = TestSupport.Convert.ToResult(deck);

        Assert.Equal(string.Empty, Markdown(deck));
        Assert.Equal(0, result.SlideCount);
        Assert.Equal(0, result.SlidesWritten);
        Assert.Equal(0, result.LastCompleteSlide);
        Assert.False(result.IsTruncated);
    }

    [Fact]
    public void PS_SLD_05_RangeSelectsSlidesByNumber()
    {
        string markdown = Markdown(FiveSlides(), new PptxMarkdownOptions { Slides = new SlideRange(2, 4) });

        Assert.Equal("# Slide 2: T2\n\n# Slide 3: T3\n\n# Slide 4: T4\n", markdown);
    }

    [Fact]
    public void PS_SLD_05_OpenRangeRunsToTheLastSlide()
    {
        string markdown = Markdown(FiveSlides(), new PptxMarkdownOptions { Slides = SlideRange.From(4) });

        Assert.Equal("# Slide 4: T4\n\n# Slide 5: T5\n", markdown);
    }

    [Fact]
    public void PS_SLD_05_RangeEndBeyondTheLastSlideIsClamped()
    {
        string markdown = Markdown(FiveSlides(), new PptxMarkdownOptions { Slides = new SlideRange(5, 50) });

        Assert.Equal("# Slide 5: T5\n", markdown);
    }

    [Fact]
    public void PS_SLD_05_RangeStartingAfterTheLastSlideSelectsNothing()
    {
        PptxMarkdownResult result = TestSupport.Convert.ToResult(FiveSlides(), new PptxMarkdownOptions { Slides = SlideRange.From(6) });

        Assert.Equal(5, result.SlideCount);
        Assert.Equal(0, result.SlidesWritten);
        Assert.Equal(0, result.BytesWritten);
    }

    [Fact]
    public void PS_SLD_05_DefaultRangeSelectsEverySlide()
    {
        string all = Markdown(FiveSlides());

        Assert.Equal(all, Markdown(FiveSlides(), new PptxMarkdownOptions { Slides = default(SlideRange) }));
    }

    [Fact]
    public void PS_SLD_05_RangeDoesNotReadTheSlidesOutsideIt()
    {
        // The parts of the slides outside the range are damaged. A conversion of slide 3 alone never opens them.
        DeckBuilder deck = FiveSlides()
            .Part("ppt/slides/slide1.xml", "<<< not xml")
            .Part("ppt/slides/slide5.xml", "<<< not xml");

        Assert.Equal("# Slide 3: T3\n", Markdown(deck, new PptxMarkdownOptions { Slides = new SlideRange(3, 3) }));
    }

    [Fact]
    public void PS_SLD_05_SlideInARangeIsTheSameBytesAsInTheFullOutput()
    {
        DeckBuilder deck = FiveSlides().Section("S", 3);
        string all = Markdown(deck);
        string one = Markdown(deck, new PptxMarkdownOptions { Slides = new SlideRange(3, 3) });

        Assert.Contains(one.TrimEnd('\n'), all, StringComparison.Ordinal);
        Assert.Equal("# Slide 3: T3\n\n<!-- slide 3 section=\"S\" -->\n", one);
    }

    [Fact]
    public void PS_SLD_04_NumberIsThePositionInTheSlideListNotTheFirstSlideNumber()
    {
        var deck = new DeckBuilder().FirstSlideNumber(10).Slide(Pml.Title("A")).Slide(Pml.Title("B"));

        Assert.Equal("# Slide 1: A\n\n# Slide 2: B\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_04_OptionsNeverRenumberTheSlides()
    {
        DeckBuilder deck = FiveSlides();
        string all = Markdown(deck);
        string tail = Markdown(deck, new PptxMarkdownOptions { Slides = SlideRange.From(3), IncludeHiddenSlides = false });

        Assert.EndsWith(tail, all, StringComparison.Ordinal);
        Assert.StartsWith("# Slide 3: T3\n", tail, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SLD_08_SlideOrderFollowsTheSlideListNotTheFileNames()
    {
        var deck = new DeckBuilder().ReversePartNames().Slide(Pml.Title("First")).Slide(Pml.Title("Second")).Slide(Pml.Title("Third"));

        Assert.Equal("# Slide 1: First\n\n# Slide 2: Second\n\n# Slide 3: Third\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_08_P14SlideListInASectionDoesNotReplaceTheSlideList()
    {
        // The section lists the slides in reverse order with p14:sldIdLst, which has the local name of p:sldIdLst.
        var deck = new DeckBuilder().Slide(Pml.Title("A")).Slide(Pml.Title("B")).Slide(Pml.Title("C")).Section("Reversed", 3, 2, 1);

        string markdown = Markdown(deck);

        Assert.Equal(["# Slide 1: A", "# Slide 2: B", "# Slide 3: C"], markdown.Split('\n').Where(static line => line.StartsWith("# ", StringComparison.Ordinal)).ToArray());
    }

    [Fact]
    public void PS_SLD_08_DanglingSlideRelationshipStillGetsANumberAndAHeading()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A")).DanglingSlide().Slide(Pml.Title("C"));

        PptxMarkdownResult result = TestSupport.Convert.ToResult(deck);

        Assert.Equal("# Slide 1: A\n\n# Slide 2\n\n# Slide 3: C\n", Markdown(deck));
        Assert.Equal(3, result.SlideCount);
        Assert.Equal(3, result.SlidesWritten);
        Assert.Equal(3, result.LastCompleteSlide);
    }

    [Fact]
    public void PS_SLD_08_SlideWithoutARelationshipIdIsDangling()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("A")).Slide(Pml.Title("B"));
        string presentation = System.Text.Encoding.UTF8.GetString(DeckZip.Read(deck.ToBytes(), "ppt/presentation.xml"))
            .Replace("r:id=\"rId10\"", string.Empty, StringComparison.Ordinal);
        deck.Part("ppt/presentation.xml", presentation);

        Assert.Equal("# Slide 1\n\n# Slide 2: B\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_08_OrphanSlidePartsAreNotSlides()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("Listed"))
            .Part("ppt/slides/slide99.xml", Pml.Slide(Pml.Title("Orphan")));

        Assert.Equal("# Slide 1: Listed\n", Markdown(deck));
    }

    [Theory]
    [InlineData("application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml")]
    [InlineData("application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml")]
    [InlineData("application/vnd.openxmlformats-officedocument.presentationml.template.main+xml")]
    [InlineData("application/vnd.ms-powerpoint.template.macroEnabled.main+xml")]
    [InlineData("application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml")]
    [InlineData("application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml")]
    public void PS_DOC_01_EveryPresentationVariantGivesTheSameOutput(string contentType)
    {
        var deck = new DeckBuilder().MainContentType(contentType).Slide(Pml.Title("Same"));

        Assert.Equal("# Slide 1: Same\n", Markdown(deck));
    }
}
