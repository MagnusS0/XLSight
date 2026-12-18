using System.Text;
using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// The line for embedded and linked objects: PS-OBJ-01 and PS-EXC-23. The payload of an object is never read.
public sealed class ObjectTests
{
    private const string OleUri = "http://schemas.openxmlformats.org/presentationml/2006/ole";
    private static string PreviewOf(string cNvPr = "", string cNvPrChildren = "", string blip = "r:embed=\"rId2\"") =>
        $"""<p:pic><p:nvPicPr><p:cNvPr id="9" name="preview" {cNvPr}>{cNvPrChildren}</p:cNvPr><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip {blip}/></p:blipFill><p:spPr/></p:pic>""";

    private static string Ole(string attributes, string kind = "<p:embed/>", string cNvPr = "", string? preview = null) =>
        Pml.Frame($"<p:oleObj name=\"Object\" r:id=\"rId3\" imgW=\"100\" imgH=\"100\" {attributes}>{kind}{preview}</p:oleObj>", OleUri, cNvPr);

    private static DeckBuilder Deck(string shapes) =>
        new DeckBuilder()
            .Slide(Pml.Title("T") + shapes)
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId2", "image", "../media/image1.emf"), Pml.Rel("rId3", "oleObject", "../embeddings/Microsoft_Excel_Worksheet.xlsx")))
            .Part("ppt/media/image1.emf", "preview bytes")
            .Part("ppt/embeddings/Microsoft_Excel_Worksheet.xlsx", "not a zip, never read");

    private static string Convert(DeckBuilder deck, PptxMarkdownOptions? options = null) => TestSupport.Convert.ToMarkdown(deck, options);

    [Fact]
    public void PS_OBJ_01_AnObjectWritesItsAltTextAndALineWithItsProgramIdentifier()
    {
        string markdown = Convert(Deck(Ole("progId=\"Excel.Sheet.12\"", cNvPr: "descr=\"Revenue by region\"")));

        Assert.Equal("# Slide 1: T\n\nRevenue by region\n\n> **[PptSight: embedded object (Excel.Sheet.12) not read]**\n", markdown);
    }

    [Fact]
    public void PS_OBJ_01_AnObjectWithoutAltTextWritesTheLineOnly()
    {
        Assert.Equal("# Slide 1: T\n\n> **[PptSight: embedded object (Word.Document.12) not read]**\n", Convert(Deck(Ole("progId=\"Word.Document.12\""))));
    }

    [Fact]
    public void PS_OBJ_01_AnObjectWithoutAProgramIdentifierWritesTheShortLine()
    {
        Assert.Equal("# Slide 1: T\n\n> **[PptSight: embedded object not read]**\n", Convert(Deck(Ole(string.Empty))));
        Assert.Equal("# Slide 1: T\n\n> **[PptSight: embedded object not read]**\n", Convert(Deck(Ole("progId=\"\""))));
    }

    [Fact]
    public void PS_OBJ_01_ALinkedObjectWritesTheSameLine()
    {
        Assert.Equal("# Slide 1: T\n\n> **[PptSight: embedded object (Excel.Sheet.12) not read]**\n", Convert(Deck(Ole("progId=\"Excel.Sheet.12\"", kind: "<p:link updateAutomatic=\"1\"/>"))));
    }

    [Fact]
    public void PS_OBJ_01_AnObjectInAlternateContentWritesOneLineFromTheFallback()
    {
        string choice = Ole("progId=\"Excel.Sheet.12\"", preview: string.Empty, cNvPr: "descr=\"Choice alt\"");
        string fallback = Ole("progId=\"Excel.Sheet.12\"", cNvPr: "descr=\"Fallback alt\"");
        string shapes = $"""<mc:AlternateContent><mc:Choice Requires="v">{choice}</mc:Choice><mc:Fallback>{fallback}</mc:Fallback></mc:AlternateContent>""";

        string markdown = Convert(Deck(shapes));

        Assert.Equal("# Slide 1: T\n\nFallback alt\n\n> **[PptSight: embedded object (Excel.Sheet.12) not read]**\n", markdown);
    }

    [Fact]
    public void PS_OBJ_01_TheProgramIdentifierIsCleanedAndCut()
    {
        string markdown = Convert(Deck(Ole("progId=\"A*B[C]D\\E&lt;F&gt;`G&amp;H\"")));

        Assert.Equal("# Slide 1: T\n\n> **[PptSight: embedded object (ABCDEFGH) not read]**\n", markdown);

        string longId = new string('é', 50);
        string cut = Convert(Deck(Ole($"progId=\"{longId}\"")));

        Assert.Equal($"# Slide 1: T\n\n> **[PptSight: embedded object ({new string('é', 32)}) not read]**\n", cut);
    }

    [Fact]
    public void PS_OBJ_01_ALineEndInTheIdentifierBecomesASpace()
    {
        Assert.Equal("# Slide 1: T\n\n> **[PptSight: embedded object (A B) not read]**\n", Convert(Deck(Ole("progId=\"A&#10;B\""))));
    }

    [Fact]
    public void PS_OBJ_01_EveryObjectOfASlideWritesALine()
    {
        string markdown = Convert(Deck(Ole("progId=\"Excel.Sheet.12\"") + Pml.TextBox("between") + Ole("progId=\"Visio.Drawing.15\"")));

        Assert.Equal(
            "# Slide 1: T\n\n> **[PptSight: embedded object (Excel.Sheet.12) not read]**\n\nbetween\n\n> **[PptSight: embedded object (Visio.Drawing.15) not read]**\n",
            markdown);
    }

    [Fact]
    public void PS_OBJ_01_AHiddenObjectWritesNothing()
    {
        Assert.Equal("# Slide 1: T\n", Convert(Deck(Ole("progId=\"Excel.Sheet.12\"", cNvPr: "hidden=\"1\" descr=\"gone\""))));
    }

    [Fact]
    public void PS_EXC_23_ThePayloadIsNeverReadWhetherItIsPresentMissingOrExternal()
    {
        DeckBuilder missing = Deck(Ole("progId=\"Excel.Sheet.12\"")).Remove("ppt/embeddings/Microsoft_Excel_Worksheet.xlsx");
        DeckBuilder external = Deck(Ole("progId=\"Excel.Sheet.12\""))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), $"""<Relationship Id="rId3" Type="{Pml.RelationshipNamespace}/oleObject" Target="file:///etc/passwd" TargetMode="External"/>"""));
        string expected = "# Slide 1: T\n\n> **[PptSight: embedded object (Excel.Sheet.12) not read]**\n";

        Assert.Equal(expected, Convert(Deck(Ole("progId=\"Excel.Sheet.12\""))));
        Assert.Equal(expected, Convert(missing));
        Assert.Equal(expected, Convert(external));
    }

    [Fact]
    public void PS_OBJ_01_AnObjectOnANotesPageWritesTheLineInTheNotes()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Ole("progId=\"Excel.Sheet.12\""));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\n> **[PptSight: embedded object (Excel.Sheet.12) not read]**\n", Convert(deck));
    }

    [Fact]
    public void PS_OBJ_01_AnObjectInAGroupWritesItsLine()
    {
        string markdown = Convert(Deck(Pml.Group(Ole("progId=\"Excel.Sheet.12\""))));

        Assert.Equal("# Slide 1: T\n\n> **[PptSight: embedded object (Excel.Sheet.12) not read]**\n", markdown);
    }

    [Fact]
    public void PS_OBJ_02_ThePreviewPictureIsWrittenAsAnImageAfterTheLine()
    {
        string markdown = Convert(Deck(Ole("progId=\"Excel.Sheet.12\"", cNvPr: "descr=\"Revenue by region\"", preview: PreviewOf("descr=\"Table as picture\""))));

        Assert.Equal("# Slide 1: T\n\nRevenue by region\n\n> **[PptSight: embedded object (Excel.Sheet.12) not read]**\n\n![Table as picture](ppt/media/image1.emf)\n", markdown);
    }

    [Fact]
    public void PS_OBJ_02_ThePictureWithoutAltTextHasEmptyAltTextAndTheBaseUrlApplies()
    {
        DeckBuilder deck = Deck(Ole("progId=\"Origin.Graph\"", preview: PreviewOf()));

        Assert.Equal("# Slide 1: T\n\n> **[PptSight: embedded object (Origin.Graph) not read]**\n\n![](ppt/media/image1.emf)\n", Convert(deck));
        Assert.Equal("# Slide 1: T\n\n> **[PptSight: embedded object (Origin.Graph) not read]**\n\n![](https://example.com/ppt/media/image1.emf)\n", Convert(deck, new PptxMarkdownOptions { ImageBaseUrl = "https://example.com/" }));
    }

    [Fact]
    public void PS_OBJ_02_AHiddenOrDecorativePreviewAndOneWithoutAUsableSourceWriteNothing()
    {
        string line = "# Slide 1: T\n\n> **[PptSight: embedded object (X) not read]**\n";

        Assert.Equal(line, Convert(Deck(Ole("progId=\"X\"", preview: PreviewOf("hidden=\"1\"")))));
        Assert.Equal(line, Convert(Deck(Ole("progId=\"X\"", preview: PreviewOf(cNvPrChildren: Pml.Decorative("1"))))));
        Assert.Equal(line, Convert(Deck(Ole("progId=\"X\"", preview: PreviewOf(blip: "r:embed=\"rId99\"")))));
        Assert.Equal(line, Convert(Deck(Ole("progId=\"X\"", preview: PreviewOf(blip: "")))));
    }

    [Fact]
    public void PS_OBJ_02_AnExternalPreviewIsALinkAndOnlyTheFirstPictureOfTheObjectIsWritten()
    {
        DeckBuilder deck = Deck(Ole("progId=\"X\"", preview: PreviewOf(blip: "r:link=\"rId5\"") + PreviewOf("descr=\"second\"")))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId2", "image", "../media/image1.emf"), $"""<Relationship Id="rId5" Type="{Pml.RelationshipNamespace}/image" Target="https://example.com/p.png" TargetMode="External"/>"""));

        Assert.Equal("# Slide 1: T\n\n> **[PptSight: embedded object (X) not read]**\n\n![](https://example.com/p.png)\n", Convert(deck));
    }

    [Fact]
    public void PS_OBJ_02_ThePreviewOfAnObjectInAGroupIsWritten()
    {
        string ole = Ole("progId=\"X\"", preview: PreviewOf("descr=\"p\""));

        Assert.Equal("# Slide 1: T\n\n> **[PptSight: embedded object (X) not read]**\n\n![p](ppt/media/image1.emf)\n", Convert(Deck(Pml.Group(ole))));
    }
}
