using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NumberingXml;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// The enter and leave sequences of a story (section 2.3 of the M2a design), reached through the test seam of the reader:
// a w:txbxContent element that is a child of a run. These tests fix the mechanics before text boxes are read from drawings.
public sealed class StoryMechanicsTests
{
    private static readonly string s_numbering = BulletAndDecimal();

    private static string Item(int numId, string text, params string[] more) => PWith(NumPr(numId, 0), R(text), string.Concat(more));

    private static string Held(string text) => PWith("<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>", R(text));

    // ---- Anchor paragraph ----

    [Fact]
    public void Story_InAParagraph_WritesTheAnchorTextBeforeTheStoryAndTheRestAfterIt()
    {
        string markdown = Output(P(R("before"), Box(PT("inside")), R("after")));

        Assert.Equal("before\n\ninside\n\nafter\n", markdown);
    }

    [Fact]
    public void Story_ThatWritesNothing_DoesNotSplitTheAnchorParagraph()
    {
        string markdown = Output(P(R("before "), Box("<w:p/>"), R("after")));

        Assert.Equal("before after\n", markdown);
    }

    [Fact]
    public void Story_AfterAnAnchorWithOnlyWhiteSpace_WritesNoBlockForTheAnchor()
    {
        string markdown = Output(P(R("  "), Box(PT("inside")), R("after")));

        Assert.Equal("inside\n\nafter\n", markdown);
    }

    [Fact]
    public void Story_InAParagraph_RestoresTheAnchorStateForLaterText()
    {
        // The emphasis and the link of the anchor text are the anchor's own after the story.
        string markdown = Output(P(R("bold ", "<w:b/>"), Box(PT("inside")), R("plain")));

        Assert.Equal("**bold**\n\ninside\n\nplain\n", markdown);
    }

    [Fact]
    public void Story_InsideTheResultOfAHyperlinkField_EndsTheLinkAtTheSplit()
    {
        string body = P(FldBegin, FldInstr("HYPERLINK \"https://example.com/\""), FldSeparate, R("link"), Box(PT("inside")), R(" tail"), FldEnd, R(" after"));

        string markdown = Output(body);

        Assert.Equal("[link](https://example.com/)\n\ninside\n\ntail after\n", markdown);
    }

    [Fact]
    public void Story_TwoStoriesInOneParagraph_GiveTheTextBetweenThemItsOwnBlock()
    {
        string markdown = Output(P(R("one"), Box(PT("first")), R("two"), Box(PT("second")), R("three")));

        Assert.Equal("one\n\nfirst\n\ntwo\n\nsecond\n\nthree\n", markdown);
    }

    // ---- Kind of the anchor paragraph ----

    [Fact]
    public void Story_InAHeading_GivesTheHeadingToTheFirstPieceThatStartsABlock()
    {
        const string Heading = "<w:outlineLvl w:val=\"0\"/>";

        Assert.Equal("# Head\n\ninside\n\ntail\n", Output(PWith(Heading, R("Head"), Box(PT("inside")), R("tail"))));
        Assert.Equal("inside\n\n# Title\n", Output(PWith(Heading, Box(PT("inside")), R("Title"))));
    }

    [Fact]
    public void Story_InAListItem_GivesTheMarkerToTheFirstPieceThatStartsABlock()
    {
        Assert.Equal("1. item\n\nin\n\nrest\n", Output(Item(2, "item", Box(PT("in")), R("rest")), s_numbering));
        Assert.Equal("in\n\n- text\n", Output(PWith(NumPr(1, 0), Box(PT("in")), R("text")), s_numbering));
    }

    [Fact]
    public void Story_InAListItemWithOnlyWhiteSpace_WritesNoBareMarkerAndStepsTheCounter()
    {
        string body = PWith(NumPr(2, 0), R(" "), Box(PT("in"))) + Item(2, "next");

        string markdown = Output(body, s_numbering);

        Assert.Equal("in\n\n2. next\n", markdown);
    }

    [Fact]
    public void Story_WithAListOfItsOwn_DoesNotContinueTheListAroundIt()
    {
        string joined = Output(Item(2, "a") + Item(2, "b") + Item(2, "c"), s_numbering);
        string split = Output(Item(2, "a") + P(Box(Item(2, "b"))) + Item(2, "c"), s_numbering);

        Assert.Equal("1. a\n2. b\n3. c\n", joined);

        // The counters go on, because the numbering is shared, but the Markdown lists are three lists.
        Assert.Equal("1. a\n\n2. b\n\n3. c\n", split);
    }

    // ---- Held paragraphs, tables ----

    [Fact]
    public void Story_EndingWithAChainOfHeldParagraphs_WritesTheChainBeforeTheAnchorIsRestored()
    {
        string markdown = Output(PWith(NumPr(1, 0), R("item"), Box(Held("held")), R("rest")), s_numbering);

        Assert.Equal("- item\n\nheld\n\nrest\n", markdown);
    }

    [Fact]
    public void Story_WithHeldParagraphsBeforeTheAnchor_KeepsTheAnchorParagraphWhole()
    {
        // The chain before the anchor is merged into the anchor paragraph, which is written when the story starts.
        string markdown = Output(Held("held ") + P(R("anchor"), Box(PT("inside")), R("tail")));

        Assert.Equal("held anchor\n\ninside\n\ntail\n", markdown);
    }

    [Fact]
    public void Story_InATableCell_AddsBlocksToTheCell()
    {
        string markdown = Output(Table(Tr(Tc(P(R("before"), Box(PT("inside")), R("after"))), Tc(PT("other")))));

        Assert.Contains("before", markdown, StringComparison.Ordinal);
        Assert.True(markdown.IndexOf("before", StringComparison.Ordinal) < markdown.IndexOf("inside", StringComparison.Ordinal));
        Assert.True(markdown.IndexOf("inside", StringComparison.Ordinal) < markdown.IndexOf("after", StringComparison.Ordinal));
        Assert.True(markdown.IndexOf("after", StringComparison.Ordinal) < markdown.IndexOf("other", StringComparison.Ordinal));
    }

    [Fact]
    public void Story_WithATableInIt_WritesTheAnchorTextBeforeTheTable()
    {
        string markdown = Output(P(R("before"), Box(Table(Tr(Tc(PT("a")), Tc(PT("b"))), Tr(Tc(PT("c")), Tc(PT("d"))))), R("after")));

        int before = markdown.IndexOf("before", StringComparison.Ordinal);
        int table = markdown.IndexOf("| a", StringComparison.Ordinal);
        int after = markdown.IndexOf("after", StringComparison.Ordinal);
        Assert.True(before >= 0 && table > before && after > table, markdown);
    }

    // ---- Nesting ----

    [Fact]
    public void Story_InsideAStory_WritesTheOuterAnchorFirst()
    {
        string markdown = Output(P(R("outer"), Box(P(R("mid"), Box(PT("inner")), R("tail"))), R("end")));

        Assert.Equal("outer\n\nmid\n\ninner\n\ntail\n\nend\n", markdown);
    }

    private static string Nested(int levels)
    {
        string inner = PT("core");
        for (int i = 0; i < levels; i++)
        {
            inner = P(R("t" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)), Box(inner));
        }

        return inner;
    }

    [Fact]
    public void Story_NestedEightDeep_Converts()
    {
        StoryHarness.Result result = Read(Nested(8));

        Assert.Equal(8, result.MaxStoryDepth);
        Assert.EndsWith("core\n", result.Markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Story_NestedNineDeep_IsALimitError()
    {
        var error = Assert.Throws<DocSightException>(() => Read(Nested(9)));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    // ---- Anchors that are too large to wait ----

    [Fact]
    public void Story_AfterMoreAnchorTextThanTheStashHolds_WritesTheAnchorAtTheStart()
    {
        string longText = string.Join(' ', Enumerable.Repeat("word", 1200));

        // The split happens whether or not the story writes anything.
        string withEmptyBox = Output(P(R(longText), Box("<w:p/>"), R("tail")));
        string withBox = Output(P(R(longText), Box(PT("inside")), R("tail")));

        Assert.Equal(longText + "\n\ntail\n", withEmptyBox);
        Assert.Equal(longText + "\n\ninside\n\ntail\n", withBox);
    }

    [Fact]
    public void Story_Split_DoesNotDependOnTheSizeOfTheParagraphBuffer()
    {
        string body = P(R("before "), R("bold", "<w:b/>"), Box(PT("inside")), R(" after")) + P(R("a"), Box("<w:p/>"), R("b"));
        var small = new DocxLimits { ParagraphBufferBytes = 64, ParagraphBufferItems = 8 };

        Assert.Equal(Output(body), Output(body, limits: small));
    }

    // ---- Stories that are not shown ----

    [Fact]
    public void Story_WithAHiddenAnchorRun_IsDroppedWithItsText()
    {
        string markdown = Output(P(R("keep "), HiddenBox(PT("secret")), R("more")));

        Assert.Equal("keep more\n", markdown);
    }

    [Fact]
    public void Story_NotShown_StepsNoListCounter()
    {
        string body = Item(2, "a") + P(HiddenBox(Item(2, "b"))) + Item(2, "c");

        string markdown = Output(body, s_numbering);

        Assert.Equal("1. a\n2. c\n", markdown);
    }

    [Fact]
    public void Story_NotShown_ReportsTheDroppedTextUnderTheRuleOfTheAnchor()
    {
        StoryHarness.Result result = Read(P(R("keep"), HiddenBox(PT("secret words"))), withRecorder: true);

        Assert.Equal("keep\n", result.Markdown);
        Assert.Contains(result.Deviations, static line => line.Contains("\"MD-DOC-05\"", StringComparison.Ordinal) && line.Contains("secret words", StringComparison.Ordinal));
    }

    [Fact]
    public void Story_InAPlaceholderControl_IsDropped()
    {
        string markdown = Output(Sdt("<w:showingPlcHdr/>", P(R("p"), Box(PT("inside")))));

        Assert.DoesNotContain("inside", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Story_InADeletedRow_IsDropped()
    {
        string markdown = Output(Table(TrWith("<w:del w:id=\"1\" w:author=\"a\"/>", Tc(P(R("x"), Box(PT("inside"))))), Tr(Tc(PT("kept")))));

        Assert.DoesNotContain("inside", markdown, StringComparison.Ordinal);
        Assert.Contains("kept", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Story_InsideADroppedStory_IsDroppedWithTheRuleOfTheOuterStory()
    {
        StoryHarness.Result result = Read(P(R("keep"), HiddenBox(P(R("mid"), Box(PT("deep inner"))))), withRecorder: true);

        Assert.Equal("keep\n", result.Markdown);
        Assert.Contains(result.Deviations, static line => line.Contains("\"MD-DOC-05\"", StringComparison.Ordinal) && line.Contains("deep inner", StringComparison.Ordinal));
    }

    // ---- Fields ----

    [Fact]
    public void Story_InAFieldInstruction_IsShownAndLeavesTheInstructionOpen()
    {
        string body = P(FldBegin, "<w:r><w:instrText xml:space=\"preserve\"> X </w:instrText></w:r>", Box(PT("inside")), FldSeparate, R("result"), FldEnd);

        string markdown = Output(body);

        Assert.Equal("inside\n\nresult\n", markdown);
    }

    [Fact]
    public void Story_WithAnUnterminatedFieldInIt_DoesNotHideTheAnchorText()
    {
        string markdown = Output(P(R("before "), Box(P(FldBegin, FldInstr("X"), R("never"))), R("after")));

        Assert.Equal("before after\n", markdown);
    }

    [Fact]
    public void Story_WithAFieldOfItsOwn_LeavesTheOuterFieldResultIntact()
    {
        string body = P(
            FldBegin,
            FldInstr("HYPERLINK \"https://example.com/\""),
            FldSeparate,
            R("link "),
            Box(P(Field("PAGE", R("7")))),
            R("text"),
            FldEnd,
            R(" after"));
        string markdown = Output(body);

        Assert.Contains("link", markdown, StringComparison.Ordinal);
        Assert.EndsWith("after\n", markdown, StringComparison.Ordinal);
    }

    // ---- Recorder ----

    [Fact]
    public void Story_Paragraph_DoesNotClearTheRecorderTextOfTheAnchorParagraph()
    {
        // The no-break hyphen is text that DocSight adds, so the sidecar names the whole word at the end of the anchor paragraph.
        // The paragraph in the story has recorder scratch of its own, so it cannot clear the entry of the anchor paragraph.
        StoryHarness.Result result = Read(P(R("a well"), "<w:r><w:noBreakHyphen/></w:r>", Box("<w:p/>"), R("known word")), withRecorder: true);

        Assert.Equal("a well-known word\n", result.Markdown);
        Assert.Contains(result.Deviations, static line => line.Contains("\"MD-INL-06\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Story_Split_EndsTheJoiningOfDroppedSpans()
    {
        // Dropped text of the anchor and dropped text in the story are two entries, not one.
        StoryHarness.Result result = Read(P(R("keep "), R("alpha", "<w:vanish/>"), Box(P(R("shown"), R("beta", "<w:vanish/>")))), withRecorder: true);

        string[] dropped = [.. result.Deviations.Where(static line => line.Contains("dropped-text", StringComparison.Ordinal))];
        Assert.Equal(2, dropped.Length);
        Assert.Contains("alpha", dropped[0], StringComparison.Ordinal);
        Assert.Contains("beta", dropped[1], StringComparison.Ordinal);
    }

    // ---- The seam is closed in a normal reading ----

    [Fact]
    public void Document_WithATextBoxContentElement_StillWritesNothingForIt()
    {
        string markdown = Convert(Docx(P(R("before"), Box(PT("inside")), R("after"))));

        Assert.Equal("beforeafter\n", markdown);
    }
}
