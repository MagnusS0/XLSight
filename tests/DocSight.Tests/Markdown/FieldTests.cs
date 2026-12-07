using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class FieldTests
{
    [Fact]
    public void MD_SPC_05_ComplexFieldKeepsTheResultAndDropsTheInstruction()
    {
        Assert.Equal("Page 3 of x\n", Convert(P(R("Page "), Field("PAGE \\* MERGEFORMAT", R("3")), R(" of x"))));
    }

    [Fact]
    public void MD_SPC_05_SimpleFieldKeepsTheResultAndDropsTheInstruction()
    {
        string body = P(R("Date: "), "<w:fldSimple w:instr=\" DATE \\@ &quot;yyyy&quot; \">" + R("2026") + "</w:fldSimple>");

        Assert.Equal("Date: 2026\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_05_SimpleHyperlinkFieldMakesALink()
    {
        string body = P("<w:fldSimple w:instr=\"HYPERLINK &quot;https://e.com&quot;\">" + R("site") + "</w:fldSimple>");

        Assert.Equal("[site](https://e.com)\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_05_FieldWithoutSeparateProducesNothingAndItsInstructionNeverAppears()
    {
        Assert.Equal("a  b\n", Convert(P(R("a "), FldBegin, FldInstr("SEQ Figure"), FldEnd, R(" b"))));
    }

    [Fact]
    public void MD_SPC_05_NestedFieldsUseAStack()
    {
        string inner = Field("PAGE", R("5"));
        string body = P(R("["), FldBegin, FldInstr("IF "), inner, FldInstr(" > 3 \"yes\" \"no\""), FldSeparate, R("yes"), FldEnd, R("]"));

        Assert.Equal("\\[yes]\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_05_ResultOfAFieldNestedInAnInstructionIsNotShown()
    {
        string body = P(FldBegin, FldInstr("QUOTE "), FldBegin, FldInstr("PAGE"), FldSeparate, R("hidden"), FldEnd, FldSeparate, R("shown"), FldEnd);

        Assert.Equal("shown\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_05_FieldResultNestedInAResultIsShown()
    {
        string body = P(Field("REF outer", R("a "), Field("PAGE", R("7")), R(" b")));

        Assert.Equal("a 7 b\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_05_ResultStateSurvivesTheEndOfTheParagraph()
    {
        string body = "<w:p>" + FldBegin + FldInstr("TOC \\o \"1-3\"") + FldSeparate + R("first") + "</w:p>"
            + PT("second") + "<w:p>" + R("third") + FldEnd + R(" after") + "</w:p>";

        Assert.Equal("first\n\nsecond\n\nthird after\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_05_FieldInTheInstructionStateAtTheEndOfItsParagraphIsAbandonedAndHidesNothingAfterIt()
    {
        string body = "<w:p>" + R("a") + FldBegin + FldInstr("BROKEN") + "</w:p>" + PT("later") + "<w:p>" + R("more") + "</w:p>";

        Assert.Equal("a\n\nlater\n\nmore\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_05_SeparateAndEndOfAnAbandonedFieldAreIgnored()
    {
        string body = "<w:p>" + FldBegin + FldInstr("BROKEN") + "</w:p>"
            + "<w:p>" + FldSeparate + R("stray result") + FldEnd + R(" tail") + "</w:p>"
            + PT("after");

        Assert.Equal("stray result tail\n\nafter\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_05_AbandonedFieldDoesNotCountAgainstTheFieldStackLimit()
    {
        string broken = string.Concat(Enumerable.Range(0, 300).Select(static _ => "<w:p>" + FldBegin + FldInstr("X") + "</w:p>"));

        Assert.Equal("done\n", Convert(broken + PT("done")));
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
    public void MD_SPC_05_PageRefResultOutsideATableOfContentsStaysAsText()
    {
        Assert.Equal("see page 12\n", Convert(P(R("see page "), Field("PAGEREF _Ref1 \\h", R("12")))));
    }

    [Fact]
    public void MD_SPC_05_HiddenRunInsideAFieldResultIsDropped()
    {
        Assert.Equal("ab\n", Convert(P(Field("REF x", R("a"), R("secret", "<w:vanish/>"), R("b")))));
    }

    [Fact]
    public void MD_DOC_05_HiddenRunStillDeliversFieldCharactersAndInstructions()
    {
        string body = P("<w:r><w:rPr><w:vanish/></w:rPr><w:fldChar w:fldCharType=\"begin\"/></w:r>", FldInstr("HYPERLINK \"https://e.com\""), FldSeparate, R("t"), FldEnd);

        Assert.Equal("[t](https://e.com)\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_07_TableOfContentsEntriesAreTextWithoutPageNumbersOrLinks()
    {
        string entry1 = P(Link("rId1", R("Introduction"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc1 \\h", R("3"))));
        string entry2 = P(Link("rId2", R("Scope"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc2 \\h", R("5"))));
        string body = "<w:p>" + FldBegin + FldInstr("TOC \\o \"1-3\" \\h") + FldSeparate + "</w:p>" + entry1 + entry2 + "<w:p>" + FldEnd + "</w:p>" + PT("Body");

        string markdown = Convert(Docx(body, relationships: HyperlinkRelationships(("rId1", "#_Toc1"), ("rId2", "#_Toc2"))));

        Assert.Equal("Introduction\n\nScope\n\nBody\n", markdown);
    }

    [Fact]
    public void MD_SPC_07_HyperlinkFieldInsideATableOfContentsKeepsOnlyItsText()
    {
        string entry = P(Field("HYPERLINK \\l \"_Toc9\"", R("Entry"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc9 \\h", R("8"))));
        string body = "<w:p>" + FldBegin + FldInstr("TOC \\o \"1-3\"") + FldSeparate + "</w:p>" + entry + "<w:p>" + FldEnd + "</w:p>";

        Assert.Equal("Entry\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_07_PageNumberWrittenAsPlainTextStays()
    {
        string entry = P(R("Chapter"), "<w:r><w:tab/></w:r>", R("9"));
        string body = "<w:p>" + FldBegin + FldInstr("TOC") + FldSeparate + "</w:p>" + entry + "<w:p>" + FldEnd + "</w:p>";

        Assert.Equal("Chapter 9\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_07_PageRefAfterTheTableOfContentsStaysAfterItsEnd()
    {
        string toc = "<w:p>" + FldBegin + FldInstr("TOC") + FldSeparate + R("Entry") + FldEnd + "</w:p>";

        Assert.Equal("Entry\n\npage 4\n", Convert(toc + P(R("page "), Field("PAGEREF x", R("4")))));
    }

    [Fact]
    public void MD_SPC_07_ContentControlOfTheTableOfContentsGalleryDropsPageNumbers()
    {
        string entry = P(R("Overview"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc1 \\h", R("2")));
        string body = Sdt("<w:docPartObj><w:docPartGallery w:val=\"Table of Contents\"/><w:docPartUnique/></w:docPartObj>", entry + entry);

        Assert.Equal("Overview\n\nOverview\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_07_DroppedPageNumberIsReportedAsReplacedTextInTheSidecar()
    {
        string entry = P(R("Overview"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc1 \\h", R("2")));
        string body = Sdt("<w:docPartObj><w:docPartGallery w:val=\"Table of Contents\"/></w:docPartObj>", entry);

        (_, string[] sidecar) = ConvertWithDeviations(body);

        string line = Assert.Single(sidecar);
        Assert.Contains("\"kind\":\"replaced-text\"", line, StringComparison.Ordinal);
        Assert.Contains("\"rule\":\"MD-SPC-07\"", line, StringComparison.Ordinal);
        Assert.Contains("\"text\":\"Overview 2\"", line, StringComparison.Ordinal);
        Assert.Contains("\"with\":\"Overview\"", line, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_SPC_07_EntryThatHoldsOnlyAPageNumberIsReportedAsADroppedParagraphInTheSidecar()
    {
        string body = Sdt("<w:docPartObj><w:docPartGallery w:val=\"Table of Contents\"/></w:docPartObj>", P(Field("PAGEREF x", R("4"))));

        (_, string[] sidecar) = ConvertWithDeviations(body);

        string line = Assert.Single(sidecar);
        Assert.Contains("\"kind\":\"dropped-text\"", line, StringComparison.Ordinal);
        Assert.Contains("\"feature\":\"paragraphs\"", line, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_SPC_07_PageNumberOfAParagraphThatHoldsOnlyAPageNumberVanishes()
    {
        string body = Sdt("<w:docPartObj><w:docPartGallery w:val=\"Table of Contents\"/></w:docPartObj>", P(Field("PAGEREF x", R("4")))) + PT("after");

        Assert.Equal("after\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_07_TableOfContentsFromTheCorpusPatternWithBookmarksAndHyperlinkFields()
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

        Assert.Equal("Alpha\n\nBeta\n\n# Alpha\n", Convert(body, styles));
    }
}
