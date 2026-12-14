using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// Pictures, picture fills, media, alt text and decorative shapes: PS-IMG-*, PS-EXC-11, PS-EXC-14 to PS-EXC-16.
public sealed class PictureTests
{
    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47];

    // A deck whose slide 1 has rId2 for ppt/media/image1.png and the other relationships that the test gives.
    private static DeckBuilder Deck(string shapes, params string[] relationships) =>
        new DeckBuilder()
            .Slide(shapes)
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf([Pml.LayoutRelationship(), Pml.Rel("rId2", "image", "../media/image1.png"), .. relationships]))
            .Part("ppt/media/image1.png", s_png);

    private static string Convert(DeckBuilder deck, PptxMarkdownOptions? options = null) => TestSupport.Convert.ToMarkdown(deck, options);

    private static string Slide(string shapes, params string[] relationships) => Convert(Deck(shapes, relationships));

    [Fact]
    public void PS_IMG_01_PictureIsWrittenAsAnImageWithTheNameOfItsPart()
    {
        string markdown = Slide(Pml.TextBox("before") + Pml.Picture("descr=\"A red dot\"") + Pml.TextBox("after"));

        Assert.Equal("# Slide 1\n\nbefore\n\n![A red dot](ppt/media/image1.png)\n\nafter\n", markdown);
    }

    [Fact]
    public void PS_IMG_01_PictureWithoutAltTextIsWrittenWithEmptyAltText()
    {
        Assert.Equal("# Slide 1\n\n![](ppt/media/image1.png)\n", Slide(Pml.Picture()));
    }

    [Fact]
    public void PS_IMG_02_AltTextIsTheDescriptionWithTheTitleAfterItWhenTheTitleDiffers()
    {
        string both = Slide(Pml.Picture("descr=\"A dog\" title=\"Rex\""));
        string same = Slide(Pml.Picture("descr=\"Rex\" title=\"Rex\""));
        string titleOnly = Slide(Pml.Picture("title=\"Only a title\""));

        Assert.Equal("# Slide 1\n\n![A dog Rex](ppt/media/image1.png)\n", both);
        Assert.Equal("# Slide 1\n\n![Rex](ppt/media/image1.png)\n", same);
        Assert.Equal("# Slide 1\n\n![Only a title](ppt/media/image1.png)\n", titleOnly);
    }

    [Fact]
    public void PS_IMG_02_ShapeNameIsNeverAltText()
    {
        Assert.Equal("# Slide 1\n\n![](ppt/media/image1.png)\n", Slide(Pml.Picture("name=\"ignored\"").Replace("name=\"Picture ", "name=\"Real ", StringComparison.Ordinal)));
    }

    [Fact]
    public void PS_IMG_02_AltTextIsCleanedEscapedAndCutAtTheLimit()
    {
        string cleaned = Slide(Pml.Picture("descr=\"  line one&#10;line two [x] &amp; ]  \""));
        string cut = Slide(Pml.Picture("descr=\"" + new string('é', 3000) + "\""));

        Assert.Equal("# Slide 1\n\n![line one line two \\[x\\] & \\]](ppt/media/image1.png)\n", cleaned);
        Assert.Equal("# Slide 1\n\n![" + new string('é', 2048) + "](ppt/media/image1.png)\n", cut);
    }

    // The marker as text: escaped in an image alt text and in a paragraph (PS-IMG-02).
    private const string Marker = "\\[embedded data\\]";
    private const string ParagraphMarker = "\\[embedded data]";

    [Theory]
    [InlineData("data:image/png;base64,iVBORw0KGgo=")]
    [InlineData("DATA:image/png;base64,iVBORw0KGgo=")]
    [InlineData("Data:text/plain,hello")]
    [InlineData("cid:image001.png@01D2083B.876BD750")]
    [InlineData("CID:image001.png")]
    [InlineData("blob:https://web.whatsapp.com/4f038380-a857-4c9e-b53e-e72b0db68e3b")]
    [InlineData("mk:@MSITStore:C:\\Program%20Files\\help.chm::/img/left.gif")]
    [InlineData("MK:@msitstore:F:\\x.chm::/a.gif")]
    public void PS_IMG_09_AltTextThatIsAPayloadIsTheMarkerAndNeverThePayload(string payload)
    {
        string picture = Slide(Pml.Picture($"descr=\"{Pml.Xml(payload)}\""));
        string shape = Slide(Pml.Shape(null, Pml.TextBody("Body"), $"descr=\"{Pml.Xml(payload)}\""));

        Assert.Equal($"# Slide 1\n\n![{Marker}](ppt/media/image1.png)\n", picture);
        Assert.Equal($"# Slide 1\n\n{ParagraphMarker}\n\nBody\n", shape);
    }

    [Fact]
    public void PS_IMG_09_PayloadLongerThanTheAltTextLimitIsTheMarkerWhereTheCutWouldHaveBeen()
    {
        string payload = "data:image/jpeg;base64," + new string('A', 6000);

        Assert.Equal($"# Slide 1\n\n![{Marker}](ppt/media/image1.png)\n", Slide(Pml.Picture($"descr=\"{payload}\"")));
    }

    [Fact]
    public void PS_IMG_09_TextThatMentionsAPayloadOrHasAPrefixBeforeItIsKept()
    {
        string markdown = Slide(
            Pml.Picture("descr=\"Logo data:image/png;base64,AAAA\"")
            + Pml.Shape(null, Pml.TextBody("x"), "descr=\"See cid:image001.png\"")
            + Pml.Shape(null, Pml.TextBody("y"), "descr=\"mk:@MSITStoreX\""));

        Assert.Equal("# Slide 1\n\n![Logo data:image/png;base64,AAAA](ppt/media/image1.png)\n\nSee cid:image001.png\n\nx\n\nmk:@MSITStoreX\n\ny\n", markdown);
    }

    [Theory]
    [InlineData("http://example.com/a.png")]
    [InlineData("HTTPS://example.com/a.png")]
    [InlineData("file:///C:/pics/a.png")]
    [InlineData("C:\\pics\\a.png")]
    [InlineData("mk:other")]
    public void PS_IMG_09_AltTextThatIsAnAddressOrAPathIsKept(string address)
    {
        string markdown = Slide(Pml.Picture($"descr=\"{Pml.Xml(address)}\""));

        Assert.StartsWith("# Slide 1\n\n![", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("embedded data", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_IMG_09_RunOfBase64OrHexIsAPayloadFromTwoHundredBytesOnly()
    {
        string run199 = new string('a', 199);
        string run200 = string.Concat(Enumerable.Repeat("aB3+/=", 34))[..200];
        string hex = new string('f', 272);
        string withSpace = new string('a', 150) + " " + new string('b', 150);
        string withDash = new string('a', 150) + "-" + new string('b', 150);

        Assert.Equal($"# Slide 1\n\n![{run199}](ppt/media/image1.png)\n", Slide(Pml.Picture($"descr=\"{run199}\"")));
        Assert.Equal($"# Slide 1\n\n![{Marker}](ppt/media/image1.png)\n", Slide(Pml.Picture($"descr=\"{run200}\"")));
        Assert.Equal($"# Slide 1\n\n![{Marker}](ppt/media/image1.png)\n", Slide(Pml.Picture($"descr=\"{hex}\"")));
        Assert.Equal($"# Slide 1\n\n![{withSpace}](ppt/media/image1.png)\n", Slide(Pml.Picture($"descr=\"{withSpace}\"")));
        Assert.Equal($"# Slide 1\n\n![{withDash}](ppt/media/image1.png)\n", Slide(Pml.Picture($"descr=\"{withDash}\"")));
    }

    [Fact]
    public void PS_IMG_09_PayloadDescriptionKeepsItsTitleAndAPayloadTitleIsWrittenOnce()
    {
        string withTitle = Slide(Pml.Picture("descr=\"data:image/png;base64,AAAA\" title=\"Logo\""));
        string both = Slide(Pml.Picture("descr=\"data:image/png;base64,AAAA\" title=\"cid:a.png\""));
        string titleOnly = Slide(Pml.Picture("title=\"blob:https://x/y\""));

        Assert.Equal($"# Slide 1\n\n![{Marker} Logo](ppt/media/image1.png)\n", withTitle);
        Assert.Equal($"# Slide 1\n\n![{Marker}](ppt/media/image1.png)\n", both);
        Assert.Equal($"# Slide 1\n\n![{Marker}](ppt/media/image1.png)\n", titleOnly);
    }

    [Fact]
    public void PS_IMG_09_PayloadMarkerIsTheAltTextOfAPictureWithoutASource()
    {
        string markdown = Slide(Pml.Picture("descr=\"data:image/png;base64,AAAA\"").Replace("r:embed=\"rId2\"", string.Empty, StringComparison.Ordinal));

        Assert.Equal($"# Slide 1\n\n{ParagraphMarker}\n", markdown);
    }

    [Fact]
    public void PS_IMG_03_ImageBaseUrlComesBeforeThePartNameAndIsTheOnlyChange()
    {
        DeckBuilder deck = Deck(Pml.Picture("descr=\"x\""));

        string withBase = Convert(deck, new PptxMarkdownOptions { ImageBaseUrl = "https://host/deck-42/" });
        string withoutBase = Convert(deck, new PptxMarkdownOptions { ImageBaseUrl = null });
        string emptyBase = Convert(deck, new PptxMarkdownOptions { ImageBaseUrl = string.Empty });

        Assert.Equal("# Slide 1\n\n![x](https://host/deck-42/ppt/media/image1.png)\n", withBase);
        Assert.Equal("# Slide 1\n\n![x](ppt/media/image1.png)\n", withoutBase);
        Assert.Equal(withoutBase, emptyBase);
    }

    [Fact]
    public void PS_IMG_03_PartNameWithSpacesIsWrappedAndRelativeTargetsAreResolvedAgainstTheSlide()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Picture("descr=\"x\"", "r:embed=\"rId5\""))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId5", "image", "../media/my%20image (1).png")))
            .Part("ppt/media/my image (1).png", s_png);

        Assert.Equal("# Slide 1\n\n![x](<ppt/media/my image (1).png>)\n", Convert(deck));
    }

    [Fact]
    public void PS_IMG_03_AbsoluteTargetIsRelativeToThePackageRoot()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Picture(string.Empty, "r:embed=\"rId5\""))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId5", "image", "/ppt/media/image1.png")))
            .Part("ppt/media/image1.png", s_png);

        Assert.Equal("# Slide 1\n\n![](ppt/media/image1.png)\n", Convert(deck));
    }

    [Fact]
    public void PS_IMG_03_PictureWithoutAUsablePartWritesItsAltTextAsAPlainParagraph()
    {
        string missingPart = Convert(new DeckBuilder()
            .Slide(Pml.Picture("descr=\"Lost *picture*\""))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId2", "image", "../media/none.png"))));
        string noRelationship = Slide(Pml.Picture("descr=\"No id\"", "r:embed=\"rId99\""));
        string noAlt = Slide(Pml.Picture(string.Empty, "r:embed=\"rId99\""));
        string wrongType = Slide(Pml.Picture("descr=\"Wrong\"", "r:embed=\"rId7\""), Pml.Rel("rId7", "hyperlink", "https://example.com/x.png"));
        string xmlPart = Slide(Pml.Picture("descr=\"Xml\"", "r:embed=\"rId8\""), Pml.Rel("rId8", "image", "../slideLayouts/slideLayout1.xml"));
        string noBlip = Slide(Pml.Picture("descr=\"No blip\"", string.Empty));

        Assert.Equal("# Slide 1\n\nLost \\*picture*\n", missingPart);
        Assert.Equal("# Slide 1\n\nNo id\n", noRelationship);
        Assert.Equal("# Slide 1\n", noAlt);
        Assert.Equal("# Slide 1\n\nWrong\n", wrongType);
        Assert.Equal("# Slide 1\n\nXml\n", xmlPart);
        Assert.Equal("# Slide 1\n\nNo blip\n", noBlip);
    }

    [Fact]
    public void PS_IMG_04_ExternalPictureIsWrittenWithItsTargetAndWithoutTheBaseUrl()
    {
        DeckBuilder deck = Deck(
            Pml.Picture("descr=\"Remote\"", "r:link=\"rId7\""),
            Pml.Rel("rId7", "image", "https://example.com/pic.png", external: true));

        string markdown = Convert(deck, new PptxMarkdownOptions { ImageBaseUrl = "https://host/" });

        Assert.Equal("# Slide 1\n\n![Remote](https://example.com/pic.png)\n", markdown);
    }

    [Fact]
    public void PS_IMG_04_EmbedWinsOverLinkAndAnUnusableExternalTargetWritesTheAltText()
    {
        string both = Slide(
            Pml.Picture("descr=\"Both\"", "r:embed=\"rId2\" r:link=\"rId7\""),
            Pml.Rel("rId7", "image", "https://example.com/pic.png", external: true));
        string file = Slide(Pml.Picture("descr=\"Local\"", "r:link=\"rId7\""), Pml.Rel("rId7", "image", "file:///C:/pic.png", external: true));
        string script = Slide(Pml.Picture("descr=\"Script\"", "r:link=\"rId7\""), Pml.Rel("rId7", "image", "javascript:alert(1)", external: true));

        Assert.Equal("# Slide 1\n\n![Both](ppt/media/image1.png)\n", both);
        Assert.Equal("# Slide 1\n\nLocal\n", file);
        Assert.Equal("# Slide 1\n\nScript\n", script);
    }

    [Fact]
    public void PS_IMG_05_VideoIsWrittenAsALinkToItsMediaPartAndThePosterIsNotWritten()
    {
        const string NvPr = "<a:videoFile r:link=\"rId3\"/><p:extLst><p:ext uri=\"{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}\"><p14:media r:embed=\"rId4\"/></p:ext></p:extLst>";
        DeckBuilder deck = Deck(
                Pml.Picture("descr=\"Two mice\"", nvPr: NvPr, cNvPrChildren: "<a:hlinkClick r:id=\"\" action=\"ppaction://media\"/>"),
                Pml.Rel("rId3", "video", "../media/media1.mp4"),
                Pml.Rel("rId4", "media", "../media/media1.mp4"))
            .Part("ppt/media/media1.mp4", s_png);

        Assert.Equal("# Slide 1\n\n[Two mice](ppt/media/media1.mp4)\n", Convert(deck));
        Assert.Equal(
            "# Slide 1\n\n[Two mice](https://host/ppt/media/media1.mp4)\n",
            Convert(deck, new PptxMarkdownOptions { ImageBaseUrl = "https://host/" }));
    }

    [Fact]
    public void PS_IMG_05_AudioWithoutAltTextIsLabeledAndExternalVideoLinksToItsUrl()
    {
        DeckBuilder audio = Deck(Pml.Picture(nvPr: "<a:audioFile r:link=\"rId3\"/>"), Pml.Rel("rId3", "audio", "../media/media1.wav"))
            .Part("ppt/media/media1.wav", s_png);
        DeckBuilder online = Deck(
            Pml.Picture("descr=\"Talk\"", nvPr: "<a:videoFile r:link=\"rId3\"/>"),
            Pml.Rel("rId3", "video", "https://video.example.com/watch?v=1", external: true));
        DeckBuilder unnamed = Deck(Pml.Picture(nvPr: "<p:extLst><p:ext uri=\"{x}\"><p14:media r:embed=\"rId4\"/></p:ext></p:extLst>"), Pml.Rel("rId4", "media", "../media/media1.wav"))
            .Part("ppt/media/media1.wav", s_png);

        Assert.Equal("# Slide 1\n\n[Audio](ppt/media/media1.wav)\n", Convert(audio));
        Assert.Equal("# Slide 1\n\n[Talk](https://video.example.com/watch?v=1)\n", Convert(online, new PptxMarkdownOptions { ImageBaseUrl = "https://host/" }));
        Assert.Equal("# Slide 1\n\n[Media](ppt/media/media1.wav)\n", Convert(unnamed));
    }

    [Fact]
    public void PS_IMG_05_MediaWithoutAUsableTargetWritesItsAltTextOnly()
    {
        string markdown = Slide(Pml.Picture("descr=\"Clip\"", nvPr: "<a:videoFile r:link=\"rId99\"/>"));
        string nothing = Slide(Pml.Picture(nvPr: "<a:videoFile r:link=\"rId99\"/>"));

        Assert.Equal("# Slide 1\n\nClip\n", markdown);
        Assert.Equal("# Slide 1\n", nothing);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:video/mp4;base64,AAAA")]
    [InlineData("file:///C:/clip.mp4")]
    public void PS_IMG_05_ExternalMediaWithAnUnusableSchemeWritesItsAltTextOnly(string url)
    {
        string markdown = Slide(Pml.Picture("descr=\"Clip\"", nvPr: "<a:videoFile r:link=\"rId8\"/>"), Pml.Rel("rId8", "video", url, external: true));

        Assert.Equal("# Slide 1\n\nClip\n", markdown);
    }

    [Fact]
    public void PS_IMG_06_ShapeWithAPictureFillWritesTheImageAndThenItsText()
    {
        string markdown = Slide(Pml.PictureFilledShape(Pml.TextBody("Caption"), "descr=\"Backdrop\""));
        string noAlt = Slide(Pml.PictureFilledShape(Pml.TextBody("Caption")));

        Assert.Equal("# Slide 1\n\n![Backdrop](ppt/media/image1.png)\n\nCaption\n", markdown);
        Assert.Equal("# Slide 1\n\n![](ppt/media/image1.png)\n\nCaption\n", noAlt);
    }

    [Fact]
    public void PS_IMG_06_PictureInAGroupAndInAPlaceholderIsWrittenInPlace()
    {
        string markdown = Slide(
            Pml.Group(Pml.TextBox("in group"), Pml.Picture("descr=\"Grouped\""))
            + Pml.Picture("descr=\"Placed\"", placeholder: "type=\"pic\" idx=\"13\""));

        Assert.Equal("# Slide 1\n\nin group\n\n![Grouped](ppt/media/image1.png)\n\n![Placed](ppt/media/image1.png)\n", markdown);
    }

    [Fact]
    public void PS_IMG_07_DecorativePictureWritesNothingAndItsAltTextIsNotWritten()
    {
        string markdown = Slide(
            Pml.Picture("descr=\"Ornament\"", cNvPrChildren: Pml.Decorative())
            + Pml.Picture("descr=\"Not decorative\"", cNvPrChildren: Pml.Decorative("0"))
            + Pml.PictureFilledShape(Pml.TextBody("Text stays"), "descr=\"Fill\"", Pml.Decorative()));

        Assert.Equal("# Slide 1\n\n![Not decorative](ppt/media/image1.png)\n\nText stays\n", markdown);
    }

    [Fact]
    public void PS_IMG_08_AltTextOfATextShapeIsWrittenAsAParagraphBeforeItsText()
    {
        string markdown = Slide(Pml.Shape(null, Pml.TextBody("Body"), "descr=\"Arrow *diagram*\" title=\"Flow\""));

        Assert.Equal("# Slide 1\n\nArrow \\*diagram* Flow\n\nBody\n", markdown);
    }

    [Fact]
    public void PS_IMG_08_AltTextOfAShapeWithoutTextIsWrittenAndAShapeWithoutAltTextWritesNothing()
    {
        string markdown = Slide(
            Pml.Shape(null, "<p:txBody><a:bodyPr/><a:lstStyle/><a:p/></p:txBody>", "descr=\"A box\"")
            + Pml.Shape(null, "<p:txBody><a:bodyPr/><a:lstStyle/><a:p/></p:txBody>"));

        Assert.Equal("# Slide 1\n\nA box\n", markdown);
    }

    [Fact]
    public void PS_IMG_08_AltTextOfAGroupIsWrittenBeforeItsChildren()
    {
        string group = Pml.Group(Pml.TextBox("child")).Replace("name=\"Group\"", "name=\"Group\" descr=\"Org chart\"", StringComparison.Ordinal);

        Assert.Equal("# Slide 1\n\nOrg chart\n\nchild\n", Slide(group));
    }

    [Fact]
    public void PS_IMG_08_AltTextOfATableIsWrittenBeforeTheTableAndOfAChartFrameAlone()
    {
        string table = Pml.Table(string.Empty, 1, Pml.Tr(Pml.Tc("H")), Pml.Tr(Pml.Tc("v")))
            .Replace("name=\"Frame ", "descr=\"Prices\" name=\"Frame ", StringComparison.Ordinal);
        string chart = Pml.Frame("<c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" r:id=\"rId9\"/>", "http://schemas.openxmlformats.org/drawingml/2006/chart", "descr=\"Sales chart\"");

        Assert.Equal("# Slide 1\n\nPrices\n\n| H |\n| --- |\n| v |\n\nSales chart\n", Slide(table + chart));
    }

    [Fact]
    public void PS_IMG_08_DecorativeShapeWritesNoAltTextButKeepsItsText()
    {
        string markdown = Slide(Pml.Shape(null, Pml.TextBody("Body"), "descr=\"Ignored\"", Pml.Decorative()));

        Assert.Equal("# Slide 1\n\nBody\n", markdown);
    }

    [Fact]
    public void PS_EXC_08_HiddenPictureIsDropped()
    {
        Assert.Equal("# Slide 1\n\nkept\n", Slide(Pml.Picture("descr=\"Hidden\" hidden=\"1\"") + Pml.TextBox("kept")));
    }

    [Fact]
    public void PS_EXC_12_ConnectorsAndInkWriteNoAltText()
    {
        const string Connector = "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"5\" name=\"Line\" descr=\"A line\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>";

        Assert.Equal("# Slide 1\n\nkept\n", Slide(Connector + Pml.TextBox("kept")));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(257)]
    public void PS_IMG_01_ReadSizeDoesNotChangeTheOutput(int readSize)
    {
        DeckBuilder deck = RichPictureDeck();
        string reference = Convert(deck);

        string actual = TestSupport.Convert.ToMarkdown(deck, limits: new Internal.Package.PptxLimits { LexerReadSize = readSize });

        Assert.Equal(reference, actual);
        Assert.Contains("![Sunset Evening](ppt/media/image1.png)", reference, StringComparison.Ordinal);
        Assert.Contains("[Clip](ppt/media/media1.mp4)", reference, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SLD_05_RangeOfOneSlideIsTheSliceOfTheFullOutputForPictures()
    {
        DeckBuilder deck = RichPictureDeck();
        string full = Convert(deck);
        string[] slides = full.Split("\n\n# Slide ", StringSplitOptions.None);
        Assert.Equal(2, slides.Length);

        for (int number = 1; number <= 2; number++)
        {
            string expected = (number == 1 ? slides[0] : "# Slide " + slides[number - 1]).TrimEnd('\n') + "\n";

            Assert.Equal(expected, Convert(deck, new PptxMarkdownOptions { Slides = new SlideRange(number, number) }));
        }
    }

    private static DeckBuilder RichPictureDeck() =>
        Deck(
                Pml.Title("Photos")
                + Pml.Picture("descr=\"Sunset\" title=\"Evening\"")
                + Pml.PictureFilledShape(Pml.TextBody("Caption"), "descr=\"Fill\"")
                + Pml.Group(Pml.Picture("descr=\"Nested\""))
                + Pml.Picture("descr=\"Clip\"", nvPr: "<a:videoFile r:link=\"rId3\"/>"),
                Pml.Rel("rId3", "video", "../media/media1.mp4"))
            .Part("ppt/media/media1.mp4", s_png)
            .Slide(Pml.Shape(null, Pml.TextBody("Plain"), "descr=\"Alt of a box\"") + Pml.Picture(string.Empty, "r:embed=\"rId9\""));
}
