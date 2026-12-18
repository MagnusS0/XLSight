using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// The rows of the exclusion table: PS-EXC-*.
public sealed class ExclusionTests
{
    private static string Convert(DeckBuilder deck, PptxMarkdownOptions? options = null) => TestSupport.Convert.ToMarkdown(deck, options);

    private static string OneSlide(string shapes) => Convert(new DeckBuilder().Slide(shapes));

    [Fact]
    public void PS_EXC_01_NotesAreWrittenByDefaultAndDroppedWhenIncludeNotesIsFalse()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.NotesBody("say this"));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\nsay this\n", Convert(deck));
        Assert.Equal("# Slide 1: T\n", Convert(deck, new PptxMarkdownOptions { IncludeNotes = false }));
    }

    [Fact]
    public void PS_EXC_02_HiddenSlidesAreWrittenAndFlaggedAndSkippedWithoutRenumbering()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A"), hidden: true).Slide(Pml.Title("B"));

        Assert.Equal("# Slide 1: A\n\n<!-- slide 1 hidden -->\n\n# Slide 2: B\n", Convert(deck));
        Assert.Equal("# Slide 2: B\n", Convert(deck, new PptxMarkdownOptions { IncludeHiddenSlides = false }));
    }

    [Fact]
    public void PS_EXC_03_DateAndSlideNumberPlaceholdersAreNotWritten()
    {
        string shapes = Pml.Shape("type=\"dt\" idx=\"10\"", Pml.TextBody("12/14/2026"))
            + Pml.Shape("type=\"sldNum\" idx=\"11\"", Pml.TextBody("7"))
            + Pml.TextBox("kept");

        Assert.Equal("# Slide 1\n\nkept\n", OneSlide(shapes));
    }

    [Fact]
    public void PS_EXC_04_FooterPlaceholderTextIsNotWritten()
    {
        string shapes = Pml.Shape("type=\"ftr\" idx=\"12\"", Pml.TextBody("Confidential")) + Pml.TextBox("kept");

        Assert.Equal("# Slide 1\n\nkept\n", OneSlide(shapes));
    }

    [Fact]
    public void PS_EXC_05_StaticTextOfALayoutAndAMasterIsNotWritten()
    {
        DeckBuilder deck = new DeckBuilder()
            .Master(1, Pml.TextBox("Master logo text"))
            .Layout(1, Pml.Title("t") + Pml.TextBox("Layout static text"))
            .Slide(Pml.Title("Own"));

        Assert.Equal("# Slide 1: Own\n", Convert(deck));
    }

    [Fact]
    public void PS_EXC_06_PromptTextOfAPlaceholderIsNotWritten()
    {
        // The default layout holds the prompt text "Click to edit Master title style".
        string emptyPlaceholders = Pml.Shape("type=\"title\"", "<p:txBody><a:bodyPr/><a:lstStyle/><a:p/></p:txBody>")
            + Pml.Shape("type=\"body\" idx=\"1\"", "<p:txBody><a:bodyPr/><a:lstStyle/><a:p/></p:txBody>");

        Assert.Equal("# Slide 1\n", OneSlide(emptyPlaceholders));
    }

    [Fact]
    public void PS_EXC_10_TransitionsAndTimingAreNotWritten()
    {
        string slide = Pml.Slide(Pml.Title("T"))
            .Replace("</p:sld>", "<p:transition><p:fade/></p:transition><p:timing><p:tnLst><p:par><p:cTn id=\"1\"><p:childTnLst><p:set><p:to><p:strVal val=\"visible\"/></p:to></p:set></p:childTnLst></p:cTn></p:par></p:tnLst></p:timing></p:sld>", StringComparison.Ordinal);
        DeckBuilder deck = new DeckBuilder().Slide(string.Empty).Part("ppt/slides/slide1.xml", slide);

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_EXC_11_DecorativePictureIsNotWritten()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Picture("descr=\"Ornament\"", cNvPrChildren: Pml.Decorative()) + Pml.TextBox("kept"))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId2", "image", "../media/image1.png")))
            .Part("ppt/media/image1.png", [1, 2, 3]);

        Assert.Equal("# Slide 1\n\nkept\n", Convert(deck));
    }

    [Fact]
    public void PS_EXC_12_ConnectorsWithoutTextAreNotWritten()
    {
        const string Connector = "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"77\" name=\"Line\" descr=\"A line\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>";

        Assert.Equal("# Slide 1\n\nkept\n", OneSlide(Connector + Pml.TextBox("kept")));
    }

    [Fact]
    public void PS_EXC_13_DocumentPropertiesAreNotWritten()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T"))
            .Part(
                "docProps/core.xml",
                "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title>Deck title</dc:title><dc:creator>An Author</dc:creator></cp:coreProperties>");

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_EXC_15_PictureWithoutAltTextIsWrittenWithEmptyAlt()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Picture())
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId2", "image", "../media/image1.png")))
            .Part("ppt/media/image1.png", [1, 2, 3]);

        Assert.Equal("# Slide 1\n\n![](ppt/media/image1.png)\n", Convert(deck));
    }

    [Fact]
    public void PS_EXC_16_TitleAttributeIsAppendedToTheAltTextWhenItDiffers()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Picture("descr=\"Chart\" title=\"Sales\"") + Pml.Picture("descr=\"Same\" title=\"Same\"", "r:embed=\"rId2\""))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId2", "image", "../media/image1.png")))
            .Part("ppt/media/image1.png", [1, 2, 3]);

        Assert.Equal("# Slide 1\n\n![Chart Sales](ppt/media/image1.png)\n\n![Same](ppt/media/image1.png)\n", Convert(deck));
    }

    [Fact]
    public void PS_EXC_17_ShapeOutsideTheSlideAreaIsWrittenWithoutAMarker()
    {
        string offSlide = Pml.TextBox("far away").Replace("<a:off x=\"0\" y=\"0\"/>", "<a:off x=\"-99999999\" y=\"99999999\"/>", StringComparison.Ordinal);

        Assert.Equal("# Slide 1\n\nfar away\n", OneSlide(offSlide));
    }

    [Fact]
    public void PS_EXC_19_BaselineWritesSuperscriptAndSubscriptTags()
    {
        string shapes = Pml.Box(Pml.P(Pml.R("x"), Pml.Run("2", "baseline=\"30000\""), Pml.R(" y"), Pml.Run("i", "baseline=\"-25000\"")));

        Assert.Equal("# Slide 1\n\nx<sup>2</sup> y<sub>i</sub>\n", OneSlide(shapes));
    }

    [Fact]
    public void PS_EXC_21_SectionWithoutSlidesWritesNothing()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A")).Section("Empty").Section("Used", 1);

        Assert.Equal("# Slide 1: A\n\n<!-- slide 1 section=\"Used\" -->\n", Convert(deck));
    }

    [Fact]
    public void PS_EXC_22_StaticTextOfTheNotesMasterIsNotWritten()
    {
        var deck = new DeckBuilder()
            .NotesMaster(Pml.TextBox("Notes master static") + Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty)))
            .Slide(Pml.Title("T")).Notes(Pml.Shape("type=\"hdr\"", Pml.TextBody("Header text")) + Pml.NotesBody("the note"));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\nthe note\n", Convert(deck));
    }

    [Fact]
    public void PS_EXC_14_AltTextOnAShapeThatIsNoPictureIsAParagraphBeforeTheShape()
    {
        string markdown = OneSlide(Pml.Shape(null, Pml.TextBody("Body"), "descr=\"Shape description\""));

        Assert.Equal("# Slide 1\n\nShape description\n\nBody\n", markdown);
    }

    [Fact]
    public void PS_EXC_18_ClickLinkIsALineAndMouseOverLinkIsIgnored()
    {
        const string Hover = "<a:hlinkMouseOver r:id=\"rId6\"/>";
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Shape(null, Pml.TextBody("Click"), cNvPrChildren: "<a:hlinkClick r:id=\"rId5\"/>")
                + Pml.Shape(null, Pml.TextBody("Hover"), cNvPrChildren: Hover))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(
                Pml.LayoutRelationship(),
                Pml.ExternalRelationship("rId5", "https://example.com/click"),
                Pml.ExternalRelationship("rId6", "https://example.com/hover")));

        Assert.Equal("# Slide 1\n\nClick\n\n[Link](https://example.com/click)\n\nHover\n", Convert(deck));
    }

    [Fact]
    public void PS_EXC_27_AltTextThatHoldsDataIsTheMarkerAndTheDataIsNotWritten()
    {
        string markdown = OneSlide(Pml.Shape(null, Pml.TextBody("Body"), "descr=\"data:image/png;base64,iVBORw0KGgo=\""));

        Assert.Equal("# Slide 1\n\n\\[embedded data]\n\nBody\n", markdown);
        Assert.DoesNotContain("iVBOR", markdown, StringComparison.Ordinal);
    }
}
