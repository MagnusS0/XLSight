using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// The click link of a shape: PS-TXT-11 (row PS-EXC-18).
public sealed class ShapeLinkTests
{
    private const string Click = "<a:hlinkClick r:id=\"rId5\"/>";

    private static DeckBuilder WithLink(string shapes, params string[] relationships) =>
        new DeckBuilder().Slide(shapes)
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf([Pml.LayoutRelationship(), Pml.Rel("rId2", "image", "../media/image1.png"), .. relationships]))
            .Part("ppt/media/image1.png", [1, 2, 3]);

    private static string Convert(DeckBuilder deck) => TestSupport.Convert.ToMarkdown(deck);

    private static DeckBuilder External(string shapes, string url = "https://example.com/a") =>
        WithLink(shapes, Pml.ExternalRelationship("rId5", url));

    [Fact]
    public void PS_TXT_11_ClickLinkOfATextShapeIsALineAfterItsText()
    {
        DeckBuilder deck = External(Pml.Shape(null, Pml.TextBody("Button"), cNvPrChildren: Click));

        Assert.Equal("# Slide 1\n\nButton\n\n[Link](https://example.com/a)\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_ClickLinkOfAPictureIsALineAfterTheImage()
    {
        DeckBuilder deck = External(Pml.Picture("descr=\"Logo\"", cNvPrChildren: Click));

        Assert.Equal("# Slide 1\n\n![Logo](ppt/media/image1.png)\n\n[Link](https://example.com/a)\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_ClickLinkOfAShapeWithoutTextIsALineOfItsOwn()
    {
        DeckBuilder deck = External(Pml.Shape(null, "<p:txBody><a:bodyPr/><a:lstStyle/><a:p/></p:txBody>", cNvPrChildren: Click));

        Assert.Equal("# Slide 1\n\n[Link](https://example.com/a)\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_ClickLinkOfATableIsALineAfterTheTable()
    {
        DeckBuilder deck = External(Pml.Frame($"<a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"1\"/></a:tblGrid>{Pml.Tr(Pml.Tc("cell"))}</a:tbl>", cNvPrChildren: Click));

        Assert.Equal("# Slide 1\n\n|  |\n| --- |\n| cell |\n\n[Link](https://example.com/a)\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_ClickLinkToASlideIsASlideReference()
    {
        DeckBuilder deck = WithLink(
                Pml.Shape(null, Pml.TextBody("Next"), cNvPrChildren: "<a:hlinkClick r:id=\"rId5\" action=\"ppaction://hlinksldjump\"/>"),
                Pml.SlideRelationship("rId5", "slide2.xml"))
            .Slide(Pml.Title("Target"));

        Assert.Equal("# Slide 1\n\nNext\n\n[Link](#slide-2)\n\n# Slide 2: Target\n", Convert(deck));
    }

    [Theory]
    [InlineData("<a:hlinkClick r:id=\"\" action=\"ppaction://media\"/>")]
    [InlineData("<a:hlinkClick r:id=\"rId5\" action=\"ppaction://hlinkfile\"/>")]
    [InlineData("<a:hlinkClick r:id=\"rId99\"/>")]
    [InlineData("<a:hlinkClick/>")]
    [InlineData("<a:hlinkHover r:id=\"rId5\"/>")]
    public void PS_TXT_11_OtherActionsMissingRelationshipsAndMouseOverWriteNoLink(string link)
    {
        DeckBuilder deck = External(Pml.Shape(null, Pml.TextBody("Text"), cNvPrChildren: link));

        Assert.Equal("# Slide 1\n\nText\n", Convert(deck));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html;base64,AAAA")]
    [InlineData("vbscript:x")]
    public void PS_TXT_11_ClickLinkWithAnUnusableSchemeWritesNoLink(string url)
    {
        DeckBuilder deck = External(Pml.Shape(null, Pml.TextBody("Text"), cNvPrChildren: Click), url);

        Assert.Equal("# Slide 1\n\nText\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_ClickLinkToAPartThatIsNoSlideWritesNoLink()
    {
        DeckBuilder deck = WithLink(
            Pml.Shape(null, Pml.TextBody("Next"), cNvPrChildren: "<a:hlinkClick r:id=\"rId5\" action=\"ppaction://hlinksldjump\"/>"),
            Pml.SlideRelationship("rId5", "missing.xml"));

        Assert.Equal("# Slide 1\n\nNext\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_HiddenDecorativeAndTitleShapesWriteNoLink()
    {
        string hidden = Pml.Shape(null, Pml.TextBody("Hidden"), "hidden=\"1\"", Click);
        string decorative = Pml.Picture(cNvPrChildren: Click + Pml.Decorative());
        string title = Pml.Shape("type=\"title\"", Pml.TextBody("Heading"), cNvPrChildren: Click);
        DeckBuilder deck = External(title + hidden + decorative);

        Assert.Equal("# Slide 1: Heading\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_ClickLinkOfAShapeInANotesPageIsALineInTheNotes()
    {
        string notes = Pml.Part("notes", Pml.Shape("type=\"body\" idx=\"1\"", Pml.TextBody("Note"), cNvPrChildren: Click));
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T")).NotesPart(notes)
            .Part("ppt/notesSlides/_rels/notesSlide1.xml.rels", Pml.RelationshipsOf(Pml.ExternalRelationship("rId5", "https://example.com/n")));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\nNote\n\n[Link](https://example.com/n)\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_LinkLineDoesNotChangeTheLinksOfRuns()
    {
        string shape = Pml.Shape(null, $"<p:txBody><a:bodyPr/><a:lstStyle/>{Pml.P(Pml.Run("run", children: Pml.HlinkClick("rId6")))}</p:txBody>", cNvPrChildren: Click);
        DeckBuilder deck = WithLink(shape, Pml.ExternalRelationship("rId5", "https://example.com/shape"), Pml.ExternalRelationship("rId6", "https://example.com/run"));

        Assert.Equal("# Slide 1\n\n[run](https://example.com/run)\n\n[Link](https://example.com/shape)\n", Convert(deck));
    }

    private static string RunShape(string relationshipId, string text = "run") =>
        Pml.Shape(null, $"<p:txBody><a:bodyPr/><a:lstStyle/>{Pml.P(Pml.Run(text, children: Pml.HlinkClick(relationshipId)))}</p:txBody>", cNvPrChildren: Click);

    [Fact]
    public void PS_TXT_11_ClickLinkIsNotWrittenWhenARunOfTheSameShapeWroteTheSameUrl()
    {
        DeckBuilder deck = WithLink(RunShape("rId6"), Pml.ExternalRelationship("rId5", "https://example.com/a"), Pml.ExternalRelationship("rId6", "https://example.com/a"));

        Assert.Equal("# Slide 1\n\n[run](https://example.com/a)\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_ClickLinkIsNotWrittenWhenAnyRunOfTheShapeWroteTheSameUrl()
    {
        string shape = Pml.Shape(
            null,
            $"<p:txBody><a:bodyPr/><a:lstStyle/>{Pml.P(Pml.Run("one", children: Pml.HlinkClick("rId7")) + Pml.Run("two", children: Pml.HlinkClick("rId6")))}</p:txBody>",
            cNvPrChildren: Click);
        DeckBuilder deck = WithLink(shape, Pml.ExternalRelationship("rId5", "https://example.com/a"), Pml.ExternalRelationship("rId6", "https://example.com/a"), Pml.ExternalRelationship("rId7", "https://example.com/b"));

        Assert.Equal("# Slide 1\n\n[one](https://example.com/b)[two](https://example.com/a)\n", Convert(deck));
    }

    [Theory]
    [InlineData("https://example.com/A")]
    [InlineData("https://example.com/a/")]
    [InlineData("HTTPS://example.com/a")]
    [InlineData("https://example.com/b")]
    public void PS_TXT_11_ClickLinkIsWrittenWhenTheUrlOfTheRunDiffersInAnyByte(string runUrl)
    {
        DeckBuilder deck = WithLink(RunShape("rId6"), Pml.ExternalRelationship("rId5", "https://example.com/a"), Pml.ExternalRelationship("rId6", runUrl));

        Assert.Equal($"# Slide 1\n\n[run]({runUrl})\n\n[Link](https://example.com/a)\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_ClickLinkIsWrittenWhenOnlyAnotherShapeOfTheSlideWroteTheSameUrl()
    {
        string textShape = Pml.Shape(null, $"<p:txBody><a:bodyPr/><a:lstStyle/>{Pml.P(Pml.Run("run", children: Pml.HlinkClick("rId6")))}</p:txBody>");
        string picture = Pml.Picture("descr=\"Logo\"", cNvPrChildren: Click);
        DeckBuilder deck = WithLink(textShape + picture, Pml.ExternalRelationship("rId5", "https://example.com/a"), Pml.ExternalRelationship("rId6", "https://example.com/a"));

        Assert.Equal("# Slide 1\n\n[run](https://example.com/a)\n\n![Logo](ppt/media/image1.png)\n\n[Link](https://example.com/a)\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_EachShapeDecidesForItselfWhenTwoShapesShareAUrl()
    {
        DeckBuilder deck = WithLink(
            RunShape("rId6", "one") + Pml.Shape(null, Pml.TextBody("plain"), cNvPrChildren: Click) + RunShape("rId6", "two"),
            Pml.ExternalRelationship("rId5", "https://example.com/a"),
            Pml.ExternalRelationship("rId6", "https://example.com/a"));

        Assert.Equal("# Slide 1\n\n[one](https://example.com/a)\n\nplain\n\n[Link](https://example.com/a)\n\n[two](https://example.com/a)\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_ClickLinkIsNotWrittenWhenACellOfTheTableWroteTheSameUrl()
    {
        string cell = Pml.TcOf(string.Empty, Pml.P(Pml.Run("cell", children: Pml.HlinkClick("rId6"))));
        DeckBuilder deck = WithLink(
            Pml.Frame($"<a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"1\"/></a:tblGrid>{Pml.Tr(cell)}</a:tbl>", cNvPrChildren: Click),
            Pml.ExternalRelationship("rId5", "https://example.com/a"),
            Pml.ExternalRelationship("rId6", "https://example.com/a"));

        Assert.Equal("# Slide 1\n\n|  |\n| --- |\n| [cell](https://example.com/a) |\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_ClickLinkToASlideIsNotWrittenWhenARunOfTheShapeJumpsToTheSameSlide()
    {
        string jump = "<a:hlinkClick r:id=\"rId5\" action=\"ppaction://hlinksldjump\"/>";
        string shape = Pml.Shape(null, $"<p:txBody><a:bodyPr/><a:lstStyle/>{Pml.P(Pml.Run("Next", children: jump))}</p:txBody>", cNvPrChildren: jump);
        DeckBuilder deck = WithLink(shape, Pml.SlideRelationship("rId5", "slide2.xml")).Slide(Pml.Title("Target"));

        Assert.Equal("# Slide 1\n\n[Next](#slide-2)\n\n# Slide 2: Target\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_11_ClickLinkIsNotWrittenWhenARunOfTheShapeInTheNotesWroteTheSameUrl()
    {
        string notes = Pml.Part("notes", Pml.Shape("type=\"body\" idx=\"1\"", $"<p:txBody><a:bodyPr/><a:lstStyle/>{Pml.P(Pml.Run("note", children: Pml.HlinkClick("rId6")))}</p:txBody>", cNvPrChildren: Click));
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T")).NotesPart(notes)
            .Part("ppt/notesSlides/_rels/notesSlide1.xml.rels", Pml.RelationshipsOf(Pml.ExternalRelationship("rId5", "https://example.com/n"), Pml.ExternalRelationship("rId6", "https://example.com/n")));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\n[note](https://example.com/n)\n", Convert(deck));
    }
}
