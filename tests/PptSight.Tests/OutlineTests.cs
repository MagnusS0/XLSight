using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

public sealed class OutlineTests
{
    private static IReadOnlyList<PptxSlideOutline> Outline(DeckBuilder deck)
    {
        using PptxDocument document = PptxDocument.Open(deck.ToStream());
        return document.ReadOutline(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void OutlineListsEverySlideWithItsNumberAndTitle()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("Intro")).Slide(Pml.Body("no title")).Slide(Pml.Title("End", "ctrTitle"));

        IReadOnlyList<PptxSlideOutline> outline = Outline(deck);

        Assert.Equal([1, 2, 3], outline.Select(static slide => slide.Number));
        Assert.Equal(["Intro", null, "End"], outline.Select(static slide => slide.Title));
    }

    [Fact]
    public void OutlineTitleIsPlainTextWithoutMarkdownEscapes()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("Q1 *revenue* <draft> #2"));

        Assert.Equal("Q1 *revenue* <draft> #2", Outline(deck)[0].Title);
    }

    [Fact]
    public void OutlineIncludesHiddenSlidesWithTheirFlagAndTitle()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("Shown")).Slide(Pml.Title("Backup"), hidden: true);

        IReadOnlyList<PptxSlideOutline> outline = Outline(deck);

        Assert.False(outline[0].IsHidden);
        Assert.True(outline[1].IsHidden);
        Assert.Equal("Backup", outline[1].Title);
    }

    [Fact]
    public void OutlineGivesTheSectionOfEachSlide()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A")).Slide(Pml.Title("B")).Slide(Pml.Title("C")).Section("Results", 2, 3);

        Assert.Equal([null, "Results", "Results"], Outline(deck).Select(static slide => slide.Section));
    }

    [Fact]
    public void OutlineMatchesTheMarkdownHeadings()
    {
        string typeless = Pml.Shape("idx=\"0\"", Pml.TextBody("From the layout"));
        var deck = new DeckBuilder()
            .Slide(typeless + Pml.Title("Explicit"))
            .Slide(typeless)
            .Slide(Pml.Title(new string('x', 1100)))
            .Slide(Pml.Body("no title"), hidden: true)
            .Slide(Pml.Title("*Escaped* #1"))
            .Section("Part \"two\"", 4, 5);
        byte[] bytes = deck.ToBytes();

        DeckProperties.AssertOutlineMatchesTheHeadings(bytes, DeckProperties.Convert(bytes));
    }

    [Fact]
    public void OutlineGivesNoSectionForASectionWithoutAName()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A")).Slide(Pml.Title("B")).Section(" \"\" ", 1).Section("Named", 2);

        Assert.Equal([null, "Named"], Outline(deck).Select(static slide => slide.Section));
    }

    [Fact]
    public void OutlineOfADanglingSlideHasNoTitle()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A")).DanglingSlide();

        IReadOnlyList<PptxSlideOutline> outline = Outline(deck);

        Assert.Equal(2, outline.Count);
        Assert.Null(outline[1].Title);
    }

    [Fact]
    public void OutlineOfADamagedSlideKeepsItsNumberAndHiddenFlag()
    {
        string full = Pml.Slide(Pml.Title("Secret"), hidden: true);
        string xml = full[..full.IndexOf("<p:cSld>", StringComparison.Ordinal)];
        var deck = new DeckBuilder().Slide(Pml.Title("x")).Part("ppt/slides/slide1.xml", xml).Slide(Pml.Title("Next"));

        IReadOnlyList<PptxSlideOutline> outline = Outline(deck);

        Assert.Equal([true, false], outline.Select(static slide => slide.IsHidden));
        Assert.Equal([null, "Next"], outline.Select(static slide => slide.Title));
    }

    [Fact]
    public void OutlineStopsAtACanceledToken()
    {
        using PptxDocument document = PptxDocument.Open(new DeckBuilder().Slide(Pml.Title("A")).ToStream());

        Assert.Throws<OperationCanceledException>(() => document.ReadOutline(new CancellationToken(canceled: true)));
    }

    [Fact]
    public void OutlineOfADisposedDocumentThrows()
    {
        PptxDocument document = PptxDocument.Open(new DeckBuilder().Slide(Pml.Title("A")).ToStream());
        document.Dispose();

        Assert.Throws<ObjectDisposedException>(() => document.ReadOutline(TestContext.Current.CancellationToken));
    }
}
