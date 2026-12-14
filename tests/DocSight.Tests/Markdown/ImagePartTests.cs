using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.ImageXml;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;

namespace DocSight.Tests.Markdown;

// The destination of an embedded image: the zip entry name of its part, after DocxMarkdownOptions.ImageBaseUrl (MD-LNK-05). Decorative images.
public sealed class ImagePartTests
{
    private const string Hyperlink = "<Relationship Id=\"rId1\" Type=\"" + RelationshipNamespace + "/hyperlink\" Target=\"https://e.com/\" TargetMode=\"External\"/>";

    // A document whose rIdImg points to target, in a package that holds the given parts.
    private static byte[] ImageDocx(string body, string target, params string[] parts) =>
        WithImageParts(Md.Docx(body, relationships: Rels(("rIdImg", target, false), ("rIdLink", "https://example.com/pic.png", true)).Replace("</Relationships>", Hyperlink + "</Relationships>", StringComparison.Ordinal)), parts);

    private static string Out(string body, string target = "media/image1.png", DocxMarkdownOptions? options = null, params string[] parts) =>
        Convert(ImageDocx(body, target, parts.Length == 0 ? [ImagePart] : parts), options);

    private static DocxMarkdownOptions BaseUrl(string value) => new() { ImageBaseUrl = value };

    // ---- The part name ----

    [Theory]
    // A target is relative to the folder of the part that holds the relationship.
    [InlineData("media/image1.png", "word/media/image1.png", "word/media/image1.png")]
    // A target that starts with "/" is relative to the package root.
    [InlineData("/word/media/image1.png", "word/media/image1.png", "word/media/image1.png")]
    // "." and ".." segments are removed.
    [InlineData("../word/media/./x/../image1.png", "word/media/image1.png", "word/media/image1.png")]
    [InlineData("../media/root.png", "media/root.png", "media/root.png")]
    // Percent escapes in the target are decoded, as in the zip entry name.
    [InlineData("media/my%20image.png", "word/media/my image.png", "<word/media/my image.png>")]
    // The lookup ignores case, and the destination is spelled as the zip directory spells it.
    [InlineData("MEDIA/Image1.PNG", "word/media/image1.png", "word/media/image1.png")]
    public void MD_LNK_05_EmbeddedImageDestinationIsTheZipEntryNameOfItsPart(string target, string part, string destination)
    {
        Assert.Equal($"![alt]({destination})\n", Out(P(PicRun("alt")), target, parts: part));
    }

    [Theory]
    // The target leaves the package root.
    [InlineData("../../evil.png", "evil.png")]
    [InlineData("/../evil.png", "evil.png")]
    // The package has no such part.
    [InlineData("media/missing.png", "word/media/image1.png")]
    // A part name with a script scheme is no relative path.
    [InlineData("/javascript:alert(1)", "javascript:alert(1)")]
    [InlineData("/file:pic.png", "file:pic.png")]
    public void MD_LNK_05_EmbeddedImageWithoutAUsablePartWritesItsAltTextAsText(string target, string part)
    {
        Assert.Equal("a alt b\n", Out(P(R("a"), PicRun("alt"), R("b")), target, parts: part));
        Assert.Equal("ab\n", Out(P(R("a"), PicRun(null), R("b")), target, parts: part));
    }

    [Theory]
    // An image relationship whose part name ends in .xml or .rels names no image part, even when the package holds the part.
    [InlineData("document.xml", "word/document.xml")]
    [InlineData("/[Content_Types].xml", "[Content_Types].xml")]
    [InlineData("_rels/document.xml.rels", "word/_rels/document.xml.rels")]
    [InlineData("media/image1.XML", "word/media/image1.XML")]
    [InlineData("media/a.Rels", "word/media/a.Rels")]
    public void MD_LNK_05_ImageRelationshipToAnXmlOrRelsPartWritesItsAltTextAsText(string target, string part)
    {
        byte[] docx = ImageDocx(P(R("a"), PicRun("alt"), R("b")), target, string.Equals(part, "word/document.xml", StringComparison.Ordinal) ? [] : [part]);

        Assert.Equal("a alt b\n", Convert(docx));
    }

    [Theory]
    // A part name with a colon could be taken for a Windows drive path, so it names no image part.
    [InlineData("/C:/x.png", "C:/x.png")]
    [InlineData("/C:x.png", "C:x.png")]
    [InlineData("media/a:b.png", "word/media/a:b.png")]
    public void MD_LNK_05_ImageRelationshipToAPartNameWithAColonWritesItsAltTextAsText(string target, string part)
    {
        byte[] docx = ImageDocx(P(R("a"), PicRun("alt"), R("b")), target, [part]);

        Assert.Equal("a alt b\n", Convert(docx));
    }

    [Fact]
    public void MD_LNK_05_EmbeddedImageWithoutAltTextWritesAnImageWithEmptyAltText()
    {
        Assert.Equal("see ![](word/media/image1.png) here\n", Out(P(R("see "), PicRun(null), R(" here"))));
    }

    [Theory]
    // MD-LNK-02 wraps a destination with white space or parentheses.
    [InlineData("media/a b (1).png", "<word/media/a b (1).png>")]
    [InlineData("media/a(1).png", "<word/media/a(1).png>")]
    // MD-LNK-02 percent-encodes "<", ">" and "|".
    [InlineData("media/a|b.png", "word/media/a%7Cb.png")]
    // Other characters stay as they are.
    [InlineData("media/bild-ä_[1]#x.png", "word/media/bild-ä_[1]#x.png")]
    public void MD_LNK_02_PartNameIsWrittenAsADestination(string name, string destination)
    {
        string target = name.Replace("%", "%25", StringComparison.Ordinal);

        Assert.Equal($"![]({destination})\n", Out(P(PicRun(null)), target, parts: "word/" + name));
    }

    [Fact]
    public void MD_ESC_03_BacktickInAPartNamePairsWithABacktickBeforeTheImage()
    {
        string markdown = Out(P(R("x `y "), PicRun(null)), "media/a`b.png", parts: "word/media/a`b.png");

        Assert.Equal("x \\`y ![](word/media/a`b.png)\n", markdown);
    }

    // ---- ImageBaseUrl ----

    [Theory]
    [InlineData("https://cdn.example.com/doc-42/", "https://cdn.example.com/doc-42/word/media/image1.png")]
    [InlineData("images/", "images/word/media/image1.png")]
    [InlineData("file:///tmp/out/", "file:///tmp/out/word/media/image1.png")]
    // The value is not changed: DocSight adds no "/".
    [InlineData("https://cdn.example.com/x", "https://cdn.example.com/xword/media/image1.png")]
    [InlineData("", "word/media/image1.png")]
    [InlineData("my docs/", "<my docs/word/media/image1.png>")]
    public void MD_LNK_05_ImageBaseUrlComesBeforeThePartName(string baseUrl, string destination)
    {
        Assert.Equal($"![alt]({destination})\n", Out(P(PicRun("alt")), options: BaseUrl(baseUrl)));
    }

    [Fact]
    public void MD_LNK_05_ImageBaseUrlDoesNotChangeAnExternalImage()
    {
        Assert.Equal("![alt](https://example.com/pic.png)\n", Out(P(PicRun("alt", LinkedBlip)), options: BaseUrl("https://cdn.example.com/")));
    }

    [Fact]
    public void MD_LNK_05_DestinationOverTheLimitWritesTheAltTextAsText()
    {
        string baseUrl = "https://cdn.example.com/" + new string('a', 4096);

        Assert.Equal("a alt b\n", Out(P(R("a"), PicRun("alt"), R("b")), options: BaseUrl(baseUrl)));
    }

    [Theory]
    [InlineData("javascript:alert(1)//")]
    [InlineData(" JavaScript:x/")]
    [InlineData("vbscript:x/")]
    [InlineData("data:image/png;base64,")]
    public void MD_LNK_03_ImageBaseUrlWithAScriptSchemeIsRejected(string baseUrl)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => new DocxMarkdownOptions { ImageBaseUrl = baseUrl });

        Assert.Equal("value", error.ParamName);
    }

    // ---- Decorative images ----

    public static TheoryData<string, string> DecorativeCases => new()
    {
        // A decorative image writes nothing, with or without alt text.
        { P(R("a "), DecorativePicRun(null), R("b")), "a b\n" },
        { P(R("a "), DecorativePicRun("A border"), R("b")), "a b\n" },
        { P(R("a "), DecorativePicRun("x", val: "true"), R("b")), "a b\n" },
        // An external decorative image writes nothing either.
        { P(R("a "), DecorativePicRun("x", blipAttributes: LinkedBlip), R("b")), "a b\n" },
        // A paragraph that holds only a decorative image is empty.
        { PT("before") + P(DecorativePicRun(null)) + PT("after"), "before\n\nafter\n" },
        // val="0" is not decorative.
        { P(DecorativePicRun("x", val: "0")), "![x](word/media/image1.png)\n" },
        // The mark counts only in the extension list of the first wp:docPr.
        {
            P("<w:r><w:drawing><wp:inline>" + DocPr("x") + "<a:extLst><a:ext uri=\"u\"><adec:decorative xmlns:adec=\"http://schemas.microsoft.com/office/drawing/2017/decorative\" val=\"1\"/></a:ext></a:extLst>" + Pic() + "</wp:inline></w:drawing></w:r>"),
            "![x](word/media/image1.png)\n"
        },
        // A mark in another namespace is not the decorative mark.
        { P("<w:r><w:drawing><wp:inline>" + DecorativeDocPr("x").Replace("2017/decorative", "2017/other", StringComparison.Ordinal) + Pic() + "</wp:inline></w:drawing></w:r>"), "![x](word/media/image1.png)\n" },
    };

    [Theory]
    [MemberData(nameof(DecorativeCases))]
    public void MD_LNK_05_DecorativeImageWritesNothing(string body, string expected)
    {
        Assert.Equal(expected, Out(body));
    }

    [Fact]
    public void MD_SPC_10_DecorativeMarkDoesNotChangeAnEmbeddedObject()
    {
        string run = "<w:r><w:object><w:drawing><wp:inline>" + DecorativeDocPr(null) + "</wp:inline></w:drawing><o:OLEObject ProgID=\"Excel.Sheet.12\"/></w:object></w:r>";

        Assert.Equal("Embedded object: Excel.Sheet.12\n", Out(P(run)));
    }

    // ---- Where an image is ----

    [Fact]
    public void MD_LNK_05_VmlImageWritesThePartName()
    {
        Assert.Equal("![](word/media/image1.png)\n", Out(P(VmlRun())));
    }

    [Fact]
    public void MD_SPC_10_ObjectWithAPreviewImageWritesTheObjectLine()
    {
        Assert.Equal("Embedded object: Excel.Sheet.12\n", Out(P(ObjectRun("Excel.Sheet.12"))));
    }

    [Fact]
    public void MD_LNK_05_EmbeddedImageInLinkTextIsPartOfTheLinkText()
    {
        Assert.Equal("[![alt](word/media/image1.png)](https://e.com/)\n", Out(P(Link("rId1", PicRun("alt")))));
        Assert.Equal("[![](word/media/image1.png)](https://e.com/)\n", Out(P(Link("rId1", PicRun(null)))));
    }

    [Fact]
    public void MD_BLK_12_EmbeddedImageInACodeBlockIsItsAltText()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Code", name: "Source Code"));
        string body = PWith("<w:pStyle w:val=\"Code\"/>", R("x = "), PicRun("plot")) + PWith("<w:pStyle w:val=\"Code\"/>", R("y"), PicRun(null));
        byte[] docx = WithImageParts(Md.Docx(body, styles, relationships: StandardRels()));

        Assert.Equal("```\nx = plot\ny\n```\n", Convert(docx));
    }

    [Fact]
    public void MD_LNK_05_ImageInAFootnoteResolvesAgainstTheNotesPart()
    {
        byte[] docx = WithImageParts(
            DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(R("See "), PicRun("fig"), R(".")))), footnoteRelationships: Rels(("rIdImg", "media/fn.png", false))),
            "word/media/fn.png");

        Assert.Equal("a[^1]\n\n[^1]: See ![fig](word/media/fn.png).\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsOnlyAnEmbeddedImageIsWrittenUnlessItIsDecorative()
    {
        string rels = Rels(("rIdImg", "media/fn.png", false));
        byte[] plain = WithImageParts(DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(PicRun(null)))), footnoteRelationships: rels), "word/media/fn.png");
        byte[] decorative = WithImageParts(DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(DecorativePicRun("x")))), footnoteRelationships: rels), "word/media/fn.png");

        Assert.Equal("a[^1]\n\n[^1]: ![](word/media/fn.png)\n", Convert(plain));
        Assert.Equal("a\n", Convert(decorative));
    }

    // ---- Invariance ----

    [Fact]
    public void MD_ORD_03_ReadSizeDoesNotChangeTheImageDestinations()
    {
        string body = P(R("a"), PicRun("one"), VmlRun(), DecorativePicRun("d"), Link("rId1", PicRun(null))) + P(PicRun("two", "r:embed=\"rIdNone\""), R("b"));
        byte[] docx = WithImageParts(
            DocxWithNotes(body + P(FootnoteRef(1)), Footnotes(Note("1", P(PicRun("fig")))), links: [("rId1", "https://e.com/")], footnoteRelationships: Rels(("rIdImg", "media/fn.png", false))),
            "word/media/fn.png");
        string reference = Convert(docx, new DocxMarkdownOptions { ImageBaseUrl = "https://h/" });

        Assert.Contains("[^1]: ![fig](https://h/word/media/fn.png)", reference, StringComparison.Ordinal);
        foreach (int readSize in new[] { 1, 16, 64, 257 })
        {
            Assert.Equal(reference, Convert(docx, new DocxMarkdownOptions { ImageBaseUrl = "https://h/", Limits = new DocxLimits { LexerReadSize = readSize } }));
        }
    }
}
