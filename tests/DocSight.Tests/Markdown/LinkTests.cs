using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

public sealed class LinkTests
{
    public static TheoryData<string, string, string> ExternalLinkCases => new()
    {
        // An external hyperlink renders as a link to the relationship target.
        { P(R("see "), Link("rId1", R("the site")), R(" now")), "https://example.com/a", "see [the site](https://example.com/a) now\n" },
        // Link text keeps its emphasis inside the brackets.
        { P(Link("rId1", R("plain "), R("bold", "<w:b/>"))), "https://e.com", "[plain **bold**](https://e.com)\n" },
        // A relative target is kept as written.
        { P(Link("rId1", R("doc"))), "docs/readme.docx", "[doc](docs/readme.docx)\n" },
        // A link inside a hyperlink field is not nested.
        { P(Field("HYPERLINK \"https://outer.com\"", R("a "), Link("rId1", R("b")), R(" c"))), "https://inner.com", "[a b c](https://outer.com)\n" },
        // A hyperlink field inside a hyperlink is not nested.
        { P(Link("rId1", R("a "), Field("HYPERLINK \"https://inner.com\"", R("b")), R(" c"))), "https://outer.com", "[a b c](https://outer.com)\n" },
        // A field inside a hyperlink keeps its result in the link text.
        { P(Link("rId1", R("page "), Field("PAGE", R("7")))), "https://e.com", "[page 7](https://e.com)\n" },
        // A hyperlink inside a field result of another kind keeps its link.
        { P(Field("REF x", Link("rId1", R("inner")))), "https://e.com", "[inner](https://e.com)\n" },
        // A hard break inside link text stays inside the link.
        { P(Link("rId1", R("a") + "<w:r><w:br/></w:r>" + R("b"))), "https://e.com", "[a\\\nb](https://e.com)\n" },
    };

    [Theory]
    [MemberData(nameof(ExternalLinkCases))]
    public void MD_LNK_01_ExternalHyperlinkRendersAsALinkToItsTarget(string body, string target, string expected)
    {
        Assert.Equal(expected, ConvertWithLinks(body, target));
    }

    [Fact]
    public void MD_LNK_01_TargetModeSpelledWithACharacterReferenceIsExternal()
    {
        string body = P(R("see "), Link("rId1", R("site")));
        string plain = HyperlinkRelationships(("rId1", "https://e.com"));
        string spelled = plain.Replace("TargetMode=\"External\"", "TargetMode=\"Ext&#101;rnal\"", StringComparison.Ordinal);

        Assert.NotEqual(plain, spelled);
        Assert.Equal(Convert(Docx(body, relationships: plain)), Convert(Docx(body, relationships: spelled)));
    }

    [Fact]
    public void MD_INL_05_EmphasisNeverSpansALinkBoundary()
    {
        string markdown = ConvertWithLinks(P(R("a", "<w:b/>"), Link("rId1", R("b", "<w:b/>")), R("c", "<w:b/>")), "https://e.com");

        Assert.Equal("**a**[**b**](https://e.com)**c**\n", markdown);
    }

    [Theory]
    [InlineData("https://e.com/a b", "[t](<https://e.com/a b>)")]
    [InlineData("https://e.com/a(b)", "[t](<https://e.com/a(b)>)")]
    [InlineData("https://e.com/<x>|y", "[t](https://e.com/%3Cx%3E%7Cy)")]
    [InlineData("https://e.com/a\u0001b", "[t](https://e.com/a%01b)")]
    public void MD_LNK_02_DestinationEncodesAndWrapsAsTheRulesSay(string target, string expected)
    {
        Assert.Equal(expected + "\n", ConvertWithLinks(P(Link("rId1", R("t"))), target));
    }

    [Fact]
    public void MD_LNK_03_LinkWithoutADestinationRendersItsTextAsPlainText()
    {
        Assert.Equal("just text\n", Convert(P(Link("rId9", R("just text")))));
    }

    [Fact]
    public void MD_LNK_03_ExternalLinkWithEmptyTextRendersTheDestinationAsText()
    {
        Assert.Equal("[https://e.com](https://e.com)\n", ConvertWithLinks(P(Link("rId1", R("  "))), "https://e.com"));
    }

    [Fact]
    public void MD_LNK_03_InternalLinkWithEmptyTextRendersNothing()
    {
        Assert.Equal("after\n", Convert(P(BookmarkLink("target", "")) + PT("after")));
    }

    public static TheoryData<string> SuppressedLinkTextCases => new()
    {
        // Hidden link text after other text.
        { P(R("a"), Link("rId1", R("secret", "<w:vanish/>"))) + PT("b") },
        // A paragraph whose only content is a link with hidden text.
        { PT("a") + P(Link("rId1", R("secret", "<w:vanish/>"))) + PT("b") },
        // Hidden link text next to shown white space.
        { P(R("a"), Link("rId1", R(" "), R("secret", "<w:vanish/>"))) + PT("b") },
        // Deleted link text.
        { P(R("a"), Link("rId1", "<w:del w:id=\"1\" w:author=\"x\"><w:r><w:delText>gone</w:delText></w:r></w:del>")) + PT("b") },
        // Link text that moved away.
        { P(R("a"), Link("rId1", "<w:moveFrom w:id=\"1\" w:author=\"x\"><w:r><w:t>moved</w:t></w:r></w:moveFrom>")) + PT("b") },
        // A hidden text box in the link.
        { P(R("a"), Link("rId1", "<w:r><w:rPr><w:vanish/></w:rPr>" + Drawing(PT("secret")) + "</w:r>")) + PT("b") },
        // A hidden form-field check box in the link.
        { P(R("a"), Link("rId1", HiddenFormCheckbox)) + PT("b") },
        // Deleted text outside a deletion element.
        { P(R("a"), Link("rId1", "<w:r><w:delText>gone</w:delText></w:r>")) + PT("b") },
    };

    private const string HiddenFormCheckbox =
        "<w:r><w:rPr><w:vanish/></w:rPr><w:fldChar w:fldCharType=\"begin\"><w:ffData><w:checkBox><w:default w:val=\"1\"/></w:checkBox></w:ffData></w:fldChar></w:r>"
        + "<w:r><w:rPr><w:vanish/></w:rPr><w:instrText>FORMCHECKBOX</w:instrText></w:r><w:r><w:rPr><w:vanish/></w:rPr><w:fldChar w:fldCharType=\"end\"/></w:r>";

    [Theory]
    [MemberData(nameof(SuppressedLinkTextCases))]
    public void MD_LNK_03_LinkWhoseTextIsAllHiddenOrDeletedWritesNothing(string body)
    {
        Assert.Equal("a\n\nb\n", ConvertWithLinks(body, "https://secret.example/leak"));
    }

    public static TheoryData<string, string> EmptyLinkContentCases => new()
    {
        // A paragraph whose only content is an empty link.
        { P(Link("rId1", R("  "))), "[https://e.com](https://e.com)\n" },
        // An empty link before a text box is the text of the anchor paragraph.
        { P(Link("rId1", R(" ")), Box(PT("box"))), "[https://e.com](https://e.com)\n\nbox\n" },
        // An empty link after a text box is the rest of the anchor paragraph.
        { P(Box(PT("box")), Link("rId1", R(" "))), "box\n\n[https://e.com](https://e.com)\n" },
        // An anchor stays in a paragraph whose only content is an empty link.
        { RefTo("bm") + P(BookmarkStart("bm"), Link("rId1", R(" "))) + PT("next"), RefToLine("bm") + "<a id=\"bm\"></a>[https://e.com](https://e.com)\n\nnext\n" },
        // A link with hidden text writes nothing, so its anchor moves to the next paragraph.
        { RefTo("bm") + P(BookmarkStart("bm"), Link("rId1", R("x", "<w:vanish/>"))) + PT("next"), RefToLine("bm") + "<a id=\"bm\"></a>next\n" },
        // A table cell whose only content is an empty link.
        { Table(Tr(Tc(P(Link("rId1", R(" ")))), Cell("x")), Row("a", "b")), "| [https://e.com](https://e.com) | x |\n| --- | --- |\n| a | b |\n" },
        // A hard break before an empty link is followed by content, so it stays.
        { P("<w:r><w:t>Line</w:t><w:br/></w:r>", Link("rId1", R(" "))), "Line\\\n[https://e.com](https://e.com)\n" },
        // A hard break before a link with hidden text is at the end of the paragraph, so it is dropped.
        { P("<w:r><w:t>Line</w:t><w:br/></w:r>", Link("rId1", R("x", "<w:vanish/>"))), "Line\n" },
        // The same for a link without runs, after trailing white space.
        { P(R("Line "), "<w:r><w:br/></w:r>", Link("rId1")), "Line \\\n[https://e.com](https://e.com)\n" },
    };

    [Theory]
    [MemberData(nameof(EmptyLinkContentCases))]
    public void MD_LNK_03_EmptyLinkThatWritesItsDestinationIsContentOfItsParagraph(string body, string expected)
    {
        Assert.Equal(expected, ConvertWithLinks(body, "https://e.com"));
    }

    [Fact]
    public void MD_LNK_03_LinkWhoseOnlyContentIsAHiddenNoteReferenceWritesNothing()
    {
        byte[] docx = NotesXml.DocxWithNotes(
            P(R("a"), Link("rId1", NotesXml.FootnoteRef(1, "<w:vanish/>"))),
            NotesXml.SeparatedFootnotes(NotesXml.TextNote(1, "note")),
            links: [("rId1", "https://secret.example/leak")]);

        Assert.Equal("a\n", Convert(docx));
    }

    [Fact]
    public void MD_LNK_03_LinkWithHiddenAndShownTextWritesTheShownText()
    {
        Assert.Equal("[shown](https://e.com)\n", ConvertWithLinks(P(Link("rId1", R("secret", "<w:vanish/>"), R("shown"))), "https://e.com"));
    }

    public static TheoryData<string, string> InternalLinkCases => new()
    {
        // An internal hyperlink links to the bookmark name.
        { P(BookmarkLink("Section_1", R("go"))), "[go](#Section_1)\n" },
        // A bookmark name keeps only unreserved characters in the fragment.
        { P(BookmarkLink("a bé-._~", R("go"))), "[go](#a%20b%C3%A9-._~)\n" },
        // A link to a missing bookmark stays a link.
        { P(BookmarkLink("nowhere", R("go"))), "[go](#nowhere)\n" },
        // A bookmark start writes an anchor at its position.
        { RefTo("mid") + P(R("one "), "<w:bookmarkStart w:id=\"1\" w:name=\"mid\"/>", R("two")), RefToLine("mid") + "one <a id=\"mid\"></a>two\n" },
        // An anchor name escapes entities, and duplicates stay.
        {
            RefTo("a&b<c>\"d") + P("<w:bookmarkStart w:id=\"1\" w:name=\"a&amp;b&lt;c&gt;&quot;d\"/>", R("x "), "<w:bookmarkStart w:id=\"2\" w:name=\"a&amp;b&lt;c&gt;&quot;d\"/>", R("y")),
            "[ref](#a%26b%3Cc%3E%22d)\n\n<a id=\"a&amp;b&lt;c&gt;&quot;d\"></a>x <a id=\"a&amp;b&lt;c&gt;&quot;d\"></a>y\n"
        },
        // An anchor does not split a styled run or change escaping.
        { RefTo("m") + P(R("a", "<w:b/>"), "<w:bookmarkStart w:id=\"1\" w:name=\"m\"/>", R(" b", "<w:b/>")), RefToLine("m") + "**a<a id=\"m\"></a> b**\n" },
        { RefTo("m") + P(R("# a"), "<w:bookmarkStart w:id=\"1\" w:name=\"m\"/>", R(" b")), RefToLine("m") + "\\# a<a id=\"m\"></a> b\n" },
        // An anchor outside a paragraph moves to the next paragraph of the container.
        { RefTo("loose") + "<w:bookmarkStart w:id=\"1\" w:name=\"loose\"/>" + PT("first") + PT("second"), RefToLine("loose") + "<a id=\"loose\"></a>first\n\nsecond\n" },
        // An anchor without a following paragraph in its container is dropped.
        { "<w:tbl><w:tr><w:tc>" + PT("cell") + "<w:bookmarkStart w:id=\"1\" w:name=\"late\"/></w:tc></w:tr></w:tbl>" + PT("after"), "cell\n\nafter\n" },
        // An anchor in a paragraph with no other visible content moves to the next paragraph.
        { RefTo("empty") + P("<w:bookmarkStart w:id=\"1\" w:name=\"empty\"/>", R("  ")) + PT("next"), RefToLine("empty") + "<a id=\"empty\"></a>next\n" },
        // An anchor in hidden text is dropped.
        { RefTo("m") + P(R("a"), "<w:bookmarkStart w:id=\"1\" w:name=\"m\"/>", R("hidden", "<w:vanish/>")), RefToLine("m") + "a<a id=\"m\"></a>\n" },
    };

    [Theory]
    [MemberData(nameof(InternalLinkCases))]
    public void MD_LNK_04_InternalHyperlinkLinksToTheBookmarkAndTheBookmarkWritesAnAnchor(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Theory]
    [InlineData("_GoBack")]
    [InlineData("_Toc12345")]
    public void MD_LNK_04_BookmarksOfWordAndOfTheTableOfContentsGetNoAnchor(string name)
    {
        Assert.Equal("text\n", Convert(P($"<w:bookmarkStart w:id=\"1\" w:name=\"{name}\"/>", R("text"))));
    }

    [Fact]
    public void MD_LNK_04_AnchorInsideALinkGoesDirectlyBeforeTheLink()
    {
        string markdown = ConvertWithLinks(RefTo("m") + P(R("a "), Link("rId1", "<w:bookmarkStart w:id=\"1\" w:name=\"m\"/>" + R("text"))), "https://e.com");

        Assert.Equal(RefToLine("m") + "a <a id=\"m\"></a>[text](https://e.com)\n", markdown);
    }

    [Fact]
    public void MD_LNK_04_AnchorInAHeadingIsPartOfTheHeadingText()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

        string markdown = Convert(RefTo("h") + PWith("<w:pStyle w:val=\"Heading1\"/>", "<w:bookmarkStart w:id=\"1\" w:name=\"h\"/>", R("Title")), styles);

        Assert.Equal(RefToLine("h") + "# <a id=\"h\"></a>Title\n", markdown);
    }

    [Fact]
    public void MD_LNK_06_HyperlinkWithRelationshipAndAnchorKeepsTheFragment()
    {
        string markdown = ConvertWithLinks(P(LinkWith("rId1", " w:anchor=\"bm\"", R("t"))), "file.docx");

        Assert.Equal("[t](file.docx#bm)\n", markdown);
    }

    [Theory]
    [InlineData("HYPERLINK \"https://e.com/x\"", "[t](https://e.com/x)")]
    [InlineData("hyperlink \"https://e.com/x\"", "[t](https://e.com/x)")]
    [InlineData("HYPERLINK https://e.com/bare", "[t](https://e.com/bare)")]
    [InlineData("HYPERLINK \"https://e.com/\\\"q\\\"\"", "[t](https://e.com/\"q\")")]
    [InlineData("HYPERLINK \"https://e.com/p\" \\l \"frag\"", "[t](https://e.com/p#frag)")]
    [InlineData("HYPERLINK \\l \"sec2\"", "[t](#sec2)")]
    [InlineData("HYPERLINK \"#sec3\"", "[t](#sec3)")]
    [InlineData("HYPERLINK \\o \"tip text\" \"https://e.com/o\"", "[t](https://e.com/o)")]
    [InlineData("HYPERLINK \\t \"_blank\" \"https://e.com/t\"", "[t](https://e.com/t)")]
    [InlineData("HYPERLINK \"https://e.com/p\" \\o \\l \"frag\"", "[t](https://e.com/p#frag)")]
    public void MD_LNK_07_HyperlinkFieldInstructionGivesTheDestination(string instruction, string expected)
    {
        Assert.Equal(expected + "\n", Convert(P(Field(instruction, R("t")))));
    }

    [Theory]
    [InlineData("PAGEREF _Toc1 \\h")]
    [InlineData("HYPERLINK")]
    [InlineData("HYPERLINK \\l")]
    public void MD_LNK_07_InstructionWithoutAUsableDestinationKeepsTheResultAsText(string instruction)
    {
        Assert.Equal("t\n", Convert(P(Field(instruction, R("t")))));
    }

    [Fact]
    public void MD_LNK_07_FieldWithAnEmptyResultProducesNoLink()
    {
        Assert.Equal("a b\n", Convert(P(R("a "), Field("HYPERLINK \"https://e.com\"", R(" ")), R("b"))));
    }

    [Fact]
    public void MD_ESC_05_BracketsInLinkTextAreEscapedAndSyntaxStaysInert()
    {
        string markdown = ConvertWithLinks(P(Link("rId1", R("[a] *b* _c_ x]"))), "https://e.com");

        Assert.Equal("[\\[a\\] \\*b* \\_c_ x\\]](https://e.com)\n", markdown);
    }

    [Fact]
    public void MD_LNK_01_FieldLinkClosesAtTheEndOfItsParagraph()
    {
        string body = FldBegin + FldInstr("HYPERLINK \"https://e.com\"") + FldSeparate + R("one") + "</w:p><w:p>" + R("two") + FldEnd;

        Assert.Equal("[one](https://e.com)\n\ntwo\n", Convert("<w:p>" + body + "</w:p>"));
    }

    [Fact]
    public void CharacterReferenceInRelationshipIdResolvesToSameLink()
    {
        const string url = "https://example.org";
        string body = P("<w:hyperlink r:id=\"rId&#49;\">", R("Label"), "</w:hyperlink>");

        Assert.Equal("[Label](https://example.org)\n", ConvertWithLinks(body, url));
    }
}
