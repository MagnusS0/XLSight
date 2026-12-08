using System.Text;
using DocSight.Internal.Markdown;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.NumberingXml;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Inline equations and the rules for a literal `$` next to them (MD-MTH-01, MD-MTH-03 to MD-MTH-06, MD-ESC-03, MD-ESC-08). Display equations are in DisplayMathTests.
public sealed class InlineMathTests
{
    private static readonly string s_styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1") + StyleXml.Style("Code", name: "Source Code"));

    private static readonly string s_bullets = Part(Abstract(0, Levels("bullet")) + Num(1, 0));

    private static string Eq(string inner) => "<m:oMath>" + inner + "</m:oMath>";

    private static string MR(string text) => "<m:r><m:t>" + text + "</m:t></m:r>";

    private static string X => Eq(MR("x"));

    private static string Sub => Eq("<m:sSub><m:e>" + MR("x") + "</m:e><m:sub>" + MR("1") + "</m:sub></m:sSub>");

    private static string Out(string body, string? numbering = null) => Convert(body, s_styles, numbering: numbering);

    // ---- Where an equation is read (MD-MTH-01) ----

    [Fact]
    public void MD_MTH_01_InlineEquationIsALatexSpanAtItsPosition()
    {
        Assert.Equal("a $x$ b\n", Out(P(R("a "), X, R(" b"))));
        Assert.Equal("$x_{1}$\n", Out(P(Sub)));
    }

    [Fact]
    public void MD_MTH_01_EquationInsideARunIsNotRead()
    {
        Assert.Equal("ab\n", Out(P(R("a"), "<w:r>" + X + "</w:r>", R("b"))));
    }

    [Fact]
    public void MD_MTH_01_EmptyEquationWritesNothing()
    {
        Assert.Equal("a b\n", Out(P(R("a "), Eq(""), Eq("<m:r><m:t> </m:t></m:r>"), R("b"))));
    }

    [Fact]
    public void MD_MTH_01_EquationIsReadInLinksFieldResultsControlsAndInsertions()
    {
        string links = HyperlinkRelationships(("rId1", "http://e/"));
        Assert.Equal("[see $x$](http://e/)\n", Convert(Docx(P(Link("rId1", R("see "), X)), relationships: links)));
        Assert.Equal("$x$\n", Out(P(Field("PAGE", X))));
        Assert.Equal("$x$ $x$\n", Out(P(Sdt("", X), R(" "), "<w:ins w:id=\"1\" w:author=\"a\">" + X + "</w:ins>")));
    }

    [Fact]
    public void MD_MTH_01_EquationInAHeadingAListItemACellAndATextBoxKeepsItsContext()
    {
        Assert.Equal("# a $x$\n", Out(PWith("<w:pStyle w:val=\"Heading1\"/>", R("a "), X)));
        Assert.Equal("- $x$\n", Out(PWith(NumPr(1, 0), X), s_bullets));
        Assert.Equal("one\n\n$x$\n\ntwo\n", Out(P(R("one"), Box(P(X)), R("two"))));
    }

    [Fact]
    public void MD_MTH_01_EquationInANoteDefinitionIsWritten()
    {
        string notes = Footnotes(Note("1", P(R("n "), X)));
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), notes);

        Assert.Equal("a[^1]\n\n[^1]: n $x$\n", Convert(docx));
    }

    [Fact]
    public void MD_MTH_01_EquationInACodeParagraphIsItsLatexAsText()
    {
        Assert.Equal("```\na x_{1}\n```\n", Out(PWith("<w:pStyle w:val=\"Code\"/>", R("a "), Sub)));
    }

    [Fact]
    public void MD_MTH_01_AHiddenRunBeforeTheEquationDoesNotHideIt()
    {
        Assert.Equal("$x$\n", Out(P(R("h", "<w:vanish/>"), X)));
    }

    // ---- Shown (D8) ----

    [Fact]
    public void MD_MTH_01_EquationIsDroppedWhereTextIsNotShown()
    {
        Assert.Equal("a\n", Out(P(R("a"), HiddenBox(P(X)))));
        Assert.Equal("7\n", Out(P(FldBegin, FldInstr("PAGE"), X, FldSeparate, R("7"), FldEnd)));
        Assert.Equal("[x]\n", Out(P(Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", X + R("☒")))));
        Assert.DoesNotContain("$", Out(Table(Row("a", "b"), TrWith(DeletedRow, Tc(P(X)), Cell("c")))), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_MTH_01_DroppedEquationIsReportedAsALineAndACountThatAnydocWrites()
    {
        (_, string[] sidecar) = ConvertWithStats(P(R("a"), HiddenBox(P(X))));

        Assert.Contains(sidecar, static l => l.Contains("\"kind\":\"math\"", StringComparison.Ordinal) && l.Contains("\"case\":\"dropped\"", StringComparison.Ordinal));
        Assert.Contains(sidecar, static l => l.Contains("\"feature\":\"math_inline\"", StringComparison.Ordinal) && l.Contains("\"delta\":-1", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_MTH_03_RunWithVanishInsideAShownEquationIsLeftOut()
    {
        string hidden = "<m:r><w:rPr><w:vanish/></w:rPr><m:t>h</m:t></m:r>";
        (string markdown, string[] sidecar) = ConvertWithStats(P(Eq(MR("a") + hidden + MR("b"))));

        Assert.Equal("$ab$\n", markdown);
        Assert.Contains(sidecar, static l => l.Contains("\"case\":\"hidden-run\"", StringComparison.Ordinal) && l.Contains("\"latex\":\"ab\"", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_MTH_01_DigitBeforeOrAfterAnEquationIsSeparatedByASpace()
    {
        Assert.Equal("537 $x$ 15.5 nm\n", Out(P(R("537"), X, R("15.5 nm"))));
        Assert.Equal("a1 $x$b$x$ 2\n", Out(P(R("a1"), X, R("b"), X, R("2"))));
        Assert.Equal("$x$ 7 $x$\n", Out(P(X, R("7"), X)));
    }

    [Fact]
    public void MD_MTH_04_DollarInTheLatexIsEscapedAndAPipeInACellIsEscaped()
    {
        Assert.Equal("$a\\$b$\n", Out(P(Eq(MR("a$b")))));
        Assert.Contains("| $a\\|b$ | c |", Out(Table(Tr(Tc(P(Eq(MR("a|b")))), Cell("c")))), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_MTH_05_BookmarkInsideAnEquationGetsNoAnchor()
    {
        Assert.Equal("$x$\n", Out(P(Eq("<m:r><m:t>x</m:t></m:r><w:bookmarkStart w:id=\"1\" w:name=\"bm\"/>"))));
    }

    // ---- Limits (MD-MTH-06) ----

    [Fact]
    public void MD_MTH_06_EquationPastTheDepthLimitIsWrittenAsItsText()
    {
        string deep = Eq(MR("a") + string.Concat(Enumerable.Repeat("<m:e>", 70)) + MR("b") + string.Concat(Enumerable.Repeat("</m:e>", 70)) + MR("c"));

        string markdown = Out(P(R("before "), deep, R(" after")));

        Assert.StartsWith("before ", markdown, StringComparison.Ordinal);
        Assert.EndsWith(" after\n", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("$", markdown, StringComparison.Ordinal);
        Assert.True(markdown.IndexOf('a', 7) < markdown.IndexOf('b', 7) && markdown.IndexOf('b', 7) < markdown.IndexOf('c', 7));
    }

    // ---- Paragraph buffer ----

    [Fact]
    public void MD_MTH_01_EquationsAtThePieceBoundaryOfALongParagraphAreWrittenWhole()
    {
        string runs = string.Concat(Enumerable.Range(0, 400).Select(static i => R("word" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " ") + X));
        string body = P(runs);

        string whole = Convert(Docx(body));
        string pieces = StoryHarness.Output(body, limits: DocxLimits.Default with { ParagraphBufferBytes = 512 });

        Assert.Equal(400, whole.Split("$x$").Length - 1);
        Assert.Equal(whole, pieces);
    }

    [Theory]
    [InlineData(512)]
    [InlineData(777)]
    [InlineData(1024)]
    public void MD_MTH_01_DigitBeforeAnEquationAtThePieceBoundaryIsSeparatedFromItByASpace(int bufferBytes)
    {
        string runs = string.Concat(Enumerable.Range(0, 400).Select(static i => R("w" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " a1") + X));
        string body = P(runs);

        string whole = Convert(Docx(body));
        string pieces = StoryHarness.Output(body, limits: DocxLimits.Default with { ParagraphBufferBytes = bufferBytes });

        Assert.Equal(400, whole.Split("a1 $x$").Length - 1);
        Assert.DoesNotContain("1$x$", pieces, StringComparison.Ordinal);
        Assert.Equal(whole, pieces);
    }

    [Theory]
    [InlineData(512)]
    [InlineData(1024)]
    public void MD_MTH_01_DigitAfterAnEquationAtThePieceBoundaryIsSeparatedFromItByASpace(int bufferBytes)
    {
        string runs = string.Concat(Enumerable.Range(0, 400).Select(static i => X + R("1b w" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " ")));
        string body = P(runs);

        string whole = Convert(Docx(body));
        string pieces = StoryHarness.Output(body, limits: DocxLimits.Default with { ParagraphBufferBytes = bufferBytes });

        Assert.Equal(400, whole.Split("$x$ 1b").Length - 1);
        Assert.Equal(whole, pieces);
    }

    [Fact]
    public void MD_MTH_01_MathItemKeepsItsLatexInTheAuxiliaryAreaAndCountsAsContent()
    {
        using var buffer = new InlineBuffer(256);
        buffer.AppendLinkStart("https://e.com/long/destination"u8, InlineFlags.None);
        buffer.AppendText("text"u8, RunToggles.None, out _);
        buffer.AppendLinkEnd();

        Assert.True(buffer.AppendMath("x^{2}"u8));
        buffer.RemovePrefix(3);

        InlineItem item = buffer.Items[0];
        Assert.Equal(InlineKind.Math, item.Kind);
        Assert.Equal("x^{2}", Encoding.UTF8.GetString(buffer.Aux.Slice(item.AuxStart, item.AuxLength)));
        Assert.True(buffer.HasVisibleContent());
    }

    [Fact]
    public void MD_MTH_01_MathItemIsRefusedWhenTheAuxiliaryAreaIsFull()
    {
        using var buffer = new InlineBuffer(256);
        byte[] big = new byte[8192];
        Array.Fill(big, (byte)'a');

        Assert.True(buffer.AppendMath(big));
        Assert.True(buffer.AppendMath(big));
        Assert.False(buffer.AppendMath(big));
    }

    // ---- Literal `$` next to math (MD-ESC-03, MD-ESC-08) ----

    [Fact]
    public void MD_ESC_03_DollarBeforeALinkIsEscapedWhenALaterEquationCanClose()
    {
        string links = HyperlinkRelationships(("rId1", "http://e/"));

        Assert.Equal("\\$a [l](http://e/) $x$\n", Convert(Docx(P(R("$a "), Link("rId1", R("l")), R(" "), X), relationships: links)));
    }

    [Fact]
    public void MD_ESC_03_LiteralDollarDirectlyBeforeOrAfterAnEquationIsEscaped()
    {
        Assert.Equal("US\\$$x$\\$5\n", Out(P(R("US$"), X, R("$5"))));
        Assert.Equal("$x$\\$ done\n", Out(P(X, R("$ done"))));
    }

    [Fact]
    public void MD_ESC_03_EquationAfterAnOpenDollarInACellIsWrittenAsPlainText()
    {
        string markdown = Out(Table(Tr(Tc(PT("$5") + P(Eq(MR("a_b")))), Cell("c"))));

        Assert.Contains("| $5<br>a\\\\\\_b | c |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_ESC_03_DollarsAroundACodeSpanInACellCannotFormMath()
    {
        string markdown = Out(Table(Tr(Tc(PT("$a") + PWith("<w:pStyle w:val=\"Code\"/>", R("c")) + PT("b$")), Cell("d"))));

        Assert.Contains("| $a<br>`c`<br>b\\$ | d |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_ESC_08_TwoDollarsAtTheStartOfALineAreEscaped()
    {
        Assert.Equal("\\$\\$\n\n$x$\n", Out(PT("$$") + P(X)));
        Assert.Equal("a\\\n\\$\\$ b\n", Out(P(R("a"), "<w:r><w:br/></w:r>", R("$$ b"))));
        Assert.Equal("a $$ b\n", Out(PT("a $$ b")));
    }

    [Fact]
    public void MD_INL_10_StarAndUnderscoreInTheLatexDoNotChangeTheEmphasisNextToIt()
    {
        (string markdown, string[] sidecar) = ConvertWithStats(P(R("b", "<w:b/>"), Sub, R("i", "<w:i/>")));

        Assert.Equal("**b**$x_{1}$*i*\n", markdown);
        Assert.Contains(sidecar, static l => l.Contains("\"emphasis_dropped\":0", StringComparison.Ordinal) && l.Contains("\"math_inline\":1", StringComparison.Ordinal));
    }

    // ---- The notes probe (N4) ----

    [Fact]
    public void MD_MTH_01_LimitErrorInTheMiddleOfAnEquationInANoteLeavesNoStateForTheBody()
    {
        string deep = string.Concat(Enumerable.Repeat("<w:customXml>", 300)) + string.Concat(Enumerable.Repeat("</w:customXml>", 300));
        string notes = Footnotes(TextNote(1, "one"), Note("2", "<w:p><m:oMath><m:r><m:t>q</m:t></m:r>" + deep + "</m:oMath></w:p>"));
        byte[] docx = DocxWithNotes(P(R("a "), X, R(" b"), FootnoteRef(1)), notes);

        using var stream = new MemoryStream(docx);
        var output = new System.Buffers.ArrayBufferWriter<byte>();
        DocSightException error = Assert.Throws<DocSightException>(() => DocxMarkdown.Convert(stream, output, new DocxMarkdownOptions()));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
        Assert.StartsWith("a $x$ b[^1]\n\n[^1]: one\n", Encoding.UTF8.GetString(output.WrittenSpan), StringComparison.Ordinal);
    }
}
