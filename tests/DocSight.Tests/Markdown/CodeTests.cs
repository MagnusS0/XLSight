using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Code blocks (MD-BLK-12): the style name through the basedOn chain, the paragraphs of a run as the lines of one fenced block, and the content as plain text.
public sealed class CodeTests
{
    internal const string UseCode = "<w:pStyle w:val=\"Code\"/>";
    private const string Deleted = "<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>";
    private const string Tab = "<w:r><w:tab/></w:r>";
    private const string Break = "<w:r><w:br/></w:r>";

    internal static readonly string s_styles = StyleXml.StylesPart(
        StyleXml.Style("Code", name: "Source Code")
        + StyleXml.Style("Pre", name: "HTML Preformatted")
        + StyleXml.Style("PreText", name: "Preformatted Text")
        + StyleXml.Style("MyCode", name: "My code", basedOn: "Code")
        + StyleXml.Style("Quote", name: "Quote")
        + StyleXml.Style("Heading1", name: "heading 1")
        + StyleXml.Style("CodeItem", name: "Code item", basedOn: "Code", paragraphProperties: NumberingXml.NumPr(1)));

    private static readonly string s_numbering = NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Levels("bullet")) + NumberingXml.Num(1, 0));

    internal static string C(string text) => PWith(UseCode, R(text));

    internal static string C(params string[] runs) => PWith(UseCode, runs);

    private static string Convert(string body, string? styles = null, string? numbering = null) => Md.Convert(body, styles ?? s_styles, numbering: numbering);

    [Fact]
    public void MD_BLK_12_OneCodeParagraphIsAFencedBlock()
    {
        Assert.Equal("```\nA\n```\n", Convert(C("A")));
    }

    [Theory]
    [InlineData("Code")]
    [InlineData("Pre")]
    [InlineData("PreText")]
    [InlineData("MyCode")]
    public void MD_BLK_12_TheThreeNamesAndAStyleBasedOnOneGiveCode(string styleId)
    {
        Assert.Equal("```\nA\n```\n", Convert(PWith($"<w:pStyle w:val=\"{styleId}\"/>", R("A"))));
    }

    [Fact]
    public void MD_BLK_12_AdjacentCodeParagraphsAreOneBlock()
    {
        Assert.Equal("```\nA\nB\n```\n", Convert(C("A") + C("B")));
    }

    [Fact]
    public void MD_BLK_12_BlankLineSeparatesTheBlockFromTheBlocksAroundIt()
    {
        Assert.Equal("before\n\n```\nA\n```\n\nafter\n", Convert(PT("before") + C("A") + PT("after")));
    }

    [Fact]
    public void MD_BLK_12_BlankParagraphsAtTheEdgesAreDroppedAndInsideAreKept()
    {
        string body = C("  ") + PWith(UseCode) + C("a") + PWith(UseCode) + C(" ") + C("b") + PWith(UseCode) + C("");

        Assert.Equal("```\na\n\n \nb\n```\n", Convert(body));
    }

    [Fact]
    public void MD_BLK_12_CodeThatHoldsOnlyBlankParagraphsWritesNothing()
    {
        Assert.Equal("after\n", Convert(PWith(UseCode) + C(" ") + PT("after")));
    }

    [Fact]
    public void MD_BLK_12_LeadingSpacesOfTheFirstLineAreKept()
    {
        Assert.Equal("```\n    indented\n  less\n```\n", Convert(C("    indented") + C("  less")));
    }

    [Theory]
    [InlineData("a ``` b", "````")]
    [InlineData("``", "```")]
    [InlineData("`````", "``````")]
    public void MD_BLK_12_FenceIsLongerThanTheLongestBacktickRun(string text, string fence)
    {
        Assert.Equal($"{fence}\n{text}\n{fence}\n", Convert(C(text)));
    }

    [Fact]
    public void MD_BLK_12_HardBreakIsALineEnd()
    {
        Assert.Equal("```\none\ntwo\nthree\n```\n", Convert(C(R("one"), Break, R("two")) + C("three")));
    }

    [Fact]
    public void MD_BLK_12_LineEndsAtTheEndOfTheBlockAreDropped()
    {
        Assert.Equal("```\none\n```\n", Convert(C(R("one"), Break, Break)));
        Assert.Equal("```\none\n\ntwo\n```\n", Convert(C(R("one"), Break, Break, R("two"), Break)));
    }

    [Fact]
    public void MD_BLK_12_TabIsATab()
    {
        Assert.Equal("```\n\tx\ta\n```\n", Convert(C(Tab, R("x"), Tab, R("a"))));
    }

    [Fact]
    public void MD_BLK_12_TabCharacterInTextStaysATab()
    {
        Assert.Equal("```\na\tb\n```\n", Convert(C("a\tb")));
    }

    [Fact]
    public void MD_BLK_12_TabAfterTheCapOf256IsASpace()
    {
        string body = PWith(UseCode, string.Concat(Enumerable.Repeat(Tab + R("x"), 258)));

        string markdown = Convert(body);

        Assert.Equal(256, markdown.Count(static c => c == '\t'));
        Assert.Equal(2, markdown.Count(static c => c == ' '));
    }

    [Fact]
    public void MD_BLK_12_TabInProseStaysASpace()
    {
        Assert.Equal("a b\n", Convert(P(R("a"), Tab, R("b"))));
    }

    [Fact]
    public void MD_BLK_12_EmphasisIsDroppedAndLinkTextIsKept()
    {
        string body = C(R("bold", "<w:b/>"), R(" and "), Link("rId1", R("link text")), R(" end", "<w:i/>"));

        string markdown = Md.Convert(Docx(body, s_styles, relationships: HyperlinkRelationships(("rId1", "https://example.com/"))));

        Assert.Equal("```\nbold and link text end\n```\n", markdown);
    }

    [Fact]
    public void MD_BLK_12_ContentIsNotEscaped()
    {
        Assert.Equal("```\n# not a heading * _ [x](y) <b> &amp; \\ |\n```\n", Convert(C("# not a heading * _ [x](y) <b> &amp; \\ |")));
    }

    [Fact]
    public void MD_BLK_12_AnchorIsDropped()
    {
        string body = C("<w:bookmarkStart w:id=\"1\" w:name=\"mark\"/>", R("text")) + Link("", string.Empty);

        Assert.Equal("```\ntext\n```\n", Convert(body.Replace(Link("", string.Empty), string.Empty, StringComparison.Ordinal)));
    }

    [Fact]
    public void MD_BLK_12_CheckBoxIsWrittenWithNoSpaceAfterIt()
    {
        string checkedBox = Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", R("☒"));
        string uncheckedBox = Sdt("<w14:checkbox><w14:checked w14:val=\"0\"/></w14:checkbox>", R("☐"));

        Assert.Equal("```\n[x]a [ ]b\n```\n", Convert(C(checkedBox, R("a "), uncheckedBox, R("b"))));
    }

    [Fact]
    public void MD_BLK_12_NoteReferenceIsNotWrittenAndItsNoteKeepsItsNumber()
    {
        byte[] docx = DocxWithNotes(
            P(R("first"), FootnoteRef(2)) + C(R("code"), FootnoteRef(1)),
            Footnotes(Note("1", PT("in code")), Note("2", PT("in prose"))),
            styles: s_styles);

        Assert.Equal("first[^1]\n\n```\ncode\n```\n\n[^2]: in code\n\n[^1]: in prose\n", Md.Convert(docx));
    }

    [Fact]
    public void MD_BLK_12_CodeAfterAListIsOutsideTheList()
    {
        string markdown = Convert(PWith(NumberingXml.NumPr(1, 0), R("item")) + C("x"), numbering: s_numbering);

        Assert.Equal("- item\n\n```\nx\n```\n", markdown);
    }

    [Fact]
    public void MD_BLK_12_NumberedCodeParagraphIsAListItem()
    {
        string markdown = Convert(C("a") + PWith("<w:pStyle w:val=\"CodeItem\"/>", R("item")) + PWith(UseCode + NumberingXml.NumPr(1, 0), R("direct")), numbering: s_numbering);

        Assert.Equal("```\na\n```\n\n- item\n- direct\n", markdown);
    }

    [Fact]
    public void MD_BLK_12_HeadingStyleBeatsTheCodeName()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("CodeHeading", name: "Source Code", paragraphProperties: "<w:outlineLvl w:val=\"1\"/>"));

        Assert.Equal("## Q\n", Md.Convert(PWith("<w:pStyle w:val=\"CodeHeading\"/>", R("Q")), styles));
    }

    [Fact]
    public void MD_BLK_12_QuoteAndCodeEndEachOther()
    {
        string body = PWith(QuoteTests.UseQuote, R("q1")) + C("c1") + PWith(QuoteTests.UseQuote, R("q2")) + PWith(QuoteTests.UseQuote, R("q3")) + C("c2") + PT("p");

        Assert.Equal("> q1\n\n```\nc1\n```\n\n> q2\n>\n> q3\n\n```\nc2\n```\n\np\n", Convert(body));
    }

    [Fact]
    public void MD_BLK_12_PlainParagraphEndsTheBlockAlsoWhenItIsEmpty()
    {
        Assert.Equal("```\na\n```\n\n```\nb\n```\n", Convert(C("a") + "<w:p/>" + C("b")));
        Assert.Equal("```\na\n```\n\n```\nb\n```\n", Convert(C("a") + PT("  ") + C("b")));
    }

    [Fact]
    public void MD_BLK_12_BlockLevelContentControlDoesNotEndTheBlock()
    {
        Assert.Equal("```\na\nb\nc\n```\n", Convert(C("a") + Sdt(string.Empty, C("b")) + "<w:customXml w:element=\"c\">" + C("c") + "</w:customXml>"));
    }

    [Fact]
    public void MD_BLK_12_TableEndsTheBlock()
    {
        string markdown = Convert(C("a") + Table(Row("x", "y"), Row("1", "2")) + C("b"));

        Assert.StartsWith("```\na\n```\n\n|", markdown, StringComparison.Ordinal);
        Assert.EndsWith("|\n\n```\nb\n```\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_BLK_12_TextBoxInACodeParagraphSplitsTheBlock()
    {
        string markdown = Convert(C("first") + PWith(UseCode, R("before "), Box(PT("boxed")), R("after")) + C("last"));

        Assert.Equal("```\nfirst\nbefore \n```\n\nboxed\n\n```\nafter\nlast\n```\n", markdown);
    }

    [Fact]
    public void MD_BLK_12_CodeInATextBoxIsAFencedBlock()
    {
        Assert.Equal("lead\n\n```\nboxed\nmore\n```\n\ntail\n", Convert(P(R("lead "), Box(C("boxed") + C("more")), R("tail"))));
    }

    [Fact]
    public void MD_BLK_12_CodeInANoteGetsTheDefinitionPrefix()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", C("one") + PWith(UseCode, R("two"), Break, R("three")) + PT("tail"))), styles: s_styles);

        Assert.Equal("a[^1]\n\n[^1]: ```\n    one\n    two\n    three\n    ```\n\n    tail\n", Md.Convert(docx));
    }

    [Fact]
    public void MD_BLK_12_BlankLineInsideCodeInANoteStaysBlank()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", C("one") + PWith(UseCode) + C("two"))), styles: s_styles);

        Assert.Equal("a[^1]\n\n[^1]: ```\n    one\n\n    two\n    ```\n", Md.Convert(docx));
    }

    [Fact]
    public void MD_BLK_12_CodeIsOneBlock()
    {
        var log = new BlockLog();

        Md.Convert(Docx(PT("a") + C("b") + C("c") + PT("d") + C("e"), s_styles), Options(observer: log));

        Assert.Equal(
            [(0, DocSight.Internal.Diagnostics.BlockKind.Paragraph), (1, DocSight.Internal.Diagnostics.BlockKind.Code), (2, DocSight.Internal.Diagnostics.BlockKind.Paragraph), (3, DocSight.Internal.Diagnostics.BlockKind.Code)],
            log.Blocks.Select(static b => (b.Ordinal, b.Kind)));
    }

    [Fact]
    public void MD_SPC_04_MergeChainThatEndsInACodeParagraphHasTabs()
    {
        string body = PWith(Deleted, R("a"), Tab, R("b")) + PWith(UseCode, R("c"), Tab, R("d"));

        Assert.Equal("```\na\tbc\td\n```\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_04_MergeChainThatEndsInAPlainParagraphHasSpacesAndKeepsItsNoteReference()
    {
        byte[] docx = DocxWithNotes(
            PWith(UseCode + Deleted, R("a"), Tab, R("b"), FootnoteRef(1)) + PT("end"),
            Footnotes(Note("1", PT("note"))),
            styles: s_styles);

        Assert.Equal("a b[^1]end\n\n[^1]: note\n", Md.Convert(docx));
    }

    [Fact]
    public void MD_SPC_04_MergeChainThatEndsInACodeParagraphDropsTheNoteReferenceOfAnEarlierParagraph()
    {
        byte[] docx = DocxWithNotes(
            PWith(Deleted, R("a"), FootnoteRef(1)) + PWith(UseCode, R("b")),
            Footnotes(Note("1", PT("note"))),
            styles: s_styles);

        Assert.Equal("```\nab\n```\n\n[^1]: note\n", Md.Convert(docx));
    }

    [Fact]
    public void MD_BLK_13_DefaultParagraphStyleThatIsCodeMakesTheParagraphsCode()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", name: "Preformatted Text", isDefault: true));

        (string markdown, string[] sidecar) = ConvertWithDeviations(PT("A") + PT("B"), styles);

        Assert.Equal("```\nA\nB\n```\n", markdown);
        Assert.Contains(sidecar, static l => l.Contains("\"MD-BLK-13\"", StringComparison.Ordinal) && l.Contains("\"code_fenced\"", StringComparison.Ordinal) && l.Contains("\"delta\":1", StringComparison.Ordinal));
        Assert.Contains(sidecar, static l => l.Contains("\"MD-BLK-13\"", StringComparison.Ordinal) && l.Contains("\"paragraphs\"", StringComparison.Ordinal) && l.Contains("\"delta\":-2", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_DOC_06_RecorderDoesNotChangeTheMarkdown()
    {
        string body = PT("p") + C("a") + C(R("b"), Tab, R("c")) + PWith(UseCode) + C("d") + PT("q") + C(new string('`', 5));

        string without = Md.Convert(Docx(body, s_styles));
        (string with, _) = ConvertWithDeviations(body, s_styles);

        Assert.Equal(without, with);
    }

    [Fact]
    public void MD_TBL_05_CodeInACellIsOneCodeSpan()
    {
        string markdown = Convert(Table(Tr(Tc(C("a") + C(R("b"), Break, R("c")) + PT("plain")), Cell("x")), Row("p", "q")));

        Assert.Contains("| `a b c`<br>plain | x |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_05_CodeSpanInACellEscapesPipesAndBackticksAndKeepsTabsAsSpaces()
    {
        string markdown = Convert(Table(Tr(Tc(C(R("a|b `x`"), Tab, R("c"))), Cell("x")), Row("p", "q")));

        Assert.Contains("| ``a\\|b `x` c`` | x |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_05_CodeRunEndsAtANonCodeParagraphAndTwoRunsAreTwoSpans()
    {
        string markdown = Convert(Table(Tr(Tc(C("a") + PT("mid") + C("b")), Cell("x")), Row("p", "q")));

        Assert.Contains("| `a`<br>mid<br>`b` | x |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_08_CodeInALayoutTableIsAFencedBlockOfTheBody()
    {
        Assert.Equal("```\na\nb\n```\n", Convert(Table(Tr(Tc(C("a") + C("b"))))));
    }

    [Fact]
    public void MD_LIM_03_CodeInACellThatIsLargerThanThePartIsOneSpanForEachPart()
    {
        var limits = new DocxLimits { ParagraphBufferBytes = 64 };
        string body = Table(Tr(Tc(Lines(30)), Cell("x")), Row("p", "q"));

        string markdown = Md.Convert(Docx(body, s_styles), Options(limits));

        string[] spans = markdown.Split('\n')[2].Split("<br>");
        Assert.True(spans.Length > 3);
        string text = string.Join(' ', spans).Replace("`", string.Empty, StringComparison.Ordinal);
        for (int i = 0; i < 30; i++)
        {
            Assert.Contains("line " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), text, StringComparison.Ordinal);
        }
    }

    // ---- Code larger than the hold (D9, B1) ----

    private static string Lines(int count, string prefix = "line ") => string.Concat(Enumerable.Range(0, count).Select(i => C(prefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture))));

    private static string Output(string body, int holdBytes, long maxOutputBytes = long.MaxValue, string? styles = null, DocxLimits? limits = null)
    {
        DocxLimits effective = (limits ?? new DocxLimits()) with { ParagraphBufferBytes = holdBytes };
        return Md.Convert(Docx(body, styles ?? s_styles), Options(effective, maxOutputBytes));
    }

    [Fact]
    public void MD_BLK_12_BlockLargerThanTheHoldKeepsAFenceAndIsOneBlock()
    {
        string body = PT("a") + Lines(40) + PT("b");
        var log = new BlockLog();
        string small = Md.Convert(Docx(body, s_styles), Options(new DocxLimits { ParagraphBufferBytes = 64 }, observer: log));

        string expected = "a\n\n```\n" + string.Concat(Enumerable.Range(0, 40).Select(static i => $"line {i}\n")) + "```\n\nb\n";
        Assert.Equal(expected, small);
        Assert.Equal(3, log.Blocks.Count);
    }

    [Fact]
    public void MD_BLK_12_StreamedBlockSwitchesToTildesAtALineThatCouldCloseTheFence()
    {
        // The hold is 64 bytes. The fence is three characters.
        string body = Lines(20) + C("```") + C("after") + C("```` x");

        string markdown = Output(body, 64);

        Assert.Contains("\n```\n\n~~~\n```\nafter\n```` x\n~~~\n", markdown, StringComparison.Ordinal);
        Assert.StartsWith("```\nline 0\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_BLK_12_StreamedBlockSwitchesBackToBackticksAtATildeLine()
    {
        string body = Lines(20) + C("```") + C("~~~~") + C("end");

        string markdown = Output(body, 64);

        Assert.Contains("```\n\n~~~\n```\n~~~\n\n```\n~~~~\nend\n```\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_BLK_12_RunShorterThanTheFenceDoesNotSwitch()
    {
        // A fence of 5 is chosen when the hold holds a run of 4. A later run of 4 is safe.
        string body = C("a ```` b") + Lines(20) + C("````") + C("x");

        string markdown = Output(body, 64);

        Assert.DoesNotContain("~~~", markdown, StringComparison.Ordinal);
        Assert.StartsWith("`````\n", markdown, StringComparison.Ordinal);
        Assert.Contains("\n````\nx\n`````\n", markdown, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(" ```", true)]
    [InlineData("   ```", true)]
    [InlineData("    ```", false)]
    [InlineData("\t```", false)]
    [InlineData("x```", false)]
    public void MD_BLK_12_IndentOfThreeSpacesCountsAndFourDoNot(string line, bool switches)
    {
        string markdown = Output(Lines(20) + C(line) + C("tail"), 64);

        Assert.Equal(switches, markdown.Contains("~~~", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_BLK_12_OutputOfAStreamedBlockDoesNotDependOnTheReadSize()
    {
        string body = Lines(30) + C("```") + C("~~~") + C("``") + Lines(5);
        string reference = Output(body, 64);

        foreach (int readSize in new[] { 1, 7, 257 })
        {
            Assert.Equal(reference, Output(body, 64, limits: new DocxLimits { LexerReadSize = readSize }));
        }
    }

    [Theory]
    [InlineData(4096)]
    [InlineData(4097)]
    [InlineData(5000)]
    [InlineData(7777)]
    [InlineData(65536)]
    public void MD_BLK_12_RunAtThePieceBoundaryGivesTheSameOutputWhateverTheBufferSize(int bufferBytes)
    {
        // One paragraph of 75 KiB, so that every buffer size here streams the block in pieces. Runs of two backticks are safe, and runs of 64 are not.
        // The runs sit at offsets that fall on a piece boundary for one of the buffer sizes.
        var paragraph = new StringBuilder();
        for (int i = 0; i < 12000; i++)
        {
            paragraph.Append(R("l" + i.ToString(System.Globalization.CultureInfo.InvariantCulture))).Append(Break);
            if (i == 11000 || i == 11800)
            {
                paragraph.Append(R(new string('`', 63))).Append(R("`")).Append(Break);
            }

            if (i % 1000 == 500)
            {
                paragraph.Append(R("``")).Append(Break);
            }
        }

        string body = PWith(UseCode, paragraph.ToString());
        string reference = Output(body, 4096);

        string markdown = Output(body, bufferBytes);

        Assert.Equal(reference, markdown);
        Assert.Single(markdown.Split("\n\n~~~\n").Skip(1));
    }

    [Fact]
    public void MD_BLK_12_LineOf200KiBacktickInAStreamedBlockStaysCode()
    {
        string body = C("first") + C(new string('`', 200 * 1024)) + C("<script>alert(1)</script>") + C("# heading") + PT("after");

        string markdown = Output(body, 4096);

        string fence = new('`', 64);
        Assert.StartsWith($"{fence}\nfirst\n{fence}\n\n~~~\n{fence}", markdown, StringComparison.Ordinal);
        Assert.EndsWith("\n<script>alert(1)</script>\n# heading\n~~~\n\nafter\n", markdown, StringComparison.Ordinal);
        Assert.Equal(string.Empty, OutsideFences(markdown).Replace("\n", string.Empty, StringComparison.Ordinal).Replace("after", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void MD_BLK_12_ContentThatLooksLikeMarkdownStaysInsideTheFence()
    {
        string[] lines = ["# H", "> q", "- item", "1. one", "<div>", "---", "|a|b|", "[x]: http://e.com", "```", "~~~", "    ```", " ``` x", "~~~~ y"];
        string body = string.Concat(lines.Select(static l => C(l)));

        foreach (int hold in new[] { 16, 64, 4096 })
        {
            string markdown = Output(body, hold);

            // The text that is outside every fence is nothing but fences and blank lines.
            string outside = OutsideFences(markdown);
            Assert.Equal(string.Empty, outside.Replace("\n", string.Empty, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void MD_BLK_12_LineOf200KiBacktickInANoteGivesTheShapeThatBothRenderersParse()
    {
        // The same text is a case of .local/parity/footnote_render_check.py, which parses it with markdown-it and cmark-gfm.
        string lines = C("first") + C(new string('`', 200000)) + C("<script>x</script>") + C("# h") + C("- li") + C("> q") + PT("after");
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", lines)), styles: s_styles);
        var limits = new DocxLimits { ParagraphBufferBytes = 4096 };
        string fence = new('`', 64);

        string markdown = Md.Convert(docx, Options(limits));

        string expected = "a[^1]\n\n[^1]: " + fence + "\n    first\n    " + fence + "\n\n    ~~~\n    " + new string('`', 200000) + "\n    <script>x</script>\n    # h\n    - li\n    > q\n    ~~~\n\n    after\n";
        Assert.Equal(expected, markdown);
    }

    [Fact]
    public void MD_BLK_12_TruncationInsideCodeInANoteGivesTheShapeThatBothRenderersParse()
    {
        // A case of .local/parity/footnote_render_check.py: the closing fence has the indent of the definition, and the notice is at column 0.
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", C("one") + C("two") + C(new string('x', 100)) + C("last"))), styles: s_styles);
        var limits = new DocxLimits { ParagraphBufferBytes = 16 };
        bool seen = false;

        for (long limit = 60; limit < 400; limit++)
        {
            string text = Encoding.UTF8.GetString(TruncationTests.Run(docx, limit, limits).Bytes);
            string notice = TruncationTests.Notice(limit);
            seen |= text.StartsWith("a[^1]\n\n[^1]: ```\n    one\n    two\n", StringComparison.Ordinal) && text.EndsWith("\n    ```\n\n" + notice, StringComparison.Ordinal);
        }

        Assert.True(seen);
    }

    // Applies the closing rule of CommonMark to the output and returns the text of the lines that are not code.
    internal static string OutsideFences(string markdown)
    {
        var outside = new StringBuilder();
        char fence = '\0';
        int length = 0;
        foreach (string line in markdown.Split('\n'))
        {
            string trimmed = line.TrimStart(' ');
            int indent = line.Length - trimmed.Length;
            if (fence == '\0')
            {
                if (indent <= 3 && trimmed.Length >= 3 && (trimmed[0] is '`' or '~'))
                {
                    char c = trimmed[0];
                    int run = trimmed.TakeWhile(x => x == c).Count();
                    if (run >= 3 && !(c == '`' && trimmed[run..].Contains('`', StringComparison.Ordinal)))
                    {
                        fence = c;
                        length = run;
                        continue;
                    }
                }

                outside.Append(line).Append('\n');
            }
            else if (indent <= 3 && trimmed.Length >= length && trimmed.All(x => x == fence))
            {
                fence = '\0';
            }
            else if (indent <= 3 && trimmed.TrimEnd(' ', '\t').Length >= length && trimmed.TrimEnd(' ', '\t').All(x => x == fence))
            {
                fence = '\0';
            }
        }

        return outside.ToString();
    }

    // The output before the notice is a prefix of the whole output, except for the closing line that the cut adds.
    private static void AssertPrefixOfFullExceptTheClosingLine(string content, string full)
    {
        if (full.StartsWith(content, StringComparison.Ordinal))
        {
            return;
        }

        int lastLine = content.LastIndexOf('\n');
        Assert.True(lastLine >= 0 && full.StartsWith(content[..(lastLine + 1)], StringComparison.Ordinal), "the output is a prefix of the whole output and a closing line");
        Assert.Matches("^ *(`{3,}|~{3})$", content[(lastLine + 1)..]);
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsAStreamedBlockWithItsFenceClosed()
    {
        string body = PT("start") + C("first") + C("```") + Lines(12) + C("~~~~") + Lines(3) + PT("end");
        byte[] docx = Docx(body, s_styles);
        var limits = new DocxLimits { ParagraphBufferBytes = 64 };
        string full = Encoding.UTF8.GetString(TruncationTests.Run(docx, long.MaxValue, limits).Bytes);

        for (long limit = 0; limit <= Encoding.UTF8.GetByteCount(full) + 80; limit++)
        {
            (byte[] bytes, DocSight.DocxMarkdownResult result) = TruncationTests.Run(docx, limit, limits);
            string text = Encoding.UTF8.GetString(bytes);
            Assert.True(bytes.Length <= limit, $"limit {limit}");
            if (!result.IsTruncated)
            {
                Assert.Equal(full, text);
                continue;
            }

            string notice = TruncationTests.Notice(limit);
            if (!text.EndsWith(notice, StringComparison.Ordinal))
            {
                continue;
            }

            if (text.Length == notice.Length)
            {
                continue;
            }

            // Everything before the notice is valid: no fence is open, so what the notice holds is outside code.
            Assert.EndsWith("\n\n", text[..^notice.Length], StringComparison.Ordinal);
            AssertPrefixOfFullExceptTheClosingLine(text[..^(notice.Length + 2)], full);
            string outside = OutsideFences(text);
            Assert.Contains("> **[DocSight: output truncated", outside, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsAStreamedBlockInANoteWithItsFenceClosedInsideTheDefinition()
    {
        string noteBody = C("first") + C("```") + Lines(12) + C("~~~~") + Lines(3) + PT("tail");
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)) + PT("body"), Footnotes(Note("1", noteBody)), styles: s_styles);
        var limits = new DocxLimits { ParagraphBufferBytes = 64 };
        string full = Encoding.UTF8.GetString(TruncationTests.Run(docx, long.MaxValue, limits).Bytes);
        int cutsInCode = 0;

        for (long limit = 0; limit <= Encoding.UTF8.GetByteCount(full) + 80; limit++)
        {
            (byte[] bytes, DocSight.DocxMarkdownResult result) = TruncationTests.Run(docx, limit, limits);
            string text = Encoding.UTF8.GetString(bytes);
            Assert.True(bytes.Length <= limit, $"limit {limit}");
            if (!result.IsTruncated)
            {
                continue;
            }

            string notice = TruncationTests.Notice(limit);
            if (!text.EndsWith(notice, StringComparison.Ordinal))
            {
                continue;
            }

            string before = text[..^notice.Length];
            if (before.Length == 0)
            {
                continue;
            }

            Assert.EndsWith("\n\n", before, StringComparison.Ordinal);
            if (before.Contains("[^1]: ```", StringComparison.Ordinal) && !before.TrimEnd('\n').EndsWith("tail", StringComparison.Ordinal))
            {
                // A cut inside the code of the definition: the fence is closed with the indent of the definition.
                string[] lines = before.TrimEnd('\n').Split('\n');
                Assert.Matches("^    (`{3,}|~{3})$", lines[^1]);
                cutsInCode++;
            }

            // The notice is at column 0, so it is outside the definition and outside code.
            Assert.EndsWith("\n\n" + notice, text, StringComparison.Ordinal);
        }

        Assert.True(cutsInCode > 5, "cuts inside the code of the definition");
    }
}
