using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.NumberingXml;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Display equations (MD-MTH-02) and the limits of MD-MTH-06 for them. Inline equations are in InlineMathTests.
public sealed class DisplayMathTests
{
    private const string DeletedMark = "<w:rPr><w:del w:id=\"1\" w:author=\"a\" w:date=\"2026-01-01T00:00:00Z\"/></w:rPr>";

    private static readonly string s_styles = StyleXml.StylesPart(
        StyleXml.Style("Heading1", name: "heading 1") + StyleXml.Style("Code", name: "Source Code") + StyleXml.Style("Quote", name: "Quote"));

    private static readonly string s_bullets = Part(Abstract(0, Levels("bullet")) + Num(1, 0));

    private static string MR(string text) => "<m:r><m:t>" + text + "</m:t></m:r>";

    private static string Eq(string text) => "<m:oMath>" + MR(text) + "</m:oMath>";

    private static string Para(params string[] equations) => "<m:oMathPara>" + string.Concat(equations) + "</m:oMathPara>";

    private static string X => Para(Eq("x"));

    private static string Out(string body, string? numbering = null) => Convert(body, s_styles, numbering: numbering);

    private static string Block(string latex) => "$$\n" + latex + "\n$$\n";

    [Fact]
    public void MD_MTH_02_LatexThatEndsInEscapedDollarsDoesNotCloseTheBlockEarly()
    {
        Assert.Equal(Block("a\\$\\$") + "\nb\n", Out(Para(Eq("a$$")) + PT("b")));
    }

    // ---- At block level (B1) ----

    [Fact]
    public void MD_MTH_02_DisplayEquationBetweenParagraphsIsAMathBlock()
    {
        Assert.Equal("a\n\n" + Block("x") + "\nb\n", Out(PT("a") + X + PT("b")));
    }

    [Fact]
    public void MD_MTH_02_EquationOfTheBodyWithoutAParagraphIsAMathBlockToo()
    {
        Assert.Equal(Block("x"), Out(Eq("x")));
    }

    [Fact]
    public void MD_MTH_02_EachEquationOfAMathParagraphIsABlockAndTheRunBetweenThemIsNotRead()
    {
        Assert.Equal(Block("x") + "\n" + Block("y"), Out(Para(Eq("x"), "<w:r><w:br/><w:t>q</w:t></w:r>", Eq("y"))));
    }

    [Fact]
    public void MD_MTH_02_EquationIsAMathBlockInACellABlockLevelControlATextBoxAndANote()
    {
        Assert.Contains("| $x$ | c |", Out(Table(Tr(Tc(X), Cell("c")))), StringComparison.Ordinal);
        Assert.Equal(Block("x"), Out(Sdt("", X)));
        Assert.Equal("one\n\n" + Block("x") + "\ntwo\n", Out(P(R("one"), Box(X), R("two"))));

        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", X)));
        Assert.Equal("a[^1]\n\n[^1]: $$\n    x\n    $$\n", Convert(docx));
    }

    [Fact]
    public void MD_MTH_02_ParagraphWithADeletedMarkBeforeABlockEquationIsWrittenFirstAndDoesNotMergeIntoIt()
    {
        string markdown = Out(PWith(DeletedMark, R("held ")) + X + PT("next"));

        Assert.Equal("held\n\n" + Block("x") + "\nnext\n", markdown);
    }

    [Fact]
    public void MD_MTH_02_BookmarkParagraphBeforeABlockEquationGivesItsAnchorToTheNextParagraph()
    {
        string markdown = Out(RefTo("bm") + P(BookmarkStart("bm")) + X + PT("next"));

        Assert.Equal(RefToLine("bm") + Block("x") + "\n<a id=\"bm\"></a>next\n", markdown);
    }

    // ---- Inside a paragraph (MD-SPC-01) ----

    [Fact]
    public void MD_MTH_02_DisplayEquationInAParagraphSplitsItsTextIntoBlocks()
    {
        Assert.Equal(Block("x"), Out(P(X)));
        Assert.Equal("a\n\n" + Block("x") + "\nb\n", Out(P(R("a "), X, R(" b"))));
        Assert.Equal("a\n\n" + Block("x") + "\n" + Block("y") + "\nb\n", Out(P(R("a"), X, Para(Eq("y")), R("b"))));
    }

    [Fact]
    public void MD_MTH_02_HeadingKeepsItsKindForTheFirstBlockOnly()
    {
        Assert.Equal("# T\n\n" + Block("x") + "\nafter\n", Out(PWith("<w:pStyle w:val=\"Heading1\"/>", R("T "), X, R("after"))));
    }

    [Fact]
    public void MD_MTH_02_ListItemIsNotNestedAroundTheEquationAndAnItemWithoutTextWritesNoItem()
    {
        string item = NumPr(1, 0);

        Assert.Equal("- t\n\n" + Block("x") + "\n- u\n", Out(PWith(item, R("t "), X) + PWith(item, R("u")), s_bullets));
        Assert.Equal(Block("x") + "\n- u\n", Out(PWith(item, X) + PWith(item, R("u")), s_bullets));
    }

    [Fact]
    public void MD_MTH_02_EquationInAQuoteParagraphIsAPlainMathBlock()
    {
        Assert.Equal("> q\n\n" + Block("x"), Out(PWith(QuoteTests.UseQuote, R("q "), X)));
    }

    [Fact]
    public void MD_TBL_02_LabelThatIsADisplayEquationHasNoPlainTextSoTheRowIsNotPromoted()
    {
        string markdown = Out(Table(Tr(Cell("Item"), Tc(X)), Row("a", "1"), Row("b", "2")));

        Assert.StartsWith("|  |  |\n| --- | --- |\n| Item | $x$ |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_MTH_02_EquationInAnAnchorParagraphOfACellOrANoteIsABlockOfThatContainer()
    {
        Assert.Contains("| a<br>$x$ | c |", Out(Table(Tr(Tc(P(R("a "), X)), Cell("c")))), StringComparison.Ordinal);

        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(R("n "), X))));
        Assert.Equal("a[^1]\n\n[^1]: n\n\n    $$\n    x\n    $$\n", Convert(docx));
    }

    [Fact]
    public void MD_MTH_02_EquationInAnUnwrappedLayoutTableIsAMathBlockAndIsReportedAgainstTheCellSpan()
    {
        (string markdown, string[] sidecar) = ConvertWithStats(Table(Tr(Tc(PT("a") + X))));

        Assert.Equal("a\n\n" + Block("x"), markdown);
        Assert.Contains(sidecar, static l => l.Contains("\"feature\":\"math_display\"", StringComparison.Ordinal) && l.Contains("\"delta\":1", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_MTH_02_EquationInACodeParagraphIsItsLatexAsText()
    {
        Assert.Equal("```\na x_{1}\n```\n", Out(PWith("<w:pStyle w:val=\"Code\"/>", R("a "), Para("<m:oMath><m:sSub><m:e>" + MR("x") + "</m:e><m:sub>" + MR("1") + "</m:sub></m:sSub></m:oMath>"))));
    }

    // ---- Shown (S7) ----

    [Fact]
    public void MD_MTH_02_DisplayEquationWritesNothingAndSplitsNothingWhereTextIsNotShown()
    {
        Assert.Equal("a7b\n", Out(P(R("a"), FldBegin, FldInstr("PAGE"), X, FldSeparate, R("7"), FldEnd, R("b"))));
        Assert.Equal("[x]\n", Out(P(Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", X + R("☒")))));
        Assert.Equal("a\n", Out(P(R("a"), HiddenBox(X))));
        Assert.Equal("a\n", Out(P(R("a"), HiddenBox(P(X)))));
        Assert.DoesNotContain("$", Out(Table(Row("a", "b"), TrWith(DeletedRow, Tc(X), Cell("c")))), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_MTH_02_HiddenTextBeforeABlockEquationDoesNotHideIt()
    {
        Assert.Equal(Block("x"), Out(P(R("h", "<w:vanish/>")) + X));
    }

    // ---- Content of the equation ----

    [Fact]
    public void MD_MTH_02_MathParagraphWithoutAMathChildWritesNothingAndANestedEquationIsTransparent()
    {
        Assert.Equal("ab\n", Out(P(R("a"), "<m:oMathPara><w:r><w:t>q</w:t></w:r></m:oMathPara>", R("b"))));
        Assert.Equal(Block("ab"), Out(Para("<m:oMath>" + MR("a") + Eq("b") + "</m:oMath>")));
    }

    [Fact]
    public void MD_MTH_02_LatexOfAMathBlockIsNotEscapedAsMarkdownExceptForDollarSigns()
    {
        Assert.Equal(Block("a*b"), Out(Para(Eq("a*b"))));
        Assert.Equal(Block("x_{1}"), Out(Para("<m:oMath><m:sSub><m:e>" + MR("x") + "</m:e><m:sub>" + MR("1") + "</m:sub></m:sSub></m:oMath>")));
        Assert.Equal(Block("-"), Out(Para(Eq("-"))));
        Assert.Equal(Block("a\\$b"), Out(Para(Eq("a$b"))));
    }

    // ---- Limits (MD-MTH-06) ----

    [Fact]
    public void MD_MTH_06_OversizedDisplayEquationInAParagraphIsTextOfThatParagraph()
    {
        string big = new('a', 20_000);

        string markdown = Out(P(R("before "), Para(Eq(big)), R(" after")));

        Assert.Equal("before " + big + " after\n", markdown);
    }

    [Fact]
    public void MD_MTH_06_OversizedDisplayEquationAtBlockLevelIsAParagraphOfItsOwnAfterAHeldParagraph()
    {
        string big = new('a', 20_000);

        string markdown = Out(PWith(DeletedMark, R("held ")) + Para(Eq(big)) + PT("next"));

        Assert.Equal("held\n\n" + big + "\n\nnext\n", markdown);
    }

    [Fact]
    public void MD_MTH_06_DisplayEquationPastTheDepthLimitIsWrittenAsItsText()
    {
        string deep = "<m:oMath>" + MR("a") + string.Concat(Enumerable.Repeat("<m:e>", 70)) + MR("b") + string.Concat(Enumerable.Repeat("</m:e>", 70)) + MR("c") + "</m:oMath>";

        Assert.Equal("abc\n", Out(Para(deep)));
    }

    // ---- Sidecar, ordinals and the output limit ----

    [Fact]
    public void MD_MTH_02_WrittenDisplayEquationIsCountedAndReportedAsADisplayLine()
    {
        (_, string[] sidecar) = ConvertWithStats(PT("a") + X);

        Assert.Contains(sidecar, static l => l.Contains("\"math_display\":1", StringComparison.Ordinal) && l.Contains("\"math_inline\":0", StringComparison.Ordinal));
        Assert.Contains(sidecar, static l => l.Contains("\"kind\":\"math\"", StringComparison.Ordinal) && l.Contains("\"display\":true", StringComparison.Ordinal) && l.Contains("\"latex\":\"x\"", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_MTH_02_DroppedDisplayEquationIsReportedAgainstTheCountThatAnydocWrites()
    {
        (_, string[] sidecar) = ConvertWithStats(P(R("a"), HiddenBox(X)));

        Assert.Contains(sidecar, static l => l.Contains("\"feature\":\"math_display\"", StringComparison.Ordinal) && l.Contains("\"delta\":-1", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_MTH_03_DisplayEquationWithOnlyHiddenRunsWritesNothingAndIsReportedAgainstAnydoc()
    {
        string hidden = Para("<m:oMath><m:r><w:rPr><w:vanish/></w:rPr><m:t>h</m:t></m:r></m:oMath>");

        (string markdown, string[] sidecar) = ConvertWithStats(PT("a") + hidden);

        Assert.Equal("a\n", markdown);
        Assert.Contains(sidecar, static l => l.Contains("\"kind\":\"math\"", StringComparison.Ordinal) && l.Contains("\"case\":\"hidden-run\"", StringComparison.Ordinal));
        Assert.Contains(sidecar, static l => l.Contains("\"feature\":\"math_display\"", StringComparison.Ordinal) && l.Contains("\"delta\":-1", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_ORD_02_MathBlockIsOneBlockWithItsOwnKind()
    {
        var log = new BlockLog();
        using var stream = new MemoryStream(Docx(PT("a") + X + P(R("b "), X, R(" c")), s_styles));
        DocxMarkdown.Convert(stream, new System.Buffers.ArrayBufferWriter<byte>(), Options(observer: log));

        Assert.Equal(
            [BlockKind.Paragraph, BlockKind.Math, BlockKind.Paragraph, BlockKind.Math, BlockKind.Paragraph],
            log.Blocks.Select(static b => b.Kind));
        Assert.Equal([0, 1, 2, 3, 4], log.Blocks.Select(static b => b.Ordinal));
    }

    [Fact]
    public void MD_LIM_01_OutputLimitNeverCutsAMathBlockInTwo()
    {
        byte[] docx = Docx(PT(new string('a', 60)) + X + PT(new string('b', 60)), s_styles);
        bool cutAfterMath = false;

        for (long limit = 100; limit < 250; limit++)
        {
            string markdown = Md.Convert(docx, Options(maxOutputBytes: limit));

            Assert.True(markdown.Split('\n').Count(static l => string.Equals(l, "$$", StringComparison.Ordinal)) % 2 == 0, markdown);
            cutAfterMath |= markdown.Contains("$$\nx\n$$\n", StringComparison.Ordinal) && !markdown.Contains("bbb", StringComparison.Ordinal);
        }

        Assert.True(cutAfterMath);
    }

    [Fact]
    public void MD_MTH_02_MathBlockIsTheSameAtEveryReadSize()
    {
        string body = PT("a") + X + P(R("b "), X);

        string whole = Out(body);

        foreach (int size in new[] { 1, 16, 64, 257 })
        {
            Assert.Equal(whole, StoryHarness.Output(body, limits: DocxLimits.Default with { LexerReadSize = size }));
        }
    }
}
