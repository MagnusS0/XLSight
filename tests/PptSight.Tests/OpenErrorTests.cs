using System.Text;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

public sealed class OpenErrorTests
{
    private static PptSightException OpenFails(byte[] bytes) =>
        Assert.Throws<PptSightException>(() => PptxDocument.Open(new MemoryStream(bytes)));

    [Fact]
    public void PS_ERR_01_EncryptedOfficeFileIsReportedAsEncrypted()
    {
        PptSightException exception = OpenFails(DeckBuilder.EncryptedFile());

        Assert.Equal(PptSightErrorKind.Encrypted, exception.Kind);
    }

    [Fact]
    public void PS_ERR_01_FileThatIsNotAZipIsInvalidPackage()
    {
        PptSightException exception = OpenFails(Encoding.UTF8.GetBytes("This is a plain text file, not a presentation."));

        Assert.Equal(PptSightErrorKind.InvalidPackage, exception.Kind);
    }

    [Fact]
    public void PS_ERR_01_EmptyInputIsInvalidPackage()
    {
        Assert.Equal(PptSightErrorKind.InvalidPackage, OpenFails([]).Kind);
    }

    [Fact]
    public void PS_ERR_01_ZipWithoutAPresentationPartIsInvalidPackage()
    {
        byte[] bytes = DeckBuilder.Zip([("readme.txt", Encoding.UTF8.GetBytes("hello"))]);

        Assert.Equal(PptSightErrorKind.InvalidPackage, OpenFails(bytes).Kind);
    }

    [Fact]
    public void PS_ERR_01_MainPartWithAnotherRootElementIsInvalidPackage()
    {
        byte[] bytes = new DeckBuilder().Slide(Pml.Title("x")).PresentationRoot("p:sld").ToBytes();

        PptSightException exception = OpenFails(bytes);

        Assert.Equal(PptSightErrorKind.InvalidPackage, exception.Kind);
        Assert.Contains("not a PresentationML presentation", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_ERR_01_WordDocumentIsInvalidPackage()
    {
        const string Word = """<?xml version="1.0"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body/></w:document>""";
        byte[] bytes = new DeckBuilder().Part("ppt/presentation.xml", Word).ToBytes();

        Assert.Equal(PptSightErrorKind.InvalidPackage, OpenFails(bytes).Kind);
    }

    [Fact]
    public void PS_ERR_01_RootWithPresentationNameInAnotherNamespaceIsInvalidPackage()
    {
        const string Other = """<?xml version="1.0"?><p:presentation xmlns:p="urn:not-presentationml"><p:sldIdLst/></p:presentation>""";
        byte[] bytes = new DeckBuilder().Part("ppt/presentation.xml", Other).ToBytes();

        Assert.Equal(PptSightErrorKind.InvalidPackage, OpenFails(bytes).Kind);
    }

    [Fact]
    public void PS_ERR_01_StrictPresentationNamespaceIsAccepted()
    {
        const string Strict = """<?xml version="1.0"?><p:presentation xmlns:p="http://purl.oclc.org/ooxml/presentationml/main"><p:sldIdLst/></p:presentation>""";
        byte[] bytes = new DeckBuilder().Part("ppt/presentation.xml", Strict).ToBytes();

        using PptxDocument document = PptxDocument.Open(new MemoryStream(bytes));

        Assert.Equal(string.Empty, document.ConvertToString());
    }

    [Fact]
    public void PS_ERR_01_TruncatedPresentationPartIsInvalidPackage()
    {
        byte[] bytes = new DeckBuilder().Part("ppt/presentation.xml", """<?xml version="1.0"?><p:presentation xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"><p:sldIdLst><p:sldId id="256" r:id=""").ToBytes();

        Assert.Equal(PptSightErrorKind.InvalidPackage, OpenFails(bytes).Kind);
    }

    [Fact]
    public void PS_ERR_01_MainPartIsFoundThroughTheRelationshipWhenItHasAnotherName()
    {
        byte[] bytes = new DeckBuilder().Slide(Pml.Title("Moved")).ToBytes();
        byte[] presentation = DeckZip.Read(bytes, "ppt/presentation.xml");
        byte[] rels = DeckZip.Read(bytes, "ppt/_rels/presentation.xml.rels");
        var deck = new DeckBuilder().Slide(Pml.Title("Moved"))
            .Remove("ppt/presentation.xml")
            .Remove("ppt/_rels/presentation.xml.rels")
            .Part("ppt/main.xml", presentation)
            .Part("ppt/_rels/main.xml.rels", rels)
            .Part("_rels/.rels", Pml.Relationships(("rId1", "officeDocument", "ppt/main.xml")));

        Assert.Equal("# Slide 1: Moved\n", TestSupport.Convert.ToMarkdown(deck));
    }

    [Fact]
    public void PS_ERR_01_UnreadablePresentationRelationshipsLeaveEverySlideDangling()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("A")).Slide(Pml.Title("B")).Part("ppt/_rels/presentation.xml.rels", "<<<broken");

        Assert.Equal("# Slide 1\n\n# Slide 2\n", TestSupport.Convert.ToMarkdown(deck));
    }

    [Fact]
    public void PS_ERR_01_DamagedSlidePartFailsTheConversionAsInvalidPackage()
    {
        // Salvage of a damaged slide arrives with the slide bodies. Until then a damaged slide part is a typed error.
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("A")).Part("ppt/slides/slide1.xml", "this is not xml");

        PptSightException exception = TestSupport.Convert.Fails(deck.ToBytes());

        Assert.Equal(PptSightErrorKind.InvalidPackage, exception.Kind);
    }

    [Fact]
    public void PS_ERR_01_SlidePartWithAnotherRootIsInvalidPackage()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("A")).Part("ppt/slides/slide1.xml", Pml.Part("sldLayout", Pml.Title("A")));

        Assert.Equal(PptSightErrorKind.InvalidPackage, TestSupport.Convert.Fails(deck.ToBytes()).Kind);
    }

    [Fact]
    public void PS_ERR_01_CorruptDeflateStreamInASlideIsInvalidPackage()
    {
        byte[] bytes = new DeckBuilder().Slide(Pml.Title(new string('a', 4000))).ToBytes();
        CorruptEntry(bytes, "ppt/slides/slide1.xml");

        Assert.Equal(PptSightErrorKind.InvalidPackage, TestSupport.Convert.Fails(bytes).Kind);
    }

    // Overwrites bytes inside the compressed data of one entry. The local header is 30 bytes plus the name and the extra field.
    private static void CorruptEntry(byte[] bytes, string name)
    {
        byte[] marker = Encoding.ASCII.GetBytes(name);
        int nameAt = bytes.AsSpan().IndexOf(marker);
        int dataStart = nameAt + marker.Length;
        for (int i = 0; i < 24; i++)
        {
            bytes[dataStart + 4 + i] = 0xFF;
        }
    }

    private static string TruncatedSlide(string shapes, string cut) =>
        Pml.Slide(shapes)[..Pml.Slide(shapes).IndexOf(cut, StringComparison.Ordinal)];

    [Fact]
    public void PS_ERR_01_SlideCutInsideTheTitleIsInvalidPackage()
    {
        string xml = TruncatedSlide(Pml.Title("Hello world"), "ld</a:t>");
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("x")).Part("ppt/slides/slide1.xml", xml);

        Assert.Equal(PptSightErrorKind.InvalidPackage, TestSupport.Convert.Fails(deck.ToBytes()).Kind);
    }

    [Fact]
    public void PS_ERR_01_SlideCutAfterTheTitleIsInvalidPackage()
    {
        string xml = TruncatedSlide(Pml.Title("Hello") + Pml.TextBox("Tail"), "<a:t>Tail");
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("x")).Part("ppt/slides/slide1.xml", xml);

        Assert.Equal(PptSightErrorKind.InvalidPackage, TestSupport.Convert.Fails(deck.ToBytes()).Kind);
    }

    [Fact]
    public void PS_ERR_01_SlideCutBeforeTheTitleIsInvalidPackage()
    {
        string xml = TruncatedSlide(Pml.TextBox("Head") + Pml.Title("Hello"), "Head");
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("x")).Part("ppt/slides/slide1.xml", xml);

        Assert.Equal(PptSightErrorKind.InvalidPackage, TestSupport.Convert.Fails(deck.ToBytes()).Kind);
    }

    [Fact]
    public void PS_ERR_01_SlideWithADocumentTypeDeclarationIsInvalidPackage()
    {
        string xml = Pml.Slide(Pml.Title("Hello")).Replace("?><p:sld", "?><!DOCTYPE p:sld [<!ENTITY e \"x\">]><p:sld", StringComparison.Ordinal);
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("x")).Part("ppt/slides/slide1.xml", xml);

        Assert.Equal(PptSightErrorKind.InvalidPackage, TestSupport.Convert.Fails(deck.ToBytes()).Kind);
    }

    [Fact]
    public void PS_ERR_01_ErrorOfASlideAfterTheTitleDoesNotDependOnTheReadSize()
    {
        string xml = TruncatedSlide(Pml.Title("Hello") + Pml.TextBox("Tail"), "<a:t>Tail");
        byte[] bytes = new DeckBuilder().Slide(Pml.Title("x")).Part("ppt/slides/slide1.xml", xml).ToBytes();

        foreach (int readSize in new[] { 1, 16, 64, 65536 })
        {
            Assert.Equal(PptSightErrorKind.InvalidPackage, TestSupport.Convert.Fails(bytes, limits: new Internal.Package.PptxLimits { LexerReadSize = readSize }).Kind);
        }
    }
}
