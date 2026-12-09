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

    private static string Sub => Para("<m:oMath><m:sSub><m:e>" + MR("x") + "</m:e><m:sub>" + MR("1") + "</m:sub></m:sSub></m:oMath>");

    // The body and the Markdown.
    public static TheoryData<string, string> BlockCases => new()
    {
        // LaTeX that ends in escaped dollars does not close the block early.
        { Para(Eq("a$$")) + PT("b"), Block("a\\$\\$") + "\nb\n" },
        // At block level (B1): a display equation between paragraphs is a math block.
        { PT("a") + X + PT("b"), "a\n\n" + Block("x") + "\nb\n" },
        // An equation of the body without a paragraph is a math block too.
        { Eq("x"), Block("x") },
        // Each equation of a math paragraph is a block, and the run between them is not read.
        { Para(Eq("x"), "<w:r><w:br/><w:t>q</w:t></w:r>", Eq("y")), Block("x") + "\n" + Block("y") },
        // An equation is a math block in a block-level control and in a text box.
        { Sdt("", X), Block("x") },
        { P(R("one"), Box(X), R("two")), "one\n\n" + Block("x") + "\ntwo\n" },
        // A paragraph with a deleted mark before a block equation is written first and does not merge into it.
        { PWith(DeletedMark, R("held ")) + X + PT("next"), "held\n\n" + Block("x") + "\nnext\n" },
        // A bookmark paragraph before a block equation gives its anchor to the next paragraph.
        { RefTo("bm") + P(BookmarkStart("bm")) + X + PT("next"), RefToLine("bm") + Block("x") + "\n<a id=\"bm\"></a>next\n" },
        // Inside a paragraph (MD-SPC-01): a display equation splits the text of its paragraph into blocks.
        { P(X), Block("x") },
        { P(R("a "), X, R(" b")), "a\n\n" + Block("x") + "\nb\n" },
        { P(R("a"), X, Para(Eq("y")), R("b")), "a\n\n" + Block("x") + "\n" + Block("y") + "\nb\n" },
        // A heading keeps its kind for the first block only.
        { PWith("<w:pStyle w:val=\"Heading1\"/>", R("T "), X, R("after")), "# T\n\n" + Block("x") + "\nafter\n" },
        // An equation in a quote paragraph is a plain math block.
        { PWith(QuoteTests.UseQuote, R("q "), X), "> q\n\n" + Block("x") },
        // An equation in a code paragraph is its LaTeX as text.
        { PWith("<w:pStyle w:val=\"Code\"/>", R("a "), Sub), "```\na x_{1}\n```\n" },
        // Shown (S7): a display equation writes nothing and splits nothing where text is not shown.
        { P(R("a"), FldBegin, FldInstr("PAGE"), X, FldSeparate, R("7"), FldEnd, R("b")), "a7b\n" },
        { P(Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", X + R("☒"))), "[x]\n" },
        { P(R("a"), HiddenBox(X)), "a\n" },
        { P(R("a"), HiddenBox(P(X))), "a\n" },
        // Hidden text before a block equation does not hide it.
        { P(R("h", "<w:vanish/>")) + X, Block("x") },
        // A math paragraph without a math child writes nothing, and a nested equation is transparent.
        { P(R("a"), "<m:oMathPara><w:r><w:t>q</w:t></w:r></m:oMathPara>", R("b")), "ab\n" },
        { Para("<m:oMath>" + MR("a") + Eq("b") + "</m:oMath>"), Block("ab") },
        // The LaTeX of a math block is not escaped as Markdown, except for dollar signs.
        { Para(Eq("a*b")), Block("a*b") },
        { Sub, Block("x_{1}") },
        { Para(Eq("-")), Block("-") },
        { Para(Eq("a$b")), Block("a\\$b") },
    };

    [Theory]
    [MemberData(nameof(BlockCases))]
    public void MD_MTH_02_DisplayEquationIsAMathBlockOfItsOwn(string body, string expected)
    {
        Assert.Equal(expected, Out(body));
    }

    [Fact]
    public void MD_MTH_02_EquationIsAMathBlockInACellAndANote()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", X)));

        Assert.Contains("| $x$ | c |", Out(Table(Tr(Tc(X), Cell("c")))), StringComparison.Ordinal);
        Assert.Equal("a[^1]\n\n[^1]: $$\n    x\n    $$\n", Convert(docx));
    }

    [Fact]
    public void MD_MTH_02_DisplayEquationInADeletedRowIsDropped()
    {
        Assert.DoesNotContain("$", Out(Table(Row("a", "b"), TrWith(DeletedRow, Tc(X), Cell("c")))), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_MTH_02_ListItemIsNotNestedAroundTheEquationAndAnItemWithoutTextWritesNoItem()
    {
        string item = NumPr(1, 0);

        Assert.Equal("- t\n\n" + Block("x") + "\n- u\n", Out(PWith(item, R("t "), X) + PWith(item, R("u")), s_bullets));
        Assert.Equal(Block("x") + "\n- u\n", Out(PWith(item, X) + PWith(item, R("u")), s_bullets));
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

    // ---- Limits (MD-MTH-06) ----

    // The body and the Markdown. An equation of 20,000 characters is over the size limit.
    public static TheoryData<string, string> LimitCases => new()
    {
        // An oversized display equation in a paragraph is text of that paragraph.
        { P(R("before "), Para(Eq(new string('a', 20_000))), R(" after")), "before " + new string('a', 20_000) + " after\n" },
        // An oversized display equation at block level is a paragraph of its own after a held paragraph.
        { PWith(DeletedMark, R("held ")) + Para(Eq(new string('a', 20_000))) + PT("next"), "held\n\n" + new string('a', 20_000) + "\n\nnext\n" },
        // A display equation past the depth limit is written as its text.
        { Para("<m:oMath>" + MR("a") + string.Concat(Enumerable.Repeat("<m:e>", 70)) + MR("b") + string.Concat(Enumerable.Repeat("</m:e>", 70)) + MR("c") + "</m:oMath>"), "abc\n" },
    };

    [Theory]
    [MemberData(nameof(LimitCases))]
    public void MD_MTH_06_DisplayEquationOverALimitIsWrittenAsItsText(string body, string expected)
    {
        Assert.Equal(expected, Out(body));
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
