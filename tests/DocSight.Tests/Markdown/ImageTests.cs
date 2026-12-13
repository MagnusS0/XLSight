using System.Text;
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

    // Every package of these tests holds the image part that rIdImg names, so an embedded image has a part to point to.
    private static byte[] Docx(string body, string? styles = null, string? relationships = null, string? numbering = null) =>
        WithImageParts(Md.Docx(body, styles, relationships: relationships, numbering: numbering));

    // The destination of the embedded image of StandardRels.
    private const string Part = "(word/media/image1.png)";

    // A blip whose relationship is missing: the image has no source, so its alt text is plain text.
    private const string NoPart = "r:embed=\"rIdNone\"";

    // ---- An embedded image ----

    public static TheoryData<string, string> EmbeddedImageCases => new()
    {
        // An embedded image writes its alt text and the name of its part.
        { P(PicRun("A red dot")), "![A red dot]" + Part + "\n" },
        // An embedded image without alt text writes an image with empty alt text.
        { PT("before") + P(PicRun(null)) + P(PicRun("")) + P(PicRun("  \n ")) + PT("after"), "before\n\n![]" + Part + "\n\n![]" + Part + "\n\n![]" + Part + "\n\nafter\n" },
        // Alt text of white space only is trimmed to nothing.
        { P(R("m "), PicRun("   "), R("z")), "m ![]" + Part + "z\n" },
        { P(R("m"), PicRun("\u00A0 "), R(" z")), "m![]" + Part + " z\n" },
        { P(R("m"), PicRun(" \t "), R("z")), "m![]" + Part + "z\n" },
        // Alt text is not emphasised in a bold run.
        { P(PicRun("The dot", runProperties: Bold)), "![The dot]" + Part + "\n" },
        { P(R("a "), PicRun("b"), R(" c")), "a ![b]" + Part + " c\n" },
        // Alt text is escaped as link text.
        { P(PicRun("# heading [look]")), "![# heading \\[look\\]]" + Part + "\n" },
        // Only the descr of the first docPr counts.
        { P("<w:r><w:drawing><wp:inline>" + DocPr("first") + DocPr("second") + Pic() + "</wp:inline></w:drawing></w:r>"), "![first]" + Part + "\n" },
        // Title and name are not alt text.
        { P(R("text"), "<w:r><w:drawing><wp:inline><wp:docPr id=\"1\" name=\"Name\" title=\"Title\"/>" + Pic() + "</wp:inline></w:drawing></w:r>"), "text![]" + Part + "\n" },
        // A line break in descr is a space.
        { P(PicRun("line one\nline two")), "![line one line two]" + Part + "\n" },
        // A VML image has no alt text, and writes the name of its part.
        { P(R("text"), VmlRun()), "text![]" + Part + "\n" },
        // A VML image with an external target writes an image.
        { P(VmlRun("rIdLink")), "![](https://example.com/pic.png)\n" },
        // A drawing that is not a picture writes its alt text.
        { P("<w:r><w:drawing><wp:inline>" + DocPr("A line shape") + "<a:graphic><a:graphicData><wps:wsp/></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>"), "A line shape\n" },
        // A missing relationship writes the alt text.
        { P(PicRun("alt", NoPart)), "alt\n" },
        // Two pictures in a row.
        { P(PicRun("one"), PicRun("two")), "![one]" + Part + "![two]" + Part + "\n" },
        // An image in a layout cell.
        { Table(Tr(Tc(P(PicRun("alt"))))), "![alt]" + Part + "\n" },
        // An image in a text box paragraph.
        { P(R("before"), Box(P(PicRun("Icon description")))), "before\n\n![Icon description]" + Part + "\n" },
    };

    [Theory]
    [MemberData(nameof(EmbeddedImageCases))]
    public void MD_LNK_05_EmbeddedImageWritesItsAltTextAndItsPartName(string body, string expected)
    {
        Assert.Equal(expected, Out(body));
    }

    // ---- Alt text as plain text ----

    public static TheoryData<string, string> PlainAltTextCases => new()
    {
        // No space is added across a break.
        { P(R("a"), "<w:r><w:br/></w:r>", PicRun("b", NoPart)), "a\\\nb\n" },
        // The space after alt text also separates text in another run.
        { P(PicRun("alt", NoPart), R("Post", Bold)), "alt **Post**\n" },
        { P(R("Pre", Bold), PicRun("alt", NoPart)), "**Pre** alt\n" },
        // The space after alt text survives a text box that writes nothing.
        { P(PicRun("alt", NoPart), Box("<w:p/>"), R("Post")), "alt Post\n" },
        // Two alt texts in a row are separated.
        { P(PicRun("one", NoPart), PicRun("two", NoPart)), "one two\n" },
        // A text box that writes blocks starts a new block without a space.
        { P(PicRun("alt", NoPart), Box(PT("inside")), R("Post")), "alt\n\ninside\n\nPost\n" },
        // Alt text is escaped as text in its context.
        { P(PicRun("# heading look", NoPart)), "\\# heading look\n" },
    };

    [Theory]
    [MemberData(nameof(PlainAltTextCases))]
    public void MD_LNK_05_ImageWithoutASourceWritesItsAltTextAsText(string body, string expected)
    {
        Assert.Equal(expected, Out(body));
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
        Assert.Equal(expected, Out(P(R(before), PicRun(alt, NoPart), R(after))));
    }

    [Fact]
    public void MD_LNK_05_ConsecutiveAltTextsAndTheTextAfterThemAreSeparatedBySpaces()
    {
        Assert.Equal("Red Black Green Yellow tail\n", Out(P(PicRun("Red", NoPart), PicRun("Black", NoPart), PicRun("Green", NoPart), R("Yellow tail"))));
    }

    [Fact]
    public void MD_LNK_05_PlainTextBetweenTwoAltTextsGetsASpaceOnBothSides()
    {
        Assert.Equal("x 1 ab 2 end\n", Out(P(R("x"), PicRun("1", NoPart), R("ab"), PicRun("2", NoPart), R(" end"))));
    }

    // ---- Alt text cap (MD-LIM-01) ----

    public static TheoryData<string, string> AltTextCapCases => new()
    {
        // Alt text at the cap is kept whole.
        { new string('a', 4096), "![" + new string('a', 4096) + "]" + Part + "\n" },
        // 4,096 bytes hold 1,365 euro signs (4,095 bytes), and the cut never splits one.
        { new string('\u20AC', 3000), "![" + new string('\u20AC', 1365) + "]" + Part + "\n" },
        { new string('b', 60_000), "![" + new string('b', 4096) + "]" + Part + "\n" },
        // A drawing with a huge descr converts and keeps only the cap.
        { new string('x', 60 * 1024), "![" + new string('x', 4096) + "]" + Part + "\n" },
    };

    [Theory]
    [MemberData(nameof(AltTextCapCases))]
    public void MD_LIM_01_AltTextOverTheCapIsCutAtACodePoint(string alt, string expected)
    {
        Assert.Equal(expected, Out(P(PicRun(alt))));
    }

    // ---- Linked image ----

    public static TheoryData<string, string> LinkedImageCases => new()
    {
        // A linked image writes an image with its alt text.
        { P(PicRun("A chart", LinkedBlip)), "![A chart](https://example.com/pic.png)\n" },
        // A linked image without alt text writes an image with empty alt text.
        { P(PicRun(null, LinkedBlip)), "![](https://example.com/pic.png)\n" },
        // A linked image escapes its alt text as link text.
        { P(PicRun("a [b] * c", LinkedBlip)), "![a \\[b\\] * c](https://example.com/pic.png)\n" },
        // r:embed wins over r:link, so the picture is the embedded part.
        { P(PicRun("alt", "r:embed=\"rIdImg\" r:link=\"rIdLink\"")), "![alt]" + Part + "\n" },
        // An external embed writes an image.
        { P(PicRun("alt", "r:embed=\"rIdLink\"")), "![alt](https://example.com/pic.png)\n" },
        // Only the first blip of a drawing is read.
        { P("<w:r><w:drawing><wp:inline>" + DocPr("alt") + Pic(LinkedBlip) + Pic("r:embed=\"rIdImg\"") + "</wp:inline></w:drawing></w:r>"), "![alt](https://example.com/pic.png)\n" },
        // Text that ends in a bang is escaped before an image.
        { P(R("wow!"), PicRun(null, LinkedBlip)), "wow\\!![](https://example.com/pic.png)\n" },
    };

    [Theory]
    [MemberData(nameof(LinkedImageCases))]
    public void MD_LNK_05_LinkedImageWritesAnImageWithItsAltText(string body, string expected)
    {
        Assert.Equal(expected, Out(body));
    }

    public static TheoryData<string, string, string> RelationshipCases => new()
    {
        // No space is added across a link boundary.
        { P(R("a"), Link("rId1", PicRun("b"))), HyperlinkRelationships(("rId1", "https://e.com/")), "a[b](https://e.com/)\n" },
        { P(Link("rId1", PicRun("a")), R("b")), HyperlinkRelationships(("rId1", "https://e.com/")), "[a](https://e.com/)b\n" },
        // A linked image with a relative target is kept.
        { P(PicRun("x", LinkedBlip)), Rels(("rIdLink", "images/pic one.png", true)), "![x](<images/pic one.png>)\n" },
        { P(PicRun("x", LinkedBlip)), Rels(("rIdLink", "../pic.png", true)), "![x](../pic.png)\n" },
        // An image inside link text is part of the text.
        {
            P(Link("rId1", PicRun("alt", LinkedBlip))),
            Rels(("rIdLink", "https://example.com/pic.png", true)).Replace("</Relationships>", "<Relationship Id=\"rId1\" Type=\"" + RelationshipNamespace + "/hyperlink\" Target=\"https://e.com/\" TargetMode=\"External\"/></Relationships>", StringComparison.Ordinal),
            "[![alt](https://example.com/pic.png)](https://e.com/)\n"
        },
        // An image with an empty or too long target writes the alt text only.
        { P(PicRun("alt", LinkedBlip)), Rels(("rIdLink", "", true)), "alt\n" },
        { P(PicRun("alt", LinkedBlip)), Rels(("rIdLink", "https://e.com/" + new string('a', 4096), true)), "alt\n" },
    };

    [Theory]
    [MemberData(nameof(RelationshipCases))]
    public void MD_LNK_05_ImageTargetInTheRelationshipsDecidesWhatIsWritten(string body, string relationships, string expected)
    {
        Assert.Equal(expected, Out(body, relationships));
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
    public void MD_LNK_05_AltTextOfAnImageWithAnUnwrittenTargetGetsASpaceNextToWords()
    {
        string markdown = Out(P(R("33"), PicRun("C:\\spacer.gif", LinkedBlip), R("tail")), Rels(("rIdLink", "file:///C:/spacer.gif", true)));

        Assert.Equal("33 C:\\\\spacer.gif tail\n", markdown);
    }


    // ---- Where an image is ----

    [Fact]
    public void MD_LNK_05_ImageInAHeadingIsPartOfTheHeading()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

        Assert.Equal("# Title![alt]" + Part + "\n", Convert(Docx(PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title"), PicRun("alt")), styles, relationships: StandardRels())));
        Assert.Equal("# ![](https://example.com/pic.png)\n", Convert(Docx(PWith("<w:pStyle w:val=\"Heading1\"/>", PicRun(null, LinkedBlip)), styles, relationships: StandardRels())));
    }

    [Fact]
    public void MD_LNK_05_ImageInAListItemIsPartOfTheItem()
    {
        string numbering = NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Levels("bullet")) + NumberingXml.Num(1, 0));

        string markdown = Convert(Docx(PWith(NumberingXml.NumPr(1, 0), R("item "), PicRun("alt")), relationships: StandardRels(), numbering: numbering));

        Assert.Equal("- item ![alt]" + Part + "\n", markdown);
    }

    [Fact]
    public void MD_LNK_05_ImageInATableCellIsPartOfTheCell()
    {
        string markdown = Out(Table(Tr(Tc(P(PicRun("one"))), Tc(P(PicRun("two", LinkedBlip)))), Row("a", "b")));

        Assert.Contains("| ![one]" + Part + " | ![two](https://example.com/pic.png) |", markdown, StringComparison.Ordinal);
    }

    public static TheoryData<string, string> DrawingRootCases => new()
    {
        // A picture beside a text box writes nothing.
        {
            "<w:r><w:drawing><wp:anchor>" + DocPr("outer alt") + "<a:graphic><a:graphicData><wpg:wgp>"
                + "<pic:pic xmlns:pic=\"" + PictureNamespace + "\"><pic:blipFill><a:blip r:embed=\"rIdImg\"/></pic:blipFill></pic:pic>"
                + "<wps:wsp><wps:txbx><w:txbxContent>" + PT("boxed") + "</w:txbxContent></wps:txbx></wps:wsp>"
                + "</wpg:wgp></a:graphicData></a:graphic></wp:anchor></w:drawing></w:r>",
            "boxed\n"
        },
        // Alt text after a text box is not read.
        { "<w:r><w:drawing><wp:anchor><wps:wsp><wps:txbx><w:txbxContent>" + PT("boxed") + "</w:txbxContent></wps:txbx></wps:wsp>" + DocPr("late alt") + "</wp:anchor></w:drawing></w:r>", "boxed\n" },
        // A drawing with a chart writes nothing, not even its alt text.
        { R("text") + "<w:r><w:drawing><wp:inline>" + DocPr("A bar chart") + "<a:graphic><a:graphicData><c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" r:id=\"rId7\"/></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>", "text\n" },
        // A drawing with a diagram writes nothing, not even its alt text.
        { R("text") + "<w:r><w:drawing><wp:inline>" + DocPr("A cycle") + "<a:graphic><a:graphicData><dgm:relIds xmlns:dgm=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\" r:dm=\"rId1\" r:lo=\"rId2\"/></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>", "text\n" },
        // The Strict file of the Open XML SDK has a w:drawing inside a w:object. The inner drawing is a descendant, not a second root.
        { "<w:r><w:object><w:drawing><wp:inline>" + DocPr("Inner alt") + Pic() + "</wp:inline></w:drawing></w:object></w:r>", "![Inner alt]" + Part + "\n" },
        // Alternate content with DrawingML and VML writes the image once.
        { "<w:r><mc:AlternateContent><mc:Choice Requires=\"wps\">" + PicDrawing("Once") + "</mc:Choice><mc:Fallback><w:pict><v:shape><v:imagedata r:id=\"rIdImg\"/></v:shape></w:pict></mc:Fallback></mc:AlternateContent></w:r>", "![Once]" + Part + "\n" },
        { "<w:r><mc:AlternateContent><mc:Choice Requires=\"wps\">" + PicDrawing("Once", LinkedBlip) + "</mc:Choice><mc:Fallback><w:pict><v:shape><v:imagedata r:id=\"rIdLink\"/></v:shape></w:pict></mc:Fallback></mc:AlternateContent></w:r>", "![Once](https://example.com/pic.png)\n" },
        // The alternate content fallback is read when no choice qualifies.
        { "<w:r><mc:AlternateContent><mc:Choice Requires=\"wpc\">" + PicDrawing("Wrong") + "</mc:Choice><mc:Fallback>" + PicDrawing("Right") + "</mc:Fallback></mc:AlternateContent></w:r>", "![Right]" + Part + "\n" },
    };

    [Theory]
    [MemberData(nameof(DrawingRootCases))]
    public void MD_SPC_11_DrawingWritesOneRootAndNothingForAChartDiagramOrGroupWithATextBox(string paragraphContent, string expected)
    {
        Assert.Equal(expected, Out(P(paragraphContent)));
    }

    // ---- Text that is not shown ----

    public static TheoryData<string, string> HiddenImageCases => new()
    {
        // An image in hidden text is dropped, embedded or linked.
        { P(R("shown"), PicRun("secret", runProperties: "<w:vanish/>"), PicRun("secret", LinkedBlip, "<w:vanish/>")), "shown\n" },
        // An image in a hidden text box is dropped.
        { P(R("keep"), HiddenBox(P(PicRun("secret")))), "keep\n" },
    };

    [Theory]
    [MemberData(nameof(HiddenImageCases))]
    public void MD_DOC_05_HiddenImageIsDropped(string body, string expected)
    {
        Assert.Equal(expected, Out(body));
    }

    [Fact]
    public void MD_SPC_02_ImageInAPlaceholderIsKept()
    {
        Assert.Equal("a <!-- placeholder -->![hint]" + Part + "<!-- /placeholder -->b\n", Out(P(R("a "), Sdt("<w:showingPlcHdr/>", PicRun("hint")), R("b"))));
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
    public void MD_DOC_05_HiddenImageWritesNothing()
    {
        Assert.Equal("shown\n", Out(P(R("shown"), PicRun("secret words", runProperties: "<w:vanish/>"))));
    }

    // ---- Embedded objects ----

    public static TheoryData<string, string> ObjectCases => new()
    {
        // An object writes its ProgID.
        { ObjectRun("Excel.Sheet.12"), "Embedded object: Excel.Sheet.12\n" },
        // An object without a ProgID writes "object".
        { ObjectRun(null), "Embedded object: object\n" },
        { ObjectRun("") + R("Lorem"), "Embedded object:Lorem\n" },
        // Alt text replaces the object line.
        { ObjectRun("Excel.Sheet.12", "A worksheet"), "A worksheet\n" },
        // The object line is separated from the words around it.
        { R("see") + ObjectRun("Word.Document.8") + R("here"), "see Embedded object: Word.Document.8 here\n" },
        // The ProgID is cut at 64 bytes.
        { ObjectRun(new string('p', 200)), "Embedded object: " + new string('p', 64) + "\n" },
        // An object in hidden text is dropped.
        { R("x") + "<w:r><w:rPr><w:vanish/></w:rPr><w:object><o:OLEObject ProgID=\"X.Y\"/></w:object></w:r>", "x\n" },
    };

    [Theory]
    [MemberData(nameof(ObjectCases))]
    public void MD_SPC_10_ObjectWritesOneLineWithItsProgIdOrAltText(string paragraphContent, string expected)
    {
        Assert.Equal(expected, Out(P(paragraphContent)));
    }

    // ---- Notes ----

    public static TheoryData<string, string> NoteImageCases => new()
    {
        // A note that holds only an image with alt text is written.
        { P(PicRun("This footnote contains a picture")), "a[^1]\n\n[^1]: This footnote contains a picture\n" },
        // A note that holds only an image without alt text is blank.
        { P(PicRun(null)), "a\n" },
        // A note that holds only an image in hidden text is blank.
        { P(PicRun("secret", runProperties: "<w:vanish/>")), "a\n" },
        // A note that holds an object line is written.
        { P(ObjectRun("Equation.3")), "a[^1]\n\n[^1]: Embedded object: Equation.3\n" },
    };

    [Theory]
    [MemberData(nameof(NoteImageCases))]
    public void MD_NOTE_02_NoteThatHoldsOnlyAnImageIsWrittenWhenTheImageWritesText(string noteContent, string expected)
    {
        Assert.Equal(expected, Convert(DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", noteContent)))));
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
    public void MD_NOTE_02_AltTextOfAnImageInANoteIsWritten()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(PicRun("shown in the note")))));

        Assert.Equal("a[^1]\n\n[^1]: shown in the note\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_LinkWithAScriptSchemeInANoteWritesItsTextOnly()
    {
        byte[] docx = DocxWithNotes(
            P(R("a"), FootnoteRef(1)),
            Footnotes(Note("1", P(Link("rId5", R("click"))))),
            footnoteRelationships: HyperlinkRelationships(("rId5", "javascript:alert")));

        Assert.Equal("a[^1]\n\n[^1]: click\n", Convert(docx));
    }

    // ---- Destinations ----

    [Theory]
    [InlineData("http://a/b\\", "[x](http://a/b%5C)")]
    // An ampersand that starts a character reference is written as an entity.
    [InlineData("http://a/?q=1&copy;b&#35;", "[x](http://a/?q=1&amp;copy;b&amp;#35;)")]
    // An ampersand that does not start a reference is kept.
    [InlineData("http://a/?a=1&b=2&c", "[x](http://a/?a=1&b=2&c)")]
    public void MD_LNK_02_BackslashAndCharacterReferenceInADestinationAreEncoded(string target, string expected)
    {
        Assert.Equal(expected + "\n", ConvertWithLinks(P(Link("rId1", R("x"))), target));
    }

    [Fact]
    public void MD_LNK_02_BackslashInAnImageDestinationIsPercentEncoded()
    {
        Assert.Equal("![a](http://a/b%5Cc.png)\n", Out(P(PicRun("a", LinkedBlip)), Rels(("rIdLink", "http://a/b\\c.png", true))));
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

    [Theory]
    [InlineData("file:///C:/a.docx", "[x](file:///C:/a.docx)")]
    [InlineData("mailto:a@b.c", "[x](mailto:a@b.c)")]
    public void MD_LNK_03_LinkToAFileOrAMailAddressIsKept(string target, string expected)
    {
        Assert.Equal(expected + "\n", ConvertWithLinks(P(Link("rId1", R("x"))), target));
    }

    [Fact]
    public void MD_LNK_02_FileLinkWithBackslashesWritesThemPercentEncoded()
    {
        string markdown = Out(P(Link("rId1", R("x"))), HyperlinkRelationships(("rId1", "file:///C:\\Users\\a\\b.docx")));

        Assert.Equal("[x](file:///C:%5CUsers%5Ca%5Cb.docx)\n", markdown);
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

    private static long Measured(byte[] docx)
    {
        long smallest = long.MaxValue;
        for (int run = 0; run < 5; run++)
        {
            smallest = Math.Min(smallest, Allocated(docx));
        }

        return smallest;
    }

    [Theory]
    [InlineData("r:embed")]
    [InlineData("r:link")]
    public void CharacterReferenceInImageRelationshipIdResolvesToSameImage(string attribute)
    {
        byte[] docx = Docx(P(ImageXml.PicRun("alt", $"{attribute}=\"rIdL&#105;nk\"")), relationships: ImageXml.StandardRels());

        Assert.Equal("![alt](https://example.com/pic.png)\n", Md.Convert(docx));
    }

    [Fact]
    public void CharacterReferenceInVmlImageRelationshipIdResolvesToSameImage()
    {
        byte[] docx = Docx(P(ImageXml.VmlRun("rIdL&#105;nk")), relationships: ImageXml.StandardRels());

        Assert.Equal("![](https://example.com/pic.png)\n", Md.Convert(docx));
    }
}
