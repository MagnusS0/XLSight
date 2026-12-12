using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class FieldTests
{
    private const string TocGallery = "<w:docPartObj><w:docPartGallery w:val=\"Table of Contents\"/></w:docPartObj>";

    // The body and the Markdown.
    public static TheoryData<string, string> FieldCases => new()
    {
        // A complex field keeps the result and drops the instruction.
        { P(R("Page "), Field("PAGE \\* MERGEFORMAT", R("3")), R(" of x")), "Page 3 of x\n" },
        // A simple field keeps the result and drops the instruction.
        { P(R("Date: "), "<w:fldSimple w:instr=\" DATE \\@ &quot;yyyy&quot; \">" + R("2026") + "</w:fldSimple>"), "Date: 2026\n" },
        // A simple HYPERLINK field makes a link.
        { P("<w:fldSimple w:instr=\"HYPERLINK &quot;https://e.com&quot;\">" + R("site") + "</w:fldSimple>"), "[site](https://e.com)\n" },
        // A field without a separate produces nothing, and its instruction never appears.
        { P(R("a "), FldBegin, FldInstr("SEQ Figure"), FldEnd, R(" b")), "a  b\n" },
        // Nested fields use a stack.
        { P(R("["), FldBegin, FldInstr("IF "), Field("PAGE", R("5")), FldInstr(" > 3 \"yes\" \"no\""), FldSeparate, R("yes"), FldEnd, R("]")), "\\[yes]\n" },
        // The result of a field nested in an instruction is not shown.
        { P(FldBegin, FldInstr("QUOTE "), FldBegin, FldInstr("PAGE"), FldSeparate, R("hidden"), FldEnd, FldSeparate, R("shown"), FldEnd), "shown\n" },
        // A field result nested in a result is shown.
        { P(Field("REF outer", R("a "), Field("PAGE", R("7")), R(" b"))), "a 7 b\n" },
        // The result state survives the end of the paragraph.
        {
            "<w:p>" + FldBegin + FldInstr("TOC \\o \"1-3\"") + FldSeparate + R("first") + "</w:p>" + PT("second") + "<w:p>" + R("third") + FldEnd + R(" after") + "</w:p>",
            "first\n\nsecond\n\nthird after\n"
        },
        // A field in the instruction state at the end of its paragraph is abandoned and hides nothing after it.
        { "<w:p>" + R("a") + FldBegin + FldInstr("BROKEN") + "</w:p>" + PT("later") + "<w:p>" + R("more") + "</w:p>", "a\n\nlater\n\nmore\n" },
        // The separate and the end of an abandoned field are ignored.
        {
            "<w:p>" + FldBegin + FldInstr("BROKEN") + "</w:p>" + "<w:p>" + FldSeparate + R("stray result") + FldEnd + R(" tail") + "</w:p>" + PT("after"),
            "stray result tail\n\nafter\n"
        },
        // An abandoned field does not count against the field stack limit.
        { string.Concat(Enumerable.Range(0, 300).Select(static _ => "<w:p>" + FldBegin + FldInstr("X") + "</w:p>")) + PT("done"), "done\n" },
        // A PAGEREF result outside a table of contents stays as text.
        { P(R("see page "), Field("PAGEREF _Ref1 \\h", R("12"))), "see page 12\n" },
        // A hidden run inside a field result is dropped.
        { P(Field("REF x", R("a"), R("secret", "<w:vanish/>"), R("b"))), "ab\n" },
    };

    [Theory]
    [MemberData(nameof(FieldCases))]
    public void MD_SPC_05_FieldKeepsItsResultAndDropsItsInstruction(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_SPC_05_FieldCharacterTypeSpelledWithACharacterReferenceIsRead()
    {
        string body = P(R("a "), "<w:r><w:fldChar w:fldCharType=\"b&#101;gin\"/></w:r>", FldInstr("HYPERLINK \"https://e.com\""), "<w:r><w:fldChar w:fldCharType=\"sep&#97;rate\"/></w:r>", R("t"), "<w:r><w:fldChar w:fldCharType=\"&#x65;nd\"/></w:r>", R(" z"));

        Assert.Equal("a [t](https://e.com) z\n", Convert(body));
    }

    [Fact]
    public void MD_LIM_05_MoreOpenFieldsThanTheFieldStackHoldsIsALimitError()
    {
        string deep = FldBegin + FldInstr("A") + FldSeparate;
        string body = P(string.Concat(Enumerable.Repeat(deep, 65)) + R("x"));

        DocSightException ex = Assert.Throws<DocSightException>(() => Convert(body));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
    }

    [Fact]
    public void MD_DOC_05_HiddenRunStillDeliversFieldCharactersAndInstructions()
    {
        string body = P("<w:r><w:rPr><w:vanish/></w:rPr><w:fldChar w:fldCharType=\"begin\"/></w:r>", FldInstr("HYPERLINK \"https://e.com\""), FldSeparate, R("t"), FldEnd);

        Assert.Equal("[t](https://e.com)\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_07_TableOfContentsEntriesAreInternalLinksThatEndWithThePageNumber()
    {
        string entry1 = P(Link("rId1", R("Introduction"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc1 \\h", R("3"))));
        string entry2 = P(Link("rId2", R("Scope"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc2 \\h", R("5"))));
        string body = "<w:p>" + FldBegin + FldInstr("TOC \\o \"1-3\" \\h") + FldSeparate + "</w:p>" + entry1 + entry2 + "<w:p>" + FldEnd + "</w:p>" + PT("Body");

        string markdown = Convert(Docx(body, relationships: HyperlinkRelationships(("rId1", "#_Toc1"), ("rId2", "#_Toc2"))));

        Assert.Equal("[Introduction 3](#_Toc1)\n\n[Scope 5](#_Toc2)\n\nBody\n", markdown);
    }

    // The body and the Markdown.
    public static TheoryData<string, string> TableOfContentsCases => new()
    {
        // A HYPERLINK field inside a table of contents is an internal link with the page number.
        {
            "<w:p>" + FldBegin + FldInstr("TOC \\o \"1-3\"") + FldSeparate + "</w:p>"
                + P(Field("HYPERLINK \\l \"_Toc9\"", R("Entry"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc9 \\h", R("8"))))
                + "<w:p>" + FldEnd + "</w:p>",
            "[Entry 8](#_Toc9)\n"
        },
        // A page number written as plain text stays.
        { "<w:p>" + FldBegin + FldInstr("TOC") + FldSeparate + "</w:p>" + P(R("Chapter"), "<w:r><w:tab/></w:r>", R("9")) + "<w:p>" + FldEnd + "</w:p>", "Chapter 9\n" },
        // A PAGEREF after the table of contents stays after its end.
        { "<w:p>" + FldBegin + FldInstr("TOC") + FldSeparate + R("Entry") + FldEnd + "</w:p>" + P(R("page "), Field("PAGEREF x", R("4"))), "Entry\n\npage 4\n" },
        // The content control of the table-of-contents gallery keeps page numbers.
        {
            Sdt(
                "<w:docPartObj><w:docPartGallery w:val=\"Table of Contents\"/><w:docPartUnique/></w:docPartObj>",
                P(R("Overview"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc1 \\h", R("2"))) + P(R("Overview"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc1 \\h", R("2")))),
            "Overview 2\n\nOverview 2\n"
        },
        // An entry that holds only a page number keeps its paragraph.
        { Sdt(TocGallery, P(Field("PAGEREF x", R("4")))) + PT("after"), "4\n\nafter\n" },
    };

    [Theory]
    [MemberData(nameof(TableOfContentsCases))]
    public void MD_SPC_07_TableOfContentsEntryKeepsItsTextAndPageNumber(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_SPC_07_TableOfContentsFromTheCorpusPatternLinksToItsHeadingAndAnchorsIt()
    {
        // Word's own markup: a TOC field whose entries are HYPERLINK fields, each with a PAGEREF field and a bookmark on the heading.
        string entry(string name, string text, string page) =>
            "<w:p><w:pPr><w:pStyle w:val=\"TOC1\"/></w:pPr>"
            + (string.Equals(name, "_Toc1", StringComparison.Ordinal) ? FldBegin + FldInstr("TOC \\o \"1-3\" \\h \\z \\u") + FldSeparate : string.Empty)
            + FldBegin + FldInstr($"HYPERLINK \\l \"{name}\"") + FldSeparate + R(text) + "<w:r><w:tab/></w:r>"
            + Field($"PAGEREF {name} \\h", R(page)) + FldEnd + "</w:p>";
        string heading = "<w:p><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr><w:bookmarkStart w:id=\"1\" w:name=\"_Toc1\"/>" + R("Alpha") + "<w:bookmarkEnd w:id=\"1\"/></w:p>";
        string body = entry("_Toc1", "Alpha", "1") + entry("_Toc2", "Beta", "2") + "<w:p>" + FldEnd + "</w:p>" + heading;
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

        Assert.Equal("[Alpha 1](#_Toc1)\n\n[Beta 2](#_Toc2)\n\n# <a id=\"_Toc1\"></a>Alpha\n", Convert(body, styles));
    }
}
