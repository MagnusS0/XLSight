using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

public sealed class SlideFlagsTests
{
    private static string Markdown(DeckBuilder deck, PptxMarkdownOptions? options = null) => TestSupport.Convert.ToHeadings(deck, options);

    [Fact]
    public void PS_SLD_03_PlainSlideHasNoFlagsComment()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("Plain"));

        Assert.DoesNotContain("<!--", Markdown(deck), StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SLD_03_HiddenSlideIsFlaggedAfterItsHeading()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("Backup"), hidden: true);

        Assert.Equal("# Slide 1: Backup\n\n<!-- slide 1 hidden -->\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_03_SlideInASectionIsFlaggedWithTheSectionName()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("One")).Section("Results", 1);

        Assert.Equal("# Slide 1: One\n\n<!-- slide 1 section=\"Results\" -->\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_03_HiddenSlideInASectionHasOneComment()
    {
        var deck = new DeckBuilder().Slide(Pml.Body("x"), hidden: true).Section("Appendix", 1);

        Assert.Equal("# Slide 1\n\n<!-- slide 1 hidden section=\"Appendix\" -->\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_07_EverySlideOfASectionRepeatsTheSectionName()
    {
        var deck = new DeckBuilder()
            .Slide(Pml.Title("A"))
            .Slide(Pml.Title("B"))
            .Slide(Pml.Title("C"))
            .Section("First", 1, 2)
            .Section("Second", 3);

        Assert.Equal(
            "# Slide 1: A\n\n<!-- slide 1 section=\"First\" -->\n\n# Slide 2: B\n\n<!-- slide 2 section=\"First\" -->\n\n# Slide 3: C\n\n<!-- slide 3 section=\"Second\" -->\n",
            Markdown(deck));
    }

    [Fact]
    public void PS_SLD_07_SlideInNoSectionHasNoSectionAttribute()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A")).Slide(Pml.Title("B")).Section("Only", 2);

        Assert.Equal("# Slide 1: A\n\n# Slide 2: B\n\n<!-- slide 2 section=\"Only\" -->\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_07_SectionListsMayNameSlidesInAnotherOrderThanTheSlideList()
    {
        // The section lists slide 2 before slide 1. The slide list keeps the order.
        var deck = new DeckBuilder().Slide(Pml.Title("A")).Slide(Pml.Title("B")).Section("Both", 2, 1);

        Assert.Equal(
            "# Slide 1: A\n\n<!-- slide 1 section=\"Both\" -->\n\n# Slide 2: B\n\n<!-- slide 2 section=\"Both\" -->\n",
            Markdown(deck));
    }

    [Fact]
    public void PS_SLD_07_SlideThatTwoSectionsListBelongsToTheFirst()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A")).Section("First", 1).Section("Second", 1);

        Assert.Contains("section=\"First\"", Markdown(deck), StringComparison.Ordinal);
        Assert.DoesNotContain("Second", Markdown(deck), StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SLD_07_SectionNameIsSanitisedForAComment()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A")).Section("Q1 \"draft\" -- <b>x</b>\r\nnext", 1);

        Assert.Equal("# Slide 1: A\n\n<!-- slide 1 section=\"Q1  draft  -   b x /b  next\" -->\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_07_SectionNameIsCutAt256Bytes()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A")).Section(new string('é', 200), 1);

        string markdown = Markdown(deck);

        Assert.Contains($"section=\"{new string('é', 128)}\"", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SLD_07_SectionWithNoNameWritesNoSectionAttribute()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A")).Section(string.Empty, 1);

        Assert.Equal("# Slide 1: A\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_06_HiddenSlidesAreSkippedWithoutRenumbering()
    {
        var deck = new DeckBuilder()
            .Slide(Pml.Title("One"))
            .Slide(Pml.Title("Two"), hidden: true)
            .Slide(Pml.Title("Three"));

        string markdown = Markdown(deck, new PptxMarkdownOptions { IncludeHiddenSlides = false });

        Assert.Equal("# Slide 1: One\n\n# Slide 3: Three\n", markdown);
    }

    [Fact]
    public void PS_SLD_06_HiddenSlidesAreWrittenByDefault()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("One")).Slide(Pml.Title("Two"), hidden: true);

        Assert.Equal("# Slide 1: One\n\n# Slide 2: Two\n\n<!-- slide 2 hidden -->\n", Markdown(deck));
    }

    [Theory]
    [InlineData("show=\"0\"")]
    [InlineData("show=\"false\"")]
    public void PS_SLD_06_ShowAttributeOffMeansHidden(string attribute)
    {
        var deck = new DeckBuilder().Slide(Pml.Title("Off"));
        byte[] bytes = deck.Part("ppt/slides/slide1.xml", Pml.Part("sld", Pml.Title("Off"), attribute)).ToBytes();

        Assert.Contains("hidden", TestSupport.Convert.ToHeadings(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SLD_06_ShowAttributeOnMeansVisible()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("On"));
        byte[] bytes = deck.Part("ppt/slides/slide1.xml", Pml.Part("sld", Pml.Title("On"), "show=\"1\"")).ToBytes();

        Assert.Equal("# Slide 1: On\n", TestSupport.Convert.ToHeadings(bytes));
    }

    [Fact]
    public void PS_SLD_06_ResultCountsSkippedHiddenSlidesInTheDeckButNotAsWritten()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("One")).Slide(Pml.Title("Two"), hidden: true).Slide(Pml.Title("Three"), hidden: true);

        PptxMarkdownResult result = TestSupport.Convert.ToResult(deck, new PptxMarkdownOptions { IncludeHiddenSlides = false });

        Assert.Equal(3, result.SlideCount);
        Assert.Equal(1, result.SlidesWritten);
        Assert.Equal(1, result.LastCompleteSlide);
    }
}
