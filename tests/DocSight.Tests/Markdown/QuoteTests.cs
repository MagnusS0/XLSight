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

    public static TheoryData<string, string> QuoteCases => new()
    {
        // One quote paragraph is one block with a prefix.
        { Q("A"), "> A\n" },
        // Two quote paragraphs are one quote with a separator line.
        { Q("A") + Q("B"), "> A\n>\n> B\n" },
        // A blank line separates a quote from the blocks around it.
        { PT("before") + Q("A") + Q("B") + PT("after"), "before\n\n> A\n>\n> B\n\nafter\n" },
        // A hard break continues with a quote prefix.
        { P(R("one"), "<w:r><w:br/></w:r>", R("two")) + PWith(UseQuote, R("a"), "<w:r><w:br/></w:r>", R("b")), "one\\\ntwo\n\n> a\\\n> b\n" },
        // A hard break in a later quote paragraph continues with a quote prefix.
        { Q("A") + PWith(UseQuote, R("a"), "<w:r><w:br/></w:r>", R("b")), "> A\n>\n> a\\\n> b\n" },
        // Block syntax after the quote prefix is escaped.
        { Q("# not a heading") + Q("1. not a list"), "> \\# not a heading\n>\n> 1\\. not a list\n" },
        // A quote paragraph with no content keeps the quote open.
        { Q("A") + PWith(UseQuote) + PWith(UseQuote, R("  ")) + Q("B"), "> A\n>\n> B\n" },
        // An empty plain paragraph ends the quote.
        { Q("A") + "<w:p/>" + Q("B"), "> A\n\n> B\n" },
        // A plain paragraph with only spaces ends the quote.
        { Q("A") + PT("   ") + Q("B"), "> A\n\n> B\n" },
        // A paragraph of another kind ends the quote.
        { Q("A") + PT("plain") + Q("B") + PWith(UseHeading, R("Head")) + Q("C"), "> A\n\nplain\n\n> B\n\n# Head\n\n> C\n" },
        // A block-level content control does not end the quote.
        { Q("A") + Sdt(string.Empty, Q("B")) + Q("C"), "> A\n>\n> B\n>\n> C\n" },
        // Block-level custom XML does not end the quote.
        { Q("A") + "<w:customXml w:element=\"c\">" + Q("B") + "</w:customXml>" + Q("C"), "> A\n>\n> B\n>\n> C\n" },
        // A content control with a plain paragraph ends the quote.
        { Q("A") + Sdt(string.Empty, PT("plain")) + Q("B"), "> A\n\nplain\n\n> B\n" },
        // A heading style beats the quote name.
        { PWith("<w:pStyle w:val=\"QuoteHeading\"/>", R("Q")), "## Q\n" },
        // A direct outline level makes a quote paragraph a heading.
        { PWith(UseQuote + "<w:outlineLvl w:val=\"0\"/>", R("Q")), "# Q\n" },
        // A quote in a layout table is a quote of the body.
        { Table(Tr(Tc(Q("A") + Q("B")))), "> A\n>\n> B\n" },
        // A quote in a text box is a quote.
        { PT("before") + P(R("lead "), Box(Q("boxed") + Q("more")), R("tail")), "before\n\nlead\n\n> boxed\n>\n> more\n\ntail\n" },
        // A text box in a quote paragraph splits the quote, and the text after it is a quote again.
        { Q("first") + PWith(UseQuote, R("before "), Box(PT("boxed")), R("after")) + Q("last"), "> first\n>\n> before\n\nboxed\n\n> after\n>\n> last\n" },
        // A quote before an empty text box stays one quote.
        { Q("A") + PWith(UseQuote, R("B "), Box("<w:p/>")), "> A\n>\n> B\n" },
        // The quote paragraph of the box does not join the quote around the box.
        { PWith(UseQuote, R("anchor "), Box(Q("boxed"))), "> anchor\n\n> boxed\n" },
    };

    [Theory]
    [MemberData(nameof(QuoteCases))]
    public void MD_BLK_11_ConsecutiveQuoteParagraphsAreOneQuoteUntilABlockOfAnotherKind(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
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
    public void MD_BLK_11_TableEndsTheQuote()
    {
        string markdown = Convert(Q("A") + Table(Row("x", "y"), Row("1", "2")) + Q("B"));

        Assert.StartsWith("> A\n\n|", markdown, StringComparison.Ordinal);
        Assert.EndsWith("|\n\n> B\n", markdown, StringComparison.Ordinal);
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

    public static TheoryData<string, string, string> NoteQuoteCases => new()
    {
        // A quote in a note gets the definition prefix.
        { P(R("a"), FootnoteRef(1)), Q("quoted") + Q("more") + PT("tail"), "a[^1]\n\n[^1]: > quoted\n    >\n    > more\n\n    tail\n" },
        // A quote in a note with a hard break keeps the prefix on every line.
        { P(R("a"), FootnoteRef(1)), PWith(UseQuote, R("x"), "<w:r><w:br/></w:r>", R("y")), "a[^1]\n\n[^1]: > x\\\n    > y\n" },
        // The quote of the body ends before the notes.
        { PWith(UseQuote, R("q"), FootnoteRef(1)), Q("n"), "> q[^1]\n\n[^1]: > n\n" },
    };

    [Theory]
    [MemberData(nameof(NoteQuoteCases))]
    public void MD_BLK_11_QuoteInANoteKeepsTheDefinitionPrefixOnEveryLine(string body, string note, string expected)
    {
        byte[] docx = DocxWithNotes(body, Footnotes(Note("1", note)), styles: s_styles);

        Assert.Equal(expected, Md.Convert(docx));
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

    public static TheoryData<string, string> MergeChainCases => new()
    {
        // A merge chain that ends in a quote paragraph is a quote.
        { PWith(Deleted, R("merged ")) + PWith(UseQuote + Deleted, R("chain ")) + PWith(UseQuote, R("end")) + PT("after"), "> merged chain end\n\nafter\n" },
        // A merge chain that ends in a plain paragraph is not a quote.
        { PWith(UseQuote + Deleted, R("held ")) + PT("end"), "held end\n" },
        // A held quote paragraph at the end of the document is a quote.
        { PWith(UseQuote + Deleted, R("held")), "> held\n" },
    };

    [Theory]
    [MemberData(nameof(MergeChainCases))]
    public void MD_SPC_04_MergeChainIsAQuoteWhenItsLastParagraphIsAQuote(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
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
