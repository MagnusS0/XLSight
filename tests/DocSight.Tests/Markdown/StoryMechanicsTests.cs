using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NumberingXml;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// The enter and leave sequences of a story (section 2.3 of the M2a design), reached through a text box in a drawing.
public sealed class StoryMechanicsTests
{
    private const string Heading = "<w:outlineLvl w:val=\"0\"/>";

    private static readonly string s_numbering = BulletAndDecimal();
    private static readonly string s_longText = string.Join(' ', Enumerable.Repeat("word", 1200));

    private static string Item(int numId, string text, params string[] more) => PWith(NumPr(numId, 0), R(text), string.Concat(more));

    private static string Held(string text) => PWith("<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>", R(text));

    // ---- Anchor paragraph ----

    public static TheoryData<string, string?, string> AnchorCases => new()
    {
        // A story in a paragraph writes the anchor text before the story and the rest after it.
        { P(R("before"), Box(PT("inside")), R("after")), null, "before\n\ninside\n\nafter\n" },
        // A story that writes nothing does not split the anchor paragraph.
        { P(R("before "), Box("<w:p/>"), R("after")), null, "before after\n" },
        // A story after an anchor with only white space writes no block for the anchor.
        { P(R("  "), Box(PT("inside")), R("after")), null, "inside\n\nafter\n" },
        // A story restores the anchor state for later text: the emphasis and the link of the anchor text are the anchor's own after the story.
        { P(R("bold ", "<w:b/>"), Box(PT("inside")), R("plain")), null, "**bold**\n\ninside\n\nplain\n" },
        // A story inside the result of a hyperlink field ends the link at the split.
        {
            P(FldBegin, FldInstr("HYPERLINK \"https://example.com/\""), FldSeparate, R("link"), Box(PT("inside")), R(" tail"), FldEnd, R(" after")),
            null,
            "[link](https://example.com/)\n\ninside\n\ntail after\n"
        },
        // Two stories in one paragraph give the text between them its own block.
        { P(R("one"), Box(PT("first")), R("two"), Box(PT("second")), R("three")), null, "one\n\nfirst\n\ntwo\n\nsecond\n\nthree\n" },
        // A story in a heading gives the heading to the first piece that starts a block: the text before the story ...
        { PWith(Heading, R("Head"), Box(PT("inside")), R("tail")), null, "# Head\n\ninside\n\ntail\n" },
        // ... or the text after it.
        { PWith(Heading, Box(PT("inside")), R("Title")), null, "inside\n\n# Title\n" },
        // A story in a list item gives the marker to the first piece that starts a block: the text before the story ...
        { Item(2, "item", Box(PT("in")), R("rest")), s_numbering, "1. item\n\nin\n\nrest\n" },
        // ... or the text after it.
        { PWith(NumPr(1, 0), Box(PT("in")), R("text")), s_numbering, "in\n\n- text\n" },
        // A story in a list item with only white space writes no bare marker and steps the counter.
        { PWith(NumPr(2, 0), R(" "), Box(PT("in"))) + Item(2, "next"), s_numbering, "in\n\n2. next\n" },
        // Without a story, three items are one list ...
        { Item(2, "a") + Item(2, "b") + Item(2, "c"), s_numbering, "1. a\n2. b\n3. c\n" },
        // ... and a story with a list of its own does not continue the list around it. The counters go on, because the numbering is
        // shared, and the delimiter alternates, so the Markdown lists are three lists (MD-LST-09).
        { Item(2, "a") + P(Box(Item(2, "b"))) + Item(2, "c"), s_numbering, "1. a\n\n2) b\n\n3. c\n" },
    };

    [Theory]
    [MemberData(nameof(AnchorCases))]
    public void Story_InAnAnchorParagraph_SplitsTheAnchorIntoPiecesAroundTheStoryBlocks(string body, string? numbering, string expected)
    {
        Assert.Equal(expected, Output(body, numbering));
    }

    public static TheoryData<string, string?, string> StoryContentCases => new()
    {
        // A story ending with a chain of held paragraphs writes the chain before the anchor is restored.
        { PWith(NumPr(1, 0), R("item"), Box(Held("held")), R("rest")), s_numbering, "- item\n\nheld\n\nrest\n" },
        // A story with held paragraphs before the anchor keeps the anchor paragraph whole: the chain before the anchor is merged into
        // the anchor paragraph, which is written when the story starts.
        { Held("held ") + P(R("anchor"), Box(PT("inside")), R("tail")), null, "held anchor\n\ninside\n\ntail\n" },
        // A story inside a story writes the outer anchor first.
        { P(R("outer"), Box(P(R("mid"), Box(PT("inner")), R("tail"))), R("end")), null, "outer\n\nmid\n\ninner\n\ntail\n\nend\n" },
        // After more anchor text than the stash holds, the anchor is written at the start. The split happens whether or not the story
        // writes anything: with an empty box ...
        { P(R(s_longText), Box("<w:p/>"), R("tail")), null, s_longText + "\n\ntail\n" },
        // ... and with a box.
        { P(R(s_longText), Box(PT("inside")), R("tail")), null, s_longText + "\n\ninside\n\ntail\n" },
        // A story with a hidden anchor run is dropped with its text.
        { P(R("keep "), HiddenBox(PT("secret")), R("more")), null, "keep more\n" },
        // A story that is not shown steps no list counter.
        { Item(2, "a") + P(HiddenBox(Item(2, "b"))) + Item(2, "c"), s_numbering, "1. a\n2. c\n" },
        // A story in a field instruction is shown and leaves the instruction open.
        { P(FldBegin, "<w:r><w:instrText xml:space=\"preserve\"> X </w:instrText></w:r>", Box(PT("inside")), FldSeparate, R("result"), FldEnd), null, "inside\n\nresult\n" },
        // A story with an unterminated field in it does not hide the anchor text.
        { P(R("before "), Box(P(FldBegin, FldInstr("X"), R("never"))), R("after")), null, "before after\n" },
    };

    [Theory]
    [MemberData(nameof(StoryContentCases))]
    public void Story_WithHeldNestedHiddenOrFieldContent_KeepsTheAnchorAndTheStoryInOrder(string body, string? numbering, string expected)
    {
        Assert.Equal(expected, Output(body, numbering));
    }

    // ---- Tables ----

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
    public void Story_Split_DoesNotDependOnTheSizeOfTheParagraphBuffer()
    {
        string body = P(R("before "), R("bold", "<w:b/>"), Box(PT("inside")), R(" after")) + P(R("a"), Box("<w:p/>"), R("b"));
        var small = new DocxLimits { ParagraphBufferBytes = 64, ParagraphBufferItems = 8 };

        Assert.Equal(Output(body), Output(body, limits: small));
    }

    // ---- Stories that are not shown ----

    [Fact]
    public void Story_NotShown_ReportsTheDroppedTextUnderTheRuleOfTheAnchor()
    {
        StoryHarness.Result result = Read(P(R("keep"), HiddenBox(PT("secret words"))), withRecorder: true);

        Assert.Equal("keep\n", result.Markdown);
        Assert.Contains(result.Deviations, static line => line.Contains("\"MD-DOC-05\"", StringComparison.Ordinal) && line.Contains("secret words", StringComparison.Ordinal));
    }

    [Fact]
    public void Story_InAPlaceholderControl_IsKept()
    {
        string markdown = Output(Sdt("<w:showingPlcHdr/>", P(R("p"), Box(PT("inside")))));

        Assert.Contains("inside", markdown, StringComparison.Ordinal);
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
}
