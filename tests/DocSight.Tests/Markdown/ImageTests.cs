using System.Text;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.ImageXml;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Images, alt text and the embedded-object line (MD-LNK-05, MD-SPC-10, MD-SPC-11): the reader writes from a small state when the drawing ends.
public sealed class ImageTests
{
    private const string Bold = "<w:b/>";

    private static string Out(string body, string? relationships = null) => Convert(Docx(body, relationships: relationships ?? StandardRels()));

    // ---- Alt text of an embedded image ----

    [Fact]
    public void MD_LNK_05_EmbeddedImageWritesItsAltTextAsPlainText()
    {
        Assert.Equal("A red dot\n", Out(P(PicRun("A red dot"))));
    }

    [Fact]
    public void MD_LNK_05_EmbeddedImageWithoutAltTextWritesNothing()
    {
        Assert.Equal("before\n\nafter\n", Out(PT("before") + P(PicRun(null)) + P(PicRun("")) + P(PicRun("  \n ")) + PT("after")));
    }

    [Fact]
    public void MD_LNK_05_EmbeddedImageWithAltTextOfWhiteSpaceOnlyAddsNoSpace()
    {
        // The alt text is trimmed to nothing, so the image leaves only the spaces of the text around it.
        Assert.Equal("m z\n", Out(P(R("m "), PicRun("   "), R("z"))));
        Assert.Equal("m z\n", Out(P(R("m"), PicRun("\u00A0 "), R(" z"))));
        Assert.Equal("mz\n", Out(P(R("m"), PicRun(" \t "), R("z"))));
    }

    [Fact]
    public void MD_LNK_05_AltTextIsNotEmphasisedInABoldRun()
    {
        Assert.Equal("The dot\n", Out(P(PicRun("The dot", runProperties: Bold))));
    }

    [Fact]
    public void MD_LNK_05_AltTextMergesWithThePlainTextAroundIt()
    {
        Assert.Equal("a b c\n", Out(P(R("a "), PicRun("b"), R(" c"))));
    }

    [Fact]
    public void MD_LNK_05_AltTextIsEscapedAsTextInItsContext()
    {
        Assert.Equal("\\# heading look\n", Out(P(PicRun("# heading look"))));
    }

    [Fact]
    public void MD_LNK_05_OnlyTheDescrOfTheFirstDocPrCounts()
    {
        string drawing = "<w:drawing><wp:inline>" + DocPr("first") + DocPr("second") + Pic() + "</wp:inline></w:drawing>";

        Assert.Equal("first\n", Out(P("<w:r>" + drawing + "</w:r>")));
    }

    [Fact]
    public void MD_LNK_05_TitleAndNameAreNotAltText()
    {
        string drawing = "<w:drawing><wp:inline><wp:docPr id=\"1\" name=\"Name\" title=\"Title\"/>" + Pic() + "</wp:inline></w:drawing>";

        Assert.Equal("text\n", Out(P(R("text"), "<w:r>" + drawing + "</w:r>")));
    }

    [Fact]
    public void MD_LNK_05_LineBreakInDescrIsASpace()
    {
        Assert.Equal("line one line two\n", Out(P(PicRun("line one\nline two"))));
    }

    [Fact]
    public void MD_LNK_05_VmlImageHasNoAltText()
    {
        Assert.Equal("text\n", Out(P(R("text"), VmlRun())));
    }

    [Fact]
    public void MD_LNK_05_VmlImageWithAnExternalTargetWritesAnImage()
    {
        Assert.Equal("![](https://example.com/pic.png)\n", Out(P(VmlRun("rIdLink"))));
    }

    [Fact]
    public void MD_LNK_05_DrawingThatIsNotAPictureWritesItsAltText()
    {
        string shape = "<w:r><w:drawing><wp:inline>" + DocPr("A line shape") + "<a:graphic><a:graphicData><wps:wsp/></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";

        Assert.Equal("A line shape\n", Out(P(shape)));
    }

    [Fact]
    public void MD_LNK_05_MissingRelationshipWritesTheAltText()
    {
        Assert.Equal("alt\n", Out(P(PicRun("alt", "r:embed=\"rIdNone\""))));
    }

    // ---- The space between alt text and a word ----

    [Theory]
    [InlineData("Stop", "outline", "Post", "Stop outline Post\n")]
    [InlineData("v", "2", "x", "v 2 x\n")]
    [InlineData("Stop ", "outline", "Post", "Stop outline Post\n")]
    [InlineData("Stop", "outline", " Post", "Stop outline Post\n")]
    [InlineData("(", "outline", ")", "(outline)\n")]
    [InlineData("Stop:", "outline", ".", "Stop:outline.\n")]
    [InlineData("a", "-b-", "c", "a-b-c\n")]
    public void MD_LNK_05_AltTextGetsOneSpaceBetweenItAndALetterOrDigitOnEitherSide(string before, string alt, string after, string expected)
    {
        Assert.Equal(expected, Out(P(R(before), PicRun(alt), R(after))));
    }

    [Fact]
    public void MD_LNK_05_NoSpaceIsAddedAcrossABreakOrALinkBoundary()
    {
        Assert.Equal("a\\\nb\n", Out(P(R("a"), "<w:r><w:br/></w:r>", PicRun("b"))));
        Assert.Equal("a[b](https://e.com/)\n", Out(P(R("a"), Link("rId1", PicRun("b"))), HyperlinkRelationships(("rId1", "https://e.com/"))));
        Assert.Equal("[a](https://e.com/)b\n", Out(P(Link("rId1", PicRun("a")), R("b")), HyperlinkRelationships(("rId1", "https://e.com/"))));
    }

    [Fact]
    public void MD_LNK_05_SpaceAfterAltTextAlsoSeparatesTextInAnotherRun()
    {
        Assert.Equal("alt **Post**\n", Out(P(PicRun("alt"), R("Post", Bold))));
        Assert.Equal("**Pre** alt\n", Out(P(R("Pre", Bold), PicRun("alt"))));
    }

    [Fact]
    public void MD_LNK_05_SpaceAfterAltTextSurvivesATextBoxThatWritesNothing()
    {
        Assert.Equal("alt Post\n", Out(P(PicRun("alt"), Box("<w:p/>"), R("Post"))));
    }

    [Fact]
    public void MD_LNK_05_TwoPicturesInARowAreSeparated()
    {
        Assert.Equal("one two\n", Out(P(PicRun("one"), PicRun("two"))));
    }

    [Fact]
    public void MD_LNK_05_TextBoxThatWritesBlocksStartsANewBlockWithoutASpace()
    {
        Assert.Equal("alt\n\ninside\n\nPost\n", Out(P(PicRun("alt"), Box(PT("inside")), R("Post"))));
    }

    [Fact]
    public void MD_LNK_05_SpaceIsReportedAsReplacedTextForEachJoin()
    {
        (string markdown, string[] lines) = WithSidecar(P(R("Stop"), PicRun("a outline"), R("Post")));

        Assert.Equal("Stop a outline Post\n", markdown);
        string[] entries = [.. lines.Where(static l => l.Contains("MD-LNK-05", StringComparison.Ordinal))];
        Assert.Equal(2, entries.Length);
        Assert.Contains("\"text\":\"Stopa\"", entries[0], StringComparison.Ordinal);
        Assert.Contains("\"with\":\"Stop a\"", entries[0], StringComparison.Ordinal);
        Assert.Contains("\"text\":\"outlinePost\"", entries[1], StringComparison.Ordinal);
        Assert.Contains("\"with\":\"outline Post\"", entries[1], StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LNK_05_ChainOfGluedWordsIsReportedAsOneWord()
    {
        // anydoc writes RedBlackGreenYellow as one word. The parity tool reads words with \w, so it needs the whole word in one entry.
        (string markdown, string[] lines) = WithSidecar(P(PicRun("Red"), PicRun("Black"), PicRun("Green"), R("Yellow tail")));

        Assert.Equal("Red Black Green Yellow tail\n", markdown);
        string[] entries = [.. lines.Where(static l => l.Contains("MD-LNK-05", StringComparison.Ordinal))];
        Assert.Single(entries);
        Assert.Contains("\"text\":\"RedBlackGreenYellow\"", entries[0], StringComparison.Ordinal);
        Assert.Contains("\"with\":\"Red Black Green Yellow\"", entries[0], StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LNK_05_WordThatRunsThroughPlainTextBetweenTwoPicturesIsReportedOnce()
    {
        (string markdown, string[] lines) = WithSidecar(P(R("x"), PicRun("1"), R("ab"), PicRun("2"), R(" end")));

        Assert.Equal("x 1 ab 2 end\n", markdown);
        string[] entries = [.. lines.Where(static l => l.Contains("MD-LNK-05", StringComparison.Ordinal))];
        Assert.Single(entries);
        Assert.Contains("\"text\":\"x1ab2\"", entries[0], StringComparison.Ordinal);
        Assert.Contains("\"with\":\"x 1 ab 2\"", entries[0], StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LNK_05_WordEndsAtABreakAndTheReportFollows()
    {
        (_, string[] lines) = WithSidecar(P(R("Stop"), PicRun("a"), "<w:r><w:br/></w:r>", R("next")));

        string[] entries = [.. lines.Where(static l => l.Contains("MD-LNK-05", StringComparison.Ordinal))];
        Assert.Single(entries);
        Assert.Contains("\"text\":\"Stopa\"", entries[0], StringComparison.Ordinal);
    }

    // ---- Alt text cap (MD-LIM-01) ----

    [Fact]
    public void MD_LIM_01_AltTextAtTheCapIsKeptWhole()
    {
        string alt = new('a', 4096);

        Assert.Equal(alt + "\n", Out(P(PicRun(alt))));
    }

    [Fact]
    public void MD_LIM_01_AltTextOverTheCapIsCutAtACodePoint()
    {
        string alt = new('\u20AC', 3000);

        // 4,096 bytes hold 1,365 euro signs (4,095 bytes), and the cut never splits one.
        Assert.Equal(new string('\u20AC', 1365) + "\n", Out(P(PicRun(alt))));
        Assert.Equal(new string('b', 4096) + "\n", Out(P(PicRun(new string('b', 60_000)))));
    }

    [Fact]
    public void MD_LIM_01_CutAltTextIsReportedAsDroppedText()
    {
        (_, string[] lines) = WithSidecar(P(PicRun(new string('a', 4090) + " cut rest")));

        Assert.Contains(lines, static l => l.Contains("dropped-text", StringComparison.Ordinal) && l.Contains("MD-LNK-05", StringComparison.Ordinal));
    }

    // ---- Linked image ----

    [Fact]
    public void MD_LNK_05_LinkedImageWritesAnImageWithItsAltText()
    {
        Assert.Equal("![A chart](https://example.com/pic.png)\n", Out(P(PicRun("A chart", LinkedBlip))));
    }

    [Fact]
    public void MD_LNK_05_LinkedImageWithoutAltTextWritesAnImageWithEmptyAltText()
    {
        Assert.Equal("![](https://example.com/pic.png)\n", Out(P(PicRun(null, LinkedBlip))));
    }

    [Fact]
    public void MD_LNK_05_LinkedImageEscapesItsAltTextAsLinkText()
    {
        Assert.Equal("![a \\[b\\] * c](https://example.com/pic.png)\n", Out(P(PicRun("a [b] * c", LinkedBlip))));
    }

    [Fact]
    public void MD_LNK_05_LinkedImageWithARelativeTargetIsKept()
    {
        Assert.Equal("![x](images/pic one.png)\n".Replace("images/pic one.png", "<images/pic one.png>", StringComparison.Ordinal), Out(P(PicRun("x", LinkedBlip)), Rels(("rIdLink", "images/pic one.png", true))));
        Assert.Equal("![x](../pic.png)\n", Out(P(PicRun("x", LinkedBlip)), Rels(("rIdLink", "../pic.png", true))));
    }

    [Fact]
    public void MD_LNK_05_EmbedWinsOverLinkWhenBothAreSet()
    {
        // The embedded relationship is internal, so the picture is its alt text; the link is not read.
        Assert.Equal("alt\n", Out(P(PicRun("alt", "r:embed=\"rIdImg\" r:link=\"rIdLink\""))));
    }

    [Fact]
    public void MD_LNK_05_ExternalEmbedWritesAnImage()
    {
        Assert.Equal("![alt](https://example.com/pic.png)\n", Out(P(PicRun("alt", "r:embed=\"rIdLink\""))));
    }

    [Fact]
    public void MD_LNK_05_OnlyTheFirstBlipOfADrawingIsRead()
    {
        string drawing = "<w:drawing><wp:inline>" + DocPr("alt") + Pic(LinkedBlip) + Pic("r:embed=\"rIdImg\"") + "</wp:inline></w:drawing>";

        Assert.Equal("![alt](https://example.com/pic.png)\n", Out(P("<w:r>" + drawing + "</w:r>")));
    }

    [Fact]
    public void MD_LNK_05_ImageInsideLinkTextIsPartOfTheText()
    {
        Assert.Equal("[![alt](https://example.com/pic.png)](https://e.com/)\n", Out(P(Link("rId1", PicRun("alt", LinkedBlip))), Rels(("rIdLink", "https://example.com/pic.png", true)).Replace("</Relationships>", "<Relationship Id=\"rId1\" Type=\"" + RelationshipNamespace + "/hyperlink\" Target=\"https://e.com/\" TargetMode=\"External\"/></Relationships>", StringComparison.Ordinal)));
    }

    [Fact]
    public void MD_LNK_05_TextThatEndsInABangIsEscapedBeforeAnImage()
    {
        Assert.Equal("wow\\!![](https://example.com/pic.png)\n", Out(P(R("wow!"), PicRun(null, LinkedBlip))));
    }

    // ---- Targets that are not written ----

    [Theory]
    [InlineData("file:///C:/Users/x/pic.png")]
    [InlineData("FILE:///C:/pic.png")]
    [InlineData("  file://host/share/pic.png")]
    [InlineData("javascript:alert(1)")]
    [InlineData("JaVaScRiPt:alert")]
    [InlineData("vbscript:x")]
    [InlineData("data:image/png;base64,AAAA")]
    public void MD_LNK_05_ImageWithAFileOrScriptTargetWritesTheAltTextOnly(string target)
    {
        Assert.Equal("alt text\n", Out(P(PicRun("alt text", LinkedBlip)), Rels(("rIdLink", target, true))));
    }

    [Fact]
    public void MD_LNK_05_ImageWithAnEmptyOrTooLongTargetWritesTheAltTextOnly()
    {
        Assert.Equal("alt\n", Out(P(PicRun("alt", LinkedBlip)), Rels(("rIdLink", "", true))));
        Assert.Equal("alt\n", Out(P(PicRun("alt", LinkedBlip)), Rels(("rIdLink", "https://e.com/" + new string('a', 4096), true))));
    }

    [Fact]
    public void MD_LNK_05_ImageThatIsNotWrittenReportsTheWordsOfItsTargetAsDroppedText()
    {
        // The parity parser does not parse an image with the scheme file, so anydoc's line is text there, and its target is words.
        (string markdown, string[] lines) = WithSidecar(P(PicRun("see here", LinkedBlip)), Rels(("rIdLink", "file:///C:\\Users\\x\\pic.png", true)));

        Assert.Equal("see here\n", markdown);
        Assert.Contains(lines, static l => l.Contains("\"kind\":\"dropped-text\"", StringComparison.Ordinal) && l.Contains("MD-LNK-05", StringComparison.Ordinal) && l.Contains("Users", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_LNK_05_ImageWithAPictureDataUriIsReportedAsAnImageThatIsNotWritten()
    {
        (string markdown, string[] lines) = WithSidecar(P(PicRun("see here", LinkedBlip)), Rels(("rIdLink", "data:image/png;base64,AAAA", true)));

        Assert.Equal("see here\n", markdown);
        Assert.Contains(lines, static l => l.Contains("\"feature\":\"images\"", StringComparison.Ordinal) && l.Contains("\"delta\":-1", StringComparison.Ordinal));
        Assert.Contains(lines, static l => l.Contains("added-text", StringComparison.Ordinal) && l.Contains("see here", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_LNK_05_SpaceNextToAnImageThatIsNotWrittenIsNotReportedAsAGluedWord()
    {
        (string markdown, string[] lines) = WithSidecar(P(R("33"), PicRun("C:\\spacer.gif", LinkedBlip), R("tail")), Rels(("rIdLink", "file:///C:/spacer.gif", true)));

        Assert.Equal("33 C:\\\\spacer.gif tail\n", markdown);
        Assert.DoesNotContain(lines, static l => l.Contains("replaced-text", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_LNK_05_AltTextOfAnImageWithAnUnwrittenTargetInHiddenTextReportsNothingExtra()
    {
        (string markdown, string[] lines) = WithSidecar(P(R("x"), PicRun("secret", LinkedBlip, "<w:vanish/>")), Rels(("rIdLink", "file:///C:/s.png", true)));

        Assert.Equal("x\n", markdown);
        Assert.DoesNotContain(lines, static l => l.Contains("C:", StringComparison.Ordinal));
    }


    // ---- Where an image is ----

    [Fact]
    public void MD_LNK_05_ImageInAHeadingIsPartOfTheHeading()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

        Assert.Equal("# Title alt\n", Convert(Docx(PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title"), PicRun("alt")), styles, relationships: StandardRels())));
        Assert.Equal("# ![](https://example.com/pic.png)\n", Convert(Docx(PWith("<w:pStyle w:val=\"Heading1\"/>", PicRun(null, LinkedBlip)), styles, relationships: StandardRels())));
    }

    [Fact]
    public void MD_LNK_05_ImageInAListItemIsPartOfTheItem()
    {
        string numbering = NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Levels("bullet")) + NumberingXml.Num(1, 0));

        string markdown = Convert(Docx(PWith(NumberingXml.NumPr(1, 0), R("item "), PicRun("alt")), relationships: StandardRels(), numbering: numbering));

        Assert.Equal("- item alt\n", markdown);
    }

    [Fact]
    public void MD_LNK_05_ImageInATableCellIsPartOfTheCell()
    {
        string markdown = Out(Table(Tr(Tc(P(PicRun("one"))), Tc(P(PicRun("two", LinkedBlip)))), Row("a", "b")));

        Assert.Contains("| one | ![two](https://example.com/pic.png) |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LNK_05_ImageInALayoutCellIsPlainText()
    {
        Assert.Equal("alt\n", Out(Table(Tr(Tc(P(PicRun("alt")))))));
    }

    [Fact]
    public void MD_LNK_05_ImageInATextBoxParagraphIsWritten()
    {
        Assert.Equal("before\n\nIcon description\n", Out(P(R("before"), Box(P(PicRun("Icon description"))))));
    }

    [Fact]
    public void MD_SPC_11_PictureBesideATextBoxWritesNothing()
    {
        string group = "<w:r><w:drawing><wp:anchor>" + DocPr("outer alt") + "<a:graphic><a:graphicData><wpg:wgp>"
            + "<pic:pic xmlns:pic=\"" + PictureNamespace + "\"><pic:blipFill><a:blip r:embed=\"rIdImg\"/></pic:blipFill></pic:pic>"
            + "<wps:wsp><wps:txbx><w:txbxContent>" + PT("boxed") + "</w:txbxContent></wps:txbx></wps:wsp>"
            + "</wpg:wgp></a:graphicData></a:graphic></wp:anchor></w:drawing></w:r>";

        Assert.Equal("boxed\n", Out(P(group)));
    }

    [Fact]
    public void MD_SPC_11_AltTextAfterATextBoxIsNotRead()
    {
        string group = "<w:r><w:drawing><wp:anchor><wps:wsp><wps:txbx><w:txbxContent>" + PT("boxed") + "</w:txbxContent></wps:txbx></wps:wsp>" + DocPr("late alt") + "</wp:anchor></w:drawing></w:r>";

        Assert.Equal("boxed\n", Out(P(group)));
    }

    [Fact]
    public void MD_SPC_11_DrawingWithAChartWritesNothingNotEvenItsAltText()
    {
        const string ChartNamespace = "http://schemas.openxmlformats.org/drawingml/2006/chart";
        string chart = "<w:r><w:drawing><wp:inline>" + DocPr("A bar chart") + "<a:graphic><a:graphicData><c:chart xmlns:c=\"" + ChartNamespace + "\" r:id=\"rId7\"/></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";

        Assert.Equal("text\n", Out(P(R("text"), chart)));
    }

    [Fact]
    public void MD_SPC_11_DrawingWithADiagramWritesNothingNotEvenItsAltText()
    {
        string diagram = "<w:r><w:drawing><wp:inline>" + DocPr("A cycle") + "<a:graphic><a:graphicData><dgm:relIds xmlns:dgm=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\" r:dm=\"rId1\" r:lo=\"rId2\"/></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";

        Assert.Equal("text\n", Out(P(R("text"), diagram)));
    }

    [Fact]
    public void MD_SPC_11_ObjectThatHoldsADrawingWritesOnce()
    {
        // The Strict file of the Open XML SDK has a w:drawing inside a w:object. The inner drawing is a descendant, not a second root.
        string obj = "<w:r><w:object><w:drawing><wp:inline>" + DocPr("Inner alt") + Pic() + "</wp:inline></w:drawing></w:object></w:r>";

        Assert.Equal("Inner alt\n", Out(P(obj)));
    }

    [Fact]
    public void MD_SPC_11_AlternateContentWithDrawingMlAndVmlWritesTheImageOnce()
    {
        string run = "<w:r><mc:AlternateContent><mc:Choice Requires=\"wps\">" + PicDrawing("Once") + "</mc:Choice><mc:Fallback><w:pict><v:shape><v:imagedata r:id=\"rIdImg\"/></v:shape></w:pict></mc:Fallback></mc:AlternateContent></w:r>";

        Assert.Equal("Once\n", Out(P(run)));

        string linked = "<w:r><mc:AlternateContent><mc:Choice Requires=\"wps\">" + PicDrawing("Once", LinkedBlip) + "</mc:Choice><mc:Fallback><w:pict><v:shape><v:imagedata r:id=\"rIdLink\"/></v:shape></w:pict></mc:Fallback></mc:AlternateContent></w:r>";

        Assert.Equal("![Once](https://example.com/pic.png)\n", Out(P(linked)));
    }

    [Fact]
    public void MD_SPC_11_AlternateContentFallbackIsReadWhenNoChoiceQualifies()
    {
        string run = "<w:r><mc:AlternateContent><mc:Choice Requires=\"wpc\">" + PicDrawing("Wrong") + "</mc:Choice><mc:Fallback>" + PicDrawing("Right") + "</mc:Fallback></mc:AlternateContent></w:r>";

        Assert.Equal("Right\n", Out(P(run)));
    }

    // ---- Text that is not shown ----

    [Fact]
    public void MD_DOC_05_ImageInHiddenTextIsDropped()
    {
        Assert.Equal("shown\n", Out(P(R("shown"), PicRun("secret", runProperties: "<w:vanish/>"), PicRun("secret", LinkedBlip, "<w:vanish/>"))));
    }

    [Fact]
    public void MD_SPC_02_ImageInAPlaceholderIsKept()
    {
        Assert.Equal("a <!-- placeholder -->hint<!-- /placeholder --> b\n", Out(P(R("a "), Sdt("<w:showingPlcHdr/>", PicRun("hint")), R("b"))));
    }

    [Fact]
    public void MD_SPC_05_ImageInAFieldInstructionIsDropped()
    {
        Assert.Equal("result\n", Out(P(FldBegin, FldInstr("QUOTE x"), PicRun("instr"), FldSeparate, R("result"), FldEnd)));
    }

    [Fact]
    public void MD_SPC_04_ImageInADeletedRunIsNotRead()
    {
        string deleted = "<w:del w:id=\"1\" w:author=\"a\">" + PicRun("gone") + "</w:del>";

        Assert.Equal("kept\n", Out(P(R("kept"), deleted)));
    }

    [Fact]
    public void MD_DOC_05_ImageInAHiddenTextBoxIsDropped()
    {
        Assert.Equal("keep\n", Out(P(R("keep"), HiddenBox(P(PicRun("secret"))))));
    }

    [Fact]
    public void MD_DOC_05_HiddenImageIsReportedAsDroppedText()
    {
        (_, string[] lines) = WithSidecar(P(R("shown"), PicRun("secret words", runProperties: "<w:vanish/>")));

        Assert.Contains(lines, static l => l.Contains("MD-DOC-05", StringComparison.Ordinal) && l.Contains("secret words", StringComparison.Ordinal));
    }

    // ---- Embedded objects ----

    [Fact]
    public void MD_SPC_10_ObjectWritesItsProgId()
    {
        Assert.Equal("Embedded object: Excel.Sheet.12\n", Out(P(ObjectRun("Excel.Sheet.12"))));
    }

    [Fact]
    public void MD_SPC_10_ObjectWithoutAProgIdWritesObject()
    {
        Assert.Equal("Embedded object: object\n", Out(P(ObjectRun(null))));
        Assert.Equal("Embedded object:Lorem\n", Out(P(ObjectRun(""), R("Lorem"))));
    }

    [Fact]
    public void MD_SPC_10_AltTextReplacesTheObjectLine()
    {
        Assert.Equal("A worksheet\n", Out(P(ObjectRun("Excel.Sheet.12", "A worksheet"))));
    }

    [Fact]
    public void MD_SPC_10_ObjectLineIsSeparatedFromTheWordsAroundIt()
    {
        Assert.Equal("see Embedded object: Word.Document.8 here\n", Out(P(R("see"), ObjectRun("Word.Document.8"), R("here"))));
    }

    [Fact]
    public void MD_SPC_10_ProgIdIsCutAtSixtyFourBytes()
    {
        Assert.Equal("Embedded object: " + new string('p', 64) + "\n", Out(P(ObjectRun(new string('p', 200)))));
    }

    [Fact]
    public void MD_SPC_10_ObjectInHiddenTextIsDropped()
    {
        string hidden = "<w:r><w:rPr><w:vanish/></w:rPr><w:object><o:OLEObject ProgID=\"X.Y\"/></w:object></w:r>";

        Assert.Equal("x\n", Out(P(R("x"), hidden)));
    }

    // ---- Notes ----

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsOnlyAnImageWithAltTextIsWritten()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(PicRun("This footnote contains a picture")))), styles: null);

        Assert.Equal("a[^1]\n\n[^1]: This footnote contains a picture\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsOnlyAnImageWithoutAltTextIsBlank()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(PicRun(null)))));

        Assert.Equal("a\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsOnlyALinkedImageIsWritten()
    {
        byte[] docx = DocxWithNotes(
            P(R("a"), FootnoteRef(1)),
            Footnotes(Note("1", P(PicRun(null, LinkedBlip)))),
            footnoteRelationships: Rels(("rIdLink", "https://example.com/n.png", true)));

        Assert.Equal("a[^1]\n\n[^1]: ![](https://example.com/n.png)\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsOnlyAnImageInHiddenTextIsBlank()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(PicRun("secret", runProperties: "<w:vanish/>")))));

        Assert.Equal("a\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsAnObjectLineIsWritten()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(ObjectRun("Equation.3")))));

        Assert.Equal("a[^1]\n\n[^1]: Embedded object: Equation.3\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_ImageInANoteIsNotReportedAsDroppedWhenTheNoteIsWritten()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(PicRun("shown in the note")))));
        using var sidecar = new MemoryStream();
        using (var recorder = new DeviationRecorder(sidecar))
        {
            _ = Convert(docx, Options(deviations: recorder));
        }

        Assert.DoesNotContain("shown in the note", Encoding.UTF8.GetString(sidecar.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_NOTE_02_ProbeRecordsNothingAboutALinkInANote()
    {
        // The probe reads the note first and the writer reads it again. Only the writer reports the link that is not written, so it is reported once.
        byte[] docx = DocxWithNotes(
            P(R("a"), FootnoteRef(1)),
            Footnotes(Note("1", P(Link("rId5", R("click"))))),
            footnoteRelationships: HyperlinkRelationships(("rId5", "javascript:alert")));

        (string markdown, string[] lines) = WithSidecar(docx, stats: false);

        Assert.Equal("a[^1]\n\n[^1]: click\n", markdown);
        Assert.Single(lines, static l => l.Contains("MD-LNK-03", StringComparison.Ordinal));
    }

    // ---- Destinations ----

    [Fact]
    public void MD_LNK_02_BackslashInADestinationIsPercentEncoded()
    {
        Assert.Equal("[x](http://a/b%5C)\n", ConvertWithLinks(P(Link("rId1", R("x"))), "http://a/b\\"));
        Assert.Equal("![a](http://a/b%5Cc.png)\n", Out(P(PicRun("a", LinkedBlip)), Rels(("rIdLink", "http://a/b\\c.png", true))));
    }

    [Fact]
    public void MD_LNK_02_AmpersandThatStartsACharacterReferenceIsWrittenAsAnEntity()
    {
        Assert.Equal("[x](http://a/?q=1&amp;copy;b&amp;#35;)\n", ConvertWithLinks(P(Link("rId1", R("x"))), "http://a/?q=1&copy;b&#35;"));
    }

    [Fact]
    public void MD_LNK_02_AmpersandThatDoesNotStartAReferenceIsKept()
    {
        Assert.Equal("[x](http://a/?a=1&b=2&c)\n", ConvertWithLinks(P(Link("rId1", R("x"))), "http://a/?a=1&b=2&c"));
    }

    [Theory]
    [InlineData("javascript:alert")]
    [InlineData("JavaScript:alert")]
    [InlineData(" \u0001 javascript:alert")]
    [InlineData("vbscript:msgbox")]
    [InlineData("data:text/html,x")]
    [InlineData("DATA:text/html,x")]
    public void MD_LNK_03_LinkWithAScriptSchemeIsItsText(string target)
    {
        Assert.Equal("click\n", ConvertWithLinks(P(Link("rId1", R("click"))), target));
    }

    [Fact]
    public void MD_LNK_03_FieldLinkWithAScriptSchemeIsItsText()
    {
        Assert.Equal("click\n", Convert(P(Field("HYPERLINK \"javascript:alert\"", R("click")))));
    }

    [Theory]
    [InlineData("javascript&#58;alert", "[x](javascript&amp;#58;alert)")]
    [InlineData("javascript&colon;alert", "[x](javascript&amp;colon;alert)")]
    [InlineData("java&#9;script:alert", "[x](java&amp;#9;script:alert)")]
    [InlineData("&#106;avascript:alert", "[x](&amp;#106;avascript:alert)")]
    public void MD_LNK_03_EntityEncodedSchemeIsWrittenSoThatARendererSeesNoScheme(string target, string expected)
    {
        Assert.Equal(expected + "\n", ConvertWithLinks(P(Link("rId1", R("x"))), target));
    }

    [Fact]
    public void MD_LNK_03_LinkToAFileOrARelativePathIsKept()
    {
        Assert.Equal("[x](file:///C:/a.docx)\n", ConvertWithLinks(P(Link("rId1", R("x"))), "file:///C:/a.docx"));
        Assert.Equal("[x](mailto:a@b.c)\n", ConvertWithLinks(P(Link("rId1", R("x"))), "mailto:a@b.c"));
    }

    [Fact]
    public void MD_LNK_03_LinkWithAScriptSchemeReportsItsDestinationAsDroppedText()
    {
        string[] lines = WithSidecar(P(Link("rId1", R("click"))), HyperlinkRelationships(("rId1", "javascript:alert"))).Sidecar;

        Assert.Contains(lines, static l => l.Contains("\"kind\":\"dropped-text\"", StringComparison.Ordinal) && l.Contains("MD-LNK-03", StringComparison.Ordinal) && l.Contains("javascript:alert", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_LNK_02_FileLinkWithBackslashesReportsTheTwoSpellingsOfItsDestination()
    {
        (string markdown, string[] lines) = WithSidecar(P(Link("rId1", R("x"))), HyperlinkRelationships(("rId1", "file:///C:\\Users\\a\\b.docx")));

        Assert.Equal("[x](file:///C:%5CUsers%5Ca%5Cb.docx)\n", markdown);
        Assert.Contains(lines, static l => l.Contains("replaced-text", StringComparison.Ordinal) && l.Contains("MD-LNK-02", StringComparison.Ordinal) && l.Contains("%5CUsers", StringComparison.Ordinal));
        (_, string[] http) = WithSidecar(P(Link("rId1", R("x"))), HyperlinkRelationships(("rId1", "http://a/b\\c")));
        Assert.DoesNotContain(http, static l => l.Contains("MD-LNK-02", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("javascript:x", false, false)]
    [InlineData("JAVASCRIPT:x", false, false)]
    [InlineData("\t\n  javascript:x", false, false)]
    [InlineData("java\tscript:x", false, false)]
    [InlineData("java\nscript:x", false, false)]
    [InlineData("vbscript:x", false, false)]
    [InlineData("data:text/plain,x", false, false)]
    [InlineData("file:///a", false, true)]
    [InlineData("file:///a", true, false)]
    [InlineData("FiLe:///a", true, false)]
    [InlineData("https://a/b", true, true)]
    [InlineData("a/b:c", true, true)]
    [InlineData("javascript&#58;x", false, true)]
    [InlineData("javascript", false, true)]
    [InlineData("", false, true)]
    [InlineData("1javascript:x", false, true)]
    [InlineData("dataset:x", false, true)]
    [InlineData("a-very-long-scheme-name-that-is-not-a-script:x", false, true)]
    public void MD_LNK_03_SchemeTestReadsTheSchemeAsABrowserDoes(string destination, bool isImage, bool usable)
    {
        if (!isImage && destination.StartsWith("file", StringComparison.OrdinalIgnoreCase))
        {
            Assert.True(DocSight.Internal.Markdown.LinkDestination.IsUsable(Encoding.UTF8.GetBytes(destination), isImage: false));
            return;
        }

        Assert.Equal(usable, DocSight.Internal.Markdown.LinkDestination.IsUsable(Encoding.UTF8.GetBytes(destination), isImage));
    }

    // ---- Statistics for the structural check ----

    [Fact]
    public void MD_INL_01_StatsLineCountsTheImagesThatAreWritten()
    {
        (_, string[] sidecar) = WithSidecar(P(PicRun("a", LinkedBlip), R(" and "), PicRun("b", LinkedBlip), PicRun("embedded")), stats: true);

        Assert.Contains("\"images\":2", sidecar[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void MD_INL_01_StatsLineCountsAnImageInATableCellOnce()
    {
        (_, string[] sidecar) = WithSidecar(Table(Row("h1", "h2"), Tr(Tc(P(PicRun("x", LinkedBlip))), Cell("y"))), stats: true);

        Assert.Contains("\"images\":1", sidecar[^1], StringComparison.Ordinal);
    }

    // ---- Invariance and limits ----

    private static string Document() =>
        PT("intro") + P(R("Stop"), PicRun("outline"), R("Post")) + P(PicRun("linked", LinkedBlip), R(" tail")) + P(ObjectRun("Excel.Sheet.12"))
        + P(Link("rId1", PicRun("in link", LinkedBlip))) + Table(Row("a", "b"), Tr(Tc(P(PicRun("cell"))), Tc(P(PicRun("cell2", LinkedBlip)))))
        + P(R("box "), Box(P(R("inner"), PicRun("boxed alt")))) + P(PicRun(string.Join(' ', Enumerable.Repeat("long alt text", 300)))) + PT("end");

    private static byte[] DocumentBytes() => Docx(Document(), relationships: StandardRels().Replace("</Relationships>", "<Relationship Id=\"rId1\" Type=\"" + RelationshipNamespace + "/hyperlink\" Target=\"https://e.com/\" TargetMode=\"External\"/></Relationships>", StringComparison.Ordinal));

    [Fact]
    public void MD_ORD_03_ReadSizeAndTinyBuffersDoNotChangeTheOutputWithImages()
    {
        byte[] docx = DocumentBytes();
        string reference = Convert(docx);

        foreach (int readSize in new[] { 1, 7, 64, 257 })
        {
            Assert.Equal(reference, Convert(docx, Options(new DocxLimits { LexerReadSize = readSize })));
        }

        // A tiny paragraph buffer writes the long paragraphs in pieces. The words stay the same.
        string pieces = Convert(docx, Options(new DocxLimits { ParagraphBufferBytes = 64 }));
        Assert.Equal(reference.Replace("\n", " ", StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, pieces.Replace("\n", " ", StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public void MD_DOC_06_RecorderDoesNotChangeTheMarkdown()
    {
        byte[] docx = DocumentBytes();

        Assert.Equal(Convert(docx), WithSidecar(docx, stats: false).Markdown);
        Assert.Equal(Convert(docx), WithSidecar(docx, stats: true).Markdown);
    }

    [Fact]
    public void MD_DOC_06_EveryLimitGivesAPrefixOfTheFullOutputWithImages()
    {
        byte[] docx = DocumentBytes();
        string full = Convert(docx);

        for (long limit = 0; limit <= Encoding.UTF8.GetByteCount(full) + 60; limit += 3)
        {
            (byte[] bytes, DocxMarkdownResult result) = TruncationTests.Run(docx, limit);
            TruncationTests.AssertCutAtFlushUnit(full, limit, bytes, result);
        }
    }

    [Fact]
    public void MD_LIM_01_TinyParagraphBufferWritesImagesInPieces()
    {
        // Many images in one paragraph pass the paragraph buffer. Every image is still written once.
        string body = P(string.Concat(Enumerable.Range(0, 400).Select(static i => PicRun("alt" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), LinkedBlip))));
        string markdown = Convert(Docx(body, relationships: StandardRels()), Options(new DocxLimits { ParagraphBufferBytes = 256, ParagraphBufferItems = 16 }));

        Assert.Equal(400, markdown.Split("![alt", StringSplitOptions.None).Length - 1);
        Assert.Contains("![alt399](https://example.com/pic.png)", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfImagesAfterWarmUp()
    {
        byte[] small = ManyImages(100);
        byte[] large = ManyImages(10_000);
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        long smallBytes = Measured(small);
        long largeBytes = Measured(large);

        // The documents differ by 9,900 drawings. A cost per image of 4 bytes would already pass the bound.
        Assert.True(Math.Abs(largeBytes - smallBytes) < 32 * 1024, $"small: {smallBytes} bytes, large: {largeBytes} bytes");
    }

    private static byte[] ManyImages(int count)
    {
        var body = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            string n = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            body.Append(P(R("Stop"), PicRun("outline " + n), R("Post"), PicRun("linked " + n, LinkedBlip), ObjectRun("Excel.Sheet.12")));
        }

        return Docx(body.ToString(), relationships: StandardRels());
    }

    private static long Allocated(byte[] docx)
    {
        using var stream = new MemoryStream(docx);
        var sink = new DiscardingWriter();
        long before = GC.GetAllocatedBytesForCurrentThread();
        DocxMarkdown.Convert(stream, sink);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static long Measured(byte[] docx)
    {
        long smallest = long.MaxValue;
        for (int run = 0; run < 5; run++)
        {
            smallest = Math.Min(smallest, Allocated(docx));
        }

        return smallest;
    }

    [Fact]
    public void MD_LIM_01_DrawingWithAHugeDescrConvertsAndKeepsOnlyTheCap()
    {
        string markdown = Out(P(PicRun(new string('x', 60 * 1024))));

        Assert.Equal(new string('x', 4096) + "\n", markdown);
    }

    // ---- Helpers ----

    private static (string Markdown, string[] Sidecar) WithSidecar(string body, string? relationships = null, bool stats = false) =>
        WithSidecar(Docx(body, relationships: relationships ?? StandardRels()), stats);

    private static (string Markdown, string[] Sidecar) WithSidecar(byte[] docx, bool stats)
    {
        using var sidecar = new MemoryStream();
        string markdown;
        using (var recorder = new DeviationRecorder(sidecar, writeStats: stats))
        {
            markdown = Convert(docx, Options(deviations: recorder));
        }

        return (markdown, Encoding.UTF8.GetString(sidecar.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }
}
