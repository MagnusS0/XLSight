using System.Text;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

public sealed class OpenErrorTests
{
    private static PptSightException OpenFails(byte[] bytes) =>
        Assert.Throws<PptSightException>(() => PptxDocument.Open(new MemoryStream(bytes)));

    [Fact]
    public void PS_ERR_01_MissingFileIsAnIOExceptionNotAPptSightException()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pptx");

        Assert.IsAssignableFrom<IOException>(Assert.Throws<FileNotFoundException>(() => PptxDocument.Open(path)));
    }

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
}
