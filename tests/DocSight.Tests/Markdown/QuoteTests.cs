using System.Text;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.Markdown.TruncationTests;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Block quotes (MD-BLK-11): the style name through the basedOn chain, one flush unit for each paragraph, the ">" separator line,
// and the paragraphs of another kind that end the quote.
public sealed class QuoteTests
{
    internal const string UseQuote = "<w:pStyle w:val=\"Quote\"/>";
    internal const string UseHeading = "<w:pStyle w:val=\"Heading1\"/>";
    private const string Deleted = "<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>";

    internal static readonly string s_styles = StyleXml.StylesPart(
        StyleXml.Style("Quote", name: "Quote")
        + StyleXml.Style("IntenseQuote", name: "Intense Quote")
        + StyleXml.Style("BlockText", name: "Block Text")
        + StyleXml.Style("Quotations", name: "Quotations")
        + StyleXml.Style("MyQuote", name: "My quote", basedOn: "Quote")
        + StyleXml.Style("Heading1", name: "heading 1")
        + StyleXml.Style("QuoteHeading", name: "Quote heading", basedOn: "Quote", paragraphProperties: "<w:outlineLvl w:val=\"1\"/>")
        + StyleXml.Style("QuoteItem", name: "Quote item", basedOn: "Quote", paragraphProperties: NumberingXml.NumPr(1)));

    private static readonly string s_numbering = NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Levels("bullet")) + NumberingXml.Num(1, 0));

    internal static string Q(string text) => PWith(UseQuote, R(text));

    private static string Convert(string body, string? styles = null, string? numbering = null) => Md.Convert(body, styles ?? s_styles, numbering: numbering);

    [Fact]
    public void MD_BLK_11_OneQuoteParagraphIsOneBlockWithAPrefix()
    {
        Assert.Equal("> A\n", Convert(Q("A")));
    }

    [Theory]
    [InlineData("Quote")]
    [InlineData("IntenseQuote")]
    [InlineData("BlockText")]
    [InlineData("Quotations")]
    [InlineData("MyQuote")]
    public void MD_BLK_11_TheFourNamesAndAStyleBasedOnOneGiveAQuote(string styleId)
    {
        Assert.Equal("> A\n", Convert(PWith($"<w:pStyle w:val=\"{styleId}\"/>", R("A"))));
    }

    [Fact]
    public void MD_BLK_11_TwoQuoteParagraphsAreOneQuoteWithASeparatorLine()
    {
        Assert.Equal("> A\n>\n> B\n", Convert(Q("A") + Q("B")));
    }

    [Fact]
    public void MD_BLK_11_ABlankLineSeparatesAQuoteFromTheBlocksAroundIt()
    {
        Assert.Equal("before\n\n> A\n>\n> B\n\nafter\n", Convert(PT("before") + Q("A") + Q("B") + PT("after")));
    }

    [Fact]
    public void MD_BLK_11_HardBreakContinuesWithAQuotePrefix()
    {
        string markdown = Convert(P(R("one"), "<w:r><w:br/></w:r>", R("two")) + PWith(UseQuote, R("a"), "<w:r><w:br/></w:r>", R("b")));

        Assert.Equal("one\\\ntwo\n\n> a\\\n> b\n", markdown);
    }

    [Fact]
    public void MD_BLK_11_HardBreakInALaterQuoteParagraphContinuesWithAQuotePrefix()
    {
        Assert.Equal("> A\n>\n> a\\\n> b\n", Convert(Q("A") + PWith(UseQuote, R("a"), "<w:r><w:br/></w:r>", R("b"))));
    }

    [Fact]
    public void MD_BLK_11_BlockSyntaxAfterTheQuotePrefixIsEscaped()
    {
        Assert.Equal("> \\# not a heading\n>\n> 1\\. not a list\n", Convert(Q("# not a heading") + Q("1. not a list")));
    }

    [Fact]
    public void MD_BLK_11_QuoteParagraphWithNoContentKeepsTheQuoteOpen()
    {
        Assert.Equal("> A\n>\n> B\n", Convert(Q("A") + PWith(UseQuote) + PWith(UseQuote, R("  ")) + Q("B")));
    }

    [Fact]
    public void MD_BLK_11_EmptyPlainParagraphEndsTheQuote()
    {
        Assert.Equal("> A\n\n> B\n", Convert(Q("A") + "<w:p/>" + Q("B")));
    }

    [Fact]
    public void MD_BLK_11_PlainParagraphWithOnlySpacesEndsTheQuote()
    {
        Assert.Equal("> A\n\n> B\n", Convert(Q("A") + PT("   ") + Q("B")));
    }

    [Fact]
    public void MD_BLK_11_ParagraphOfAnotherKindEndsTheQuote()
    {
        string body = Q("A") + PT("plain") + Q("B") + PWith(UseHeading, R("Head")) + Q("C");

        Assert.Equal("> A\n\nplain\n\n> B\n\n# Head\n\n> C\n", Convert(body));
    }

    [Fact]
    public void MD_BLK_11_BlockLevelContentControlDoesNotEndTheQuote()
    {
        string body = Q("A") + Sdt(string.Empty, Q("B")) + Q("C");

        Assert.Equal("> A\n>\n> B\n>\n> C\n", Convert(body));
    }

    [Fact]
    public void MD_BLK_11_BlockLevelCustomXmlDoesNotEndTheQuote()
    {
        string body = Q("A") + "<w:customXml w:element=\"c\">" + Q("B") + "</w:customXml>" + Q("C");

        Assert.Equal("> A\n>\n> B\n>\n> C\n", Convert(body));
    }

    [Fact]
    public void MD_BLK_11_ContentControlWithAPlainParagraphEndsTheQuote()
    {
        Assert.Equal("> A\n\nplain\n\n> B\n", Convert(Q("A") + Sdt(string.Empty, PT("plain")) + Q("B")));
    }

    [Fact]
    public void MD_BLK_11_TableEndsTheQuote()
    {
        string markdown = Convert(Q("A") + Table(Row("x", "y"), Row("1", "2")) + Q("B"));

        Assert.StartsWith("> A\n\n|", markdown, StringComparison.Ordinal);
        Assert.EndsWith("|\n\n> B\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_BLK_11_HeadingStyleBeatsTheQuoteName()
    {
        Assert.Equal("## Q\n", Convert(PWith("<w:pStyle w:val=\"QuoteHeading\"/>", R("Q"))));
    }

    [Fact]
    public void MD_BLK_11_DirectOutlineLevelMakesAQuoteParagraphAHeading()
    {
        Assert.Equal("# Q\n", Convert(PWith(UseQuote + "<w:outlineLvl w:val=\"0\"/>", R("Q"))));
    }

    [Fact]
    public void MD_BLK_11_NumberedQuoteParagraphIsAListItem()
    {
        string markdown = Convert(Q("A") + PWith("<w:pStyle w:val=\"QuoteItem\"/>", R("item")) + PWith(UseQuote + NumberingXml.NumPr(1, 0), R("direct")), numbering: s_numbering);

        Assert.Equal("> A\n\n- item\n- direct\n", markdown);
    }

    [Fact]
    public void MD_BLK_11_QuoteAfterAListNeedsABlankLine()
    {
        string markdown = Convert(PWith(NumberingXml.NumPr(1, 0), R("item")) + Q("A"), numbering: s_numbering);

        Assert.Equal("- item\n\n> A\n", markdown);
    }

    [Fact]
    public void MD_BLK_11_QuoteInATableCellIsPlainText()
    {
        string markdown = Convert(Table(Tr(Tc(Q("A") + Q("B")), Cell("x")), Row("c", "d")));

        Assert.DoesNotContain("> ", markdown, StringComparison.Ordinal);
        Assert.Contains("A", markdown, StringComparison.Ordinal);
        Assert.Contains("B", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_BLK_11_QuoteInALayoutTableIsAQuoteOfTheBody()
    {
        string markdown = Convert(Table(Tr(Tc(Q("A") + Q("B")))));

        Assert.Equal("> A\n>\n> B\n", markdown);
    }

    [Fact]
    public void MD_BLK_11_QuoteInATextBoxIsAQuote()
    {
        string markdown = Convert(PT("before") + P(R("lead "), Box(Q("boxed") + Q("more")), R("tail")));

        Assert.Equal("before\n\nlead\n\n> boxed\n>\n> more\n\ntail\n", markdown);
    }

    [Fact]
    public void MD_BLK_11_TextBoxInAQuoteParagraphSplitsTheQuoteAndTheTextAfterItIsAQuoteAgain()
    {
        string markdown = Convert(Q("first") + PWith(UseQuote, R("before "), Box(PT("boxed")), R("after")) + Q("last"));

        Assert.Equal("> first\n>\n> before\n\nboxed\n\n> after\n>\n> last\n", markdown);
    }

    [Fact]
    public void MD_BLK_11_QuoteBeforeAnEmptyTextBoxStaysOneQuote()
    {
        Assert.Equal("> A\n>\n> B\n", Convert(Q("A") + PWith(UseQuote, R("B "), Box("<w:p/>"))));
    }

    [Fact]
    public void MD_BLK_11_QuoteParagraphOfTheBoxDoesNotJoinTheQuoteAroundTheBox()
    {
        string markdown = Convert(PWith(UseQuote, R("anchor "), Box(Q("boxed"))));

        Assert.Equal("> anchor\n\n> boxed\n", markdown);
    }

    [Fact]
    public void MD_BLK_11_QuoteInANoteGetsTheDefinitionPrefix()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", Q("quoted") + Q("more") + PT("tail"))), styles: s_styles);

        Assert.Equal("a[^1]\n\n[^1]: > quoted\n    >\n    > more\n\n    tail\n", Md.Convert(docx));
    }

    [Fact]
    public void MD_BLK_11_QuoteInANoteWithAHardBreakKeepsThePrefixOnEveryLine()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", PWith(UseQuote, R("x"), "<w:r><w:br/></w:r>", R("y")))), styles: s_styles);

        Assert.Equal("a[^1]\n\n[^1]: > x\\\n    > y\n", Md.Convert(docx));
    }

    [Fact]
    public void MD_BLK_11_QuoteOfTheBodyEndsBeforeTheNotes()
    {
        byte[] docx = DocxWithNotes(PWith(UseQuote, R("q"), FootnoteRef(1)), Footnotes(Note("1", Q("n"))), styles: s_styles);

        Assert.Equal("> q[^1]\n\n[^1]: > n\n", Md.Convert(docx));
    }

    [Fact]
    public void MD_BLK_11_QuoteIsOneBlock()
    {
        var log = new BlockLog();

        Md.Convert(Docx(PT("a") + Q("b") + Q("c") + PT("d") + Q("e"), s_styles), Options(observer: log));

        Assert.Equal(
            [(0, BlockKind.Paragraph), (1, BlockKind.Quote), (2, BlockKind.Paragraph), (3, BlockKind.Quote)],
            log.Blocks.Select(static b => (b.Ordinal, b.Kind)));
    }

    [Fact]
    public void MD_BLK_13_DefaultParagraphStyleThatIsAQuoteMakesTheParagraphsQuotes()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", name: "Normal", basedOn: "Quote", isDefault: true) + StyleXml.Style("Quote", name: "Quote"));

        Assert.Equal("> A\n>\n> B\n", Md.Convert(PT("A") + PT("B"), styles));
    }

    [Fact]
    public void MD_BLK_13_QuoteFromTheDefaultStyleIsReportedAsAQuoteThatAnydocDoesNotHave()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", name: "Quote", isDefault: true));

        (string markdown, string[] sidecar) = ConvertWithDeviations(PT("A") + PT("B"), styles);

        Assert.Equal("> A\n>\n> B\n", markdown);
        Assert.Contains(sidecar, static l => l.Contains("\"MD-BLK-13\"", StringComparison.Ordinal) && l.Contains("\"blockquotes\"", StringComparison.Ordinal) && l.Contains("\"delta\":1", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("D", false, 0)]
    [InlineData("DED", true, 0)]
    [InlineData("EDE", true, -1)]
    [InlineData("EE", false, 0)]
    public void MD_BLK_13_QuoteCountOfAnydocIsOneForEachRunOfExplicitQuoteParagraphs(string kinds, bool reported, int delta)
    {
        // The default style is a quote, and so is the style "Quote". anydoc applies only the style that a paragraph names.
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", name: "Quotations", isDefault: true) + StyleXml.Style("Quote", name: "Quote"));
        string body = string.Concat(kinds.Select(static k => k == 'E' ? Q("e") : PT("d")));

        (string markdown, string[] sidecar) = ConvertWithDeviations(body, styles);

        Assert.Single(markdown.Split("\n\n", StringSplitOptions.None));
        string[] entries = [.. sidecar.Where(static l => l.Contains("\"blockquotes\"", StringComparison.Ordinal))];
        if (string.Equals(kinds, "D", StringComparison.Ordinal))
        {
            Assert.Single(entries);
        }
        else if (reported && delta != 0)
        {
            Assert.Contains(entries, l => l.Contains($"\"delta\":{delta}", StringComparison.Ordinal));
        }
        else
        {
            Assert.Empty(entries);
        }
    }

    [Fact]
    public void MD_BLK_13_EmptyDefaultStyleParagraphBetweenExplicitQuotesIsAnEndOfTheQuoteInAnydoc()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", name: "Quotations", isDefault: true) + StyleXml.Style("Quote", name: "Quote"));

        (string markdown, string[] sidecar) = ConvertWithDeviations(Q("a") + "<w:p/>" + Q("b"), styles);

        Assert.Equal("> a\n>\n> b\n", markdown);
        Assert.Contains(sidecar, static l => l.Contains("\"blockquotes\"", StringComparison.Ordinal) && l.Contains("\"delta\":-1", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_SPC_04_MergeChainThatEndsInAQuoteParagraphIsAQuote()
    {
        string body = PWith(Deleted, R("merged ")) + PWith(UseQuote + Deleted, R("chain ")) + PWith(UseQuote, R("end")) + PT("after");

        Assert.Equal("> merged chain end\n\nafter\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_04_MergeChainThatEndsInAPlainParagraphIsNotAQuote()
    {
        string body = PWith(UseQuote + Deleted, R("held ")) + PT("end");

        Assert.Equal("held end\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_04_HeldQuoteParagraphAtTheEndOfTheDocumentIsAQuote()
    {
        Assert.Equal("> held\n", Convert(PWith(UseQuote + Deleted, R("held"))));
    }

    [Fact]
    public void MD_LIM_02_QuoteParagraphLongerThanTheBufferStaysOneQuoteParagraph()
    {
        string text = string.Join(' ', Enumerable.Repeat("word", 60));
        var limits = new DocxLimits { ParagraphBufferBytes = 64 };

        string markdown = Md.Convert(Docx(Q("A") + Q(text) + Q("B"), s_styles), Options(limits));

        Assert.StartsWith("> A\n>\n> word word", markdown, StringComparison.Ordinal);
        Assert.EndsWith("word\n>\n> B\n", markdown, StringComparison.Ordinal);
        Assert.Equal(2, markdown.Split("\n>\n", StringSplitOptions.None).Length - 1);
    }

    // A document that holds every quote case, for the truncation sweep and the comparison with and without a recorder.
    internal static string MixedBody() =>
        PT("intro text") + Q("first quote paragraph") + PWith(UseQuote, R("second "), "<w:r><w:br/></w:r>", R("with break")) + PT("middle")
        + Q("another") + Sdt(string.Empty, Q("in a control")) + "<w:p/>" + Q("after an empty paragraph") + Table(Row("a", "b")) + Q("tail") + PWith(UseHeading, R("Head")) + Q("end");

    [Fact]
    public void MD_DOC_06_EveryLimitCutsAQuoteBetweenTwoParagraphs()
    {
        byte[] docx = Docx(MixedBody(), s_styles);
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);

        for (long limit = 0; limit <= Encoding.UTF8.GetByteCount(full) + 60; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);
            AssertCutAtUnit(full, limit, bytes, result);
        }
    }

    // Like the check for blocks, but a unit may also be one paragraph of a quote: the rest of the output then continues with the separator line.
    private static void AssertCutAtUnit(string full, long limit, byte[] bytes, DocxMarkdownResult result)
    {
        Assert.True(bytes.Length <= limit, $"limit {limit}: wrote {bytes.Length} bytes");
        string text = Encoding.UTF8.GetString(bytes);
        if (!result.IsTruncated)
        {
            Assert.Equal(full, text);
            return;
        }

        string notice = Notice(limit);
        if (bytes.Length == 0)
        {
            return;
        }

        Assert.EndsWith(notice, text, StringComparison.Ordinal);
        string prefix = text[..^notice.Length];
        if (prefix.Length == 0)
        {
            return;
        }

        Assert.EndsWith("\n\n", prefix, StringComparison.Ordinal);
        string content = prefix[..^1];
        Assert.StartsWith(content, full, StringComparison.Ordinal);
        string rest = full[content.Length..];
        Assert.True(rest.Length == 0 || rest.StartsWith('\n') || rest.StartsWith(">\n> ", StringComparison.Ordinal) || rest.StartsWith("    >\n    > ", StringComparison.Ordinal), $"limit {limit}: the cut is inside a unit");
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsAQuoteInANoteBetweenTwoParagraphsAndTheNoticeStaysOutsideTheNote()
    {
        byte[] docx = DocxWithNotes(
            PT("body") + PWith(UseQuote, R("quoted"), FootnoteRef(1)),
            Footnotes(Note("1", Q("first note paragraph") + PWith(UseQuote, R("second "), "<w:r><w:br/></w:r>", R("line")) + Q("third") + PT("tail"))),
            styles: s_styles);
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);

        for (long limit = 0; limit <= Encoding.UTF8.GetByteCount(full) + 60; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);
            AssertCutAtUnit(full, limit, bytes, result);
            string text = Encoding.UTF8.GetString(bytes);
            if (result.IsTruncated && text.Contains("[^1]:", StringComparison.Ordinal))
            {
                // The notice is a block at column 0 after a blank line.
                Assert.Contains("\n\n> **[DocSight: output truncated", text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void MD_DOC_06_CutInsideAQuoteLeavesAQuoteAndASeparateNotice()
    {
        byte[] docx = Docx(Q("first") + Q("second") + Q(new string('x', 200)), s_styles);
        bool seen = false;

        for (long limit = 60; limit < 200 && !seen; limit++)
        {
            string text = Encoding.UTF8.GetString(Run(docx, limit).Bytes);
            seen = text.StartsWith("> first\n>\n> second\n\n> **[DocSight: output truncated", StringComparison.Ordinal);
        }

        Assert.True(seen, Encoding.UTF8.GetString(Run(docx, 100).Bytes));
    }

    [Fact]
    public void MD_DOC_06_RecorderDoesNotChangeTheMarkdown()
    {
        string withoutRecorder = Md.Convert(Docx(MixedBody(), s_styles));

        (string withRecorder, _) = ConvertWithDeviations(MixedBody(), s_styles);

        Assert.Equal(withoutRecorder, withRecorder);
    }
}
