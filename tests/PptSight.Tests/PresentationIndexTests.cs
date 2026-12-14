using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

public sealed class PresentationIndexTests
{
    private static PresentationIndex Index(DeckBuilder deck, PptxLimits? limits = null)
    {
        using PptxPackage package = PptxPackage.Open(deck.ToStream(), limits);
        return package.Presentation;
    }

    [Fact]
    public void SlidesFollowTheSlideListWithIdsAndEntries()
    {
        PresentationIndex index = Index(new DeckBuilder().ReversePartNames().Slide(Pml.Title("A")).Slide(Pml.Title("B")));

        Assert.Equal(2, index.Slides.Length);
        Assert.Equal(256u, index.Slides[0].SlideId);
        Assert.Equal(257u, index.Slides[1].SlideId);
        Assert.All(index.Slides, slide => Assert.True(slide.EntryIndex >= 0));
        Assert.NotEqual(index.Slides[0].EntryIndex, index.Slides[1].EntryIndex);
    }

    [Fact]
    public void PartNamesMapToSlideNumbers()
    {
        PresentationIndex index = Index(new DeckBuilder().ReversePartNames().Slide(Pml.Title("A")).Slide(Pml.Title("B")).DanglingSlide());

        // The parts are named in reverse order: slide 1 is slide3.xml and slide 2 is slide2.xml. Slide 3 names a part that is not there.
        Assert.True(index.TryGetSlideNumber("ppt/slides/slide3.xml", out int first));
        Assert.True(index.TryGetSlideNumber("PPT/slides/slide2.xml", out int second));
        Assert.True(index.TryGetSlideNumber("ppt/slides/missing.xml", out int third));
        Assert.False(index.TryGetSlideNumber("ppt/slides/slide1.xml", out _));
        Assert.Equal([1, 2, 3], [first, second, third]);
    }

    [Fact]
    public void DanglingSlideHasNoEntry()
    {
        PresentationIndex index = Index(new DeckBuilder().Slide(Pml.Title("A")).DanglingSlide());

        Assert.Equal(-1, index.Slides[1].EntryIndex);
        Assert.Equal(257u, index.Slides[1].SlideId);
    }

    [Fact]
    public void SectionsGiveMembershipByIdAndNamesAreKept()
    {
        PresentationIndex index = Index(new DeckBuilder().Slide(Pml.Title("A")).Slide(Pml.Title("B")).Slide(Pml.Title("C")).Section("One", 3).Section("Two", 1));

        Assert.Equal(1, index.Slides[0].Section);
        Assert.Equal(-1, index.Slides[1].Section);
        Assert.Equal(0, index.Slides[2].Section);
        Assert.Equal("One"u8.ToArray(), index.SectionNames[0]);
        Assert.Equal("Two"u8.ToArray(), index.SectionNames[1]);
    }

    [Fact]
    public void SectionExtensionWithAnotherUriIsIgnored()
    {
        string withOtherUri = System.Text.Encoding.UTF8.GetString(
            DeckZip.Read(new DeckBuilder().Slide(Pml.Title("A")).Section("Hidden", 1).ToBytes(), "ppt/presentation.xml"))
            .Replace(Pml.SectionExtensionUri, "{00000000-0000-0000-0000-000000000000}", StringComparison.Ordinal);

        PresentationIndex index = Index(new DeckBuilder().Slide(Pml.Title("A")).Part("ppt/presentation.xml", withOtherUri));

        Assert.Empty(index.SectionNames);
        Assert.Equal(-1, index.Slides[0].Section);
    }

    [Fact]
    public void SectionCountIsLimited()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("A")).Slide(Pml.Title("B")).Slide(Pml.Title("C"))
            .Section("S1", 1).Section("S2", 2).Section("S3", 3);

        PresentationIndex index = Index(deck, new PptxLimits { MaxSections = 2 });

        Assert.Equal(2, index.SectionNames.Length);
        Assert.Equal(-1, index.Slides[2].Section);
    }

    [Fact]
    public void FirstSlideNumberIsReadFromTheRootAndDefaultsToOne()
    {
        Assert.Equal(1, Index(new DeckBuilder().Slide(Pml.Title("A"))).FirstSlideNumber);
        Assert.Equal(7, Index(new DeckBuilder().FirstSlideNumber(7).Slide(Pml.Title("A"))).FirstSlideNumber);
        Assert.Equal(0, Index(new DeckBuilder().FirstSlideNumber(0).Slide(Pml.Title("A"))).FirstSlideNumber);
    }

    [Fact]
    public void SlideIdListOfAnotherNamespaceIsNotTheSlideList()
    {
        const string Presentation = """
            <?xml version="1.0"?><p:presentation xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"
              xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <p14:sldIdLst><p14:sldId id="999" r:id="rId10"/></p14:sldIdLst>
              <p:sldIdLst><p:sldId id="256" r:id="rId10"/></p:sldIdLst>
            </p:presentation>
            """;
        PresentationIndex index = Index(new DeckBuilder().Slide(Pml.Title("A")).Part("ppt/presentation.xml", Presentation));

        Assert.Equal(256u, Assert.Single(index.Slides).SlideId);
    }
}
