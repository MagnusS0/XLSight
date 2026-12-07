using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class LinkTests
{
    [Fact]
    public void MD_LNK_01_ExternalHyperlinkRendersAsALinkToTheRelationshipTarget()
    {
        string markdown = ConvertWithLinks(P(R("see "), Link("rId1", R("the site")), R(" now")), "https://example.com/a");

        Assert.Equal("see [the site](https://example.com/a) now\n", markdown);
    }

    [Fact]
    public void MD_LNK_01_LinkTextKeepsItsEmphasisInsideTheBrackets()
    {
        string markdown = ConvertWithLinks(P(Link("rId1", R("plain "), R("bold", "<w:b/>"))), "https://e.com");

        Assert.Equal("[plain **bold**](https://e.com)\n", markdown);
    }

    [Fact]
    public void MD_INL_05_EmphasisNeverSpansALinkBoundary()
    {
        string markdown = ConvertWithLinks(P(R("a", "<w:b/>"), Link("rId1", R("b", "<w:b/>")), R("c", "<w:b/>")), "https://e.com");

        Assert.Equal("**a**[**b**](https://e.com)**c**\n", markdown);
    }

    [Fact]
    public void MD_LNK_01_RelativeTargetIsKeptAsWritten()
    {
        Assert.Equal("[doc](docs/readme.docx)\n", ConvertWithLinks(P(Link("rId1", R("doc"))), "docs/readme.docx"));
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

    [Fact]
    public void MD_LNK_04_InternalHyperlinkLinksToTheBookmarkName()
    {
        Assert.Equal("[go](#Section_1)\n", Convert(P(BookmarkLink("Section_1", R("go")))));
    }

    [Fact]
    public void MD_LNK_04_BookmarkNameKeepsOnlyUnreservedCharactersInTheFragment()
    {
        Assert.Equal("[go](#a%20b%C3%A9-._~)\n", Convert(P(BookmarkLink("a bé-._~", R("go")))));
    }

    [Fact]
    public void MD_LNK_04_LinkToAMissingBookmarkStaysALink()
    {
        Assert.Equal("[go](#nowhere)\n", Convert(P(BookmarkLink("nowhere", R("go")))));
    }

    [Fact]
    public void MD_LNK_04_BookmarkStartWritesAnAnchorAtItsPosition()
    {
        string markdown = Convert(RefTo("mid") + P(R("one "), "<w:bookmarkStart w:id=\"1\" w:name=\"mid\"/>", R("two")));

        Assert.Equal(RefToLine("mid") + "one <a id=\"mid\"></a>two\n", markdown);
    }

    [Theory]
    [InlineData("_GoBack")]
    [InlineData("_Toc12345")]
    public void MD_LNK_04_BookmarksOfWordAndOfTheTableOfContentsGetNoAnchor(string name)
    {
        Assert.Equal("text\n", Convert(P($"<w:bookmarkStart w:id=\"1\" w:name=\"{name}\"/>", R("text"))));
    }

    [Fact]
    public void MD_LNK_04_AnchorNameEscapesEntitiesAndDuplicatesStay()
    {
        string markdown = Convert(RefTo("a&b<c>\"d") + P("<w:bookmarkStart w:id=\"1\" w:name=\"a&amp;b&lt;c&gt;&quot;d\"/>", R("x "), "<w:bookmarkStart w:id=\"2\" w:name=\"a&amp;b&lt;c&gt;&quot;d\"/>", R("y")));

        Assert.Equal("[ref](#a%26b%3Cc%3E%22d)\n\n<a id=\"a&amp;b&lt;c&gt;&quot;d\"></a>x <a id=\"a&amp;b&lt;c&gt;&quot;d\"></a>y\n", markdown);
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
    public void MD_LNK_04_AnchorDoesNotSplitAStyledRunOrChangeEscaping()
    {
        string styled = Convert(RefTo("m") + P(R("a", "<w:b/>"), "<w:bookmarkStart w:id=\"1\" w:name=\"m\"/>", R(" b", "<w:b/>")));
        string plain = Convert(RefTo("m") + P(R("# a"), "<w:bookmarkStart w:id=\"1\" w:name=\"m\"/>", R(" b")));

        Assert.Equal(RefToLine("m") + "**a<a id=\"m\"></a> b**\n", styled);
        Assert.Equal(RefToLine("m") + "\\# a<a id=\"m\"></a> b\n", plain);
    }

    [Fact]
    public void MD_LNK_04_AnchorOutsideAParagraphMovesToTheNextParagraphOfTheContainer()
    {
        string markdown = Convert(RefTo("loose") + "<w:bookmarkStart w:id=\"1\" w:name=\"loose\"/>" + PT("first") + PT("second"));

        Assert.Equal(RefToLine("loose") + "<a id=\"loose\"></a>first\n\nsecond\n", markdown);
    }

    [Fact]
    public void MD_LNK_04_AnchorWithoutAFollowingParagraphInItsContainerIsDropped()
    {
        string table = "<w:tbl><w:tr><w:tc>" + PT("cell") + "<w:bookmarkStart w:id=\"1\" w:name=\"late\"/></w:tc></w:tr></w:tbl>";

        Assert.Equal("cell\n\nafter\n", Convert(table + PT("after")));
    }

    [Fact]
    public void MD_LNK_04_AnchorInAParagraphWithNoOtherVisibleContentMovesToTheNextParagraph()
    {
        string markdown = Convert(RefTo("empty") + P("<w:bookmarkStart w:id=\"1\" w:name=\"empty\"/>", R("  ")) + PT("next"));

        Assert.Equal(RefToLine("empty") + "<a id=\"empty\"></a>next\n", markdown);
    }

    [Fact]
    public void MD_LNK_04_AnchorInHiddenTextIsDropped()
    {
        string markdown = Convert(RefTo("m") + P(R("a"), "<w:bookmarkStart w:id=\"1\" w:name=\"m\"/>", R("hidden", "<w:vanish/>")));

        Assert.Equal(RefToLine("m") + "a<a id=\"m\"></a>\n", markdown);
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
    public void MD_LNK_01_LinkInsideAHyperlinkFieldIsNotNested()
    {
        string markdown = ConvertWithLinks(P(Field("HYPERLINK \"https://outer.com\"", R("a "), Link("rId1", R("b")), R(" c"))), "https://inner.com");

        Assert.Equal("[a b c](https://outer.com)\n", markdown);
    }

    [Fact]
    public void MD_LNK_01_HyperlinkFieldInsideAHyperlinkIsNotNested()
    {
        string markdown = ConvertWithLinks(P(Link("rId1", R("a "), Field("HYPERLINK \"https://inner.com\"", R("b")), R(" c"))), "https://outer.com");

        Assert.Equal("[a b c](https://outer.com)\n", markdown);
    }

    [Fact]
    public void MD_LNK_01_FieldInsideAHyperlinkKeepsItsResultInTheLinkText()
    {
        string markdown = ConvertWithLinks(P(Link("rId1", R("page "), Field("PAGE", R("7")))), "https://e.com");

        Assert.Equal("[page 7](https://e.com)\n", markdown);
    }

    [Fact]
    public void MD_LNK_01_HyperlinkInsideAFieldResultOfAnotherKindKeepsItsLink()
    {
        string markdown = ConvertWithLinks(P(Field("REF x", Link("rId1", R("inner")))), "https://e.com");

        Assert.Equal("[inner](https://e.com)\n", markdown);
    }

    [Fact]
    public void MD_LNK_01_HardBreakInsideLinkTextStaysInsideTheLink()
    {
        string markdown = ConvertWithLinks(P(Link("rId1", R("a") + "<w:r><w:br/></w:r>" + R("b"))), "https://e.com");

        Assert.Equal("[a\\\nb](https://e.com)\n", markdown);
    }
}
