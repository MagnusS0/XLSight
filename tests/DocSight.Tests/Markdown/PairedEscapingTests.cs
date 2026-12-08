using System.Text;
using DocSight.Internal.Markdown;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Context-aware escaping (MD-ESC-03): a delimiter is escaped only when a partner could pair with it. The partner search covers the paragraph,
// a table cell carries the openers of its earlier blocks, and the pieces of a long paragraph stay conservative.
public sealed class PairedEscapingTests
{
    private const string Break = "<w:r><w:br/></w:r>";
    private const string Bold = "<w:b/>";
    private const string Strike = "<w:strike/>";
    private const string Heading = "<w:pStyle w:val=\"Heading1\"/>";
    private static readonly string s_checkbox = Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", R("☒"));
    private static readonly string s_styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1") + StyleXml.Style("Code", name: "Source Code"));

    private static string Bookmark(string name) => $"<w:bookmarkStart w:id=\"1\" w:name=\"{name}\"/>";

    private static string Convert(string body) => Md.Convert(body, s_styles);

    private static string ConvertWithNote(string body) =>
        Md.Convert(DocxWithNotes(body, Footnotes(TextNote(1, "note")), links: [("rId1", "http://x.example/")]));

    private static string TwoColumns(params string[] firstCellBlocks) => Table(2, Tr(Tc(string.Concat(firstCellBlocks)), Cell("x")), Row("p", "q"));

    // ---- The rows of the table in MD-ESC-03 ----

    [Theory]
    [InlineData("a*b", "a*b")]
    [InlineData("a *b", "a *b")]
    [InlineData("a *b c*", "a \\*b c*")]
    [InlineData("2 * 3 * 4", "2 * 3 * 4")]
    [InlineData("*a", "\\*a")]
    [InlineData("a_", "a_")]
    [InlineData("see _this", "see _this")]
    [InlineData("_a b_", "\\_a b_")]
    [InlineData("snake_case and more_words", "snake_case and more_words")]
    [InlineData("a~b", "a~b")]
    [InlineData("~a b~", "\\~a b~")]
    [InlineData("a ~~b~~ c", "a \\~\\~b~~ c")]
    [InlineData("use `x` now", "use \\`x` now")]
    [InlineData("one ` tick", "one ` tick")]
    [InlineData("costs $5", "costs $5")]
    [InlineData("costs $5 or $6", "costs $5 or $6")]
    [InlineData("$x and y$", "\\$x and y$")]
    [InlineData("a [b", "a [b")]
    [InlineData("[a]", "\\[a]")]
    [InlineData("a ]b", "a ]b")]
    [InlineData("a [b] c", "a [b] c")]
    [InlineData("a [b](c) d", "a \\[b](c) d")]
    [InlineData("a [b][c] d", "a \\[b][c] d")]
    [InlineData("[b]: c", "\\[b]: c")]
    [InlineData("a ^[b c", "a ^\\[b c")]
    public void MD_ESC_03_DelimiterIsEscapedOnlyWhenALaterPartnerCanPairWithIt(string text, string expected)
    {
        Assert.Equal(expected + "\n", Convert(PT(text)));
    }

    [Fact]
    public void MD_ESC_03_PartnerInTheSameRunCountsOnlyWhenItIsInALaterDelimiterRun()
    {
        // A run of identical delimiters is one delimiter run, which cannot pair with itself.
        Assert.Equal("a***b\n", Convert(PT("a***b")));
        Assert.Equal("a __ b\n", Convert(PT("a __ b")));
    }

    [Fact]
    public void MD_ESC_03_LineOfOnlyUnderscoresKeepsOneEscapeSoThatItIsNoThematicBreak()
    {
        Assert.Equal("\\_____\n", Convert(PT("_____")));
        Assert.Equal("\\_ _ _\n", Convert(PT("_ _ _")));
        Assert.Equal("__\n", Convert(PT("__")));
    }

    // ---- Later runs of the paragraph (delims_of) ----

    [Fact]
    public void MD_ESC_03_PartnerInALaterPlainRunAfterAHardBreakPairsWithAnEarlierDelimiter()
    {
        Assert.Equal("a \\*b\\\nc*d\n", Convert(P(R("a *b"), Break, R("c*d"))));
        Assert.Equal("a \\[b\\\nc]\n", Convert(P(R("a [b"), Break, R("c]"))));
    }

    [Fact]
    public void MD_ESC_03_NoPartnerInTheLaterRunsLeavesTheDelimiterUnescaped()
    {
        Assert.Equal("a *b\\\nc d\n", Convert(P(R("a *b"), Break, R("c d"))));
    }

    [Fact]
    public void MD_ESC_03_LaterStyledRunSuppliesItsEmphasisDelimiterButNotAnUnderscore()
    {
        Assert.Equal("a \\*b\\\n**c**\n", Convert(P(R("a *b"), Break, R("c", Bold))));
        Assert.Equal("a \\~b\\\n~~c~~\n", Convert(P(R("a ~b"), Break, R("c", Strike))));
        Assert.Equal("a _b\\\n**c**\n", Convert(P(R("a _b"), Break, R("c", Bold))));
    }

    [Fact]
    public void MD_ESC_03_LaterStyledRunSuppliesABacktickAndABracketOfItsText()
    {
        Assert.Equal("a \\`b\\\n**c\\`d**\n", Convert(P(R("a `b"), Break, R("c`d", Bold))));
        Assert.Equal("a \\[b\\\n**c]**\n", Convert(P(R("a [b"), Break, R("c]", Bold))));
    }

    [Fact]
    public void MD_ESC_03_StyledRunSeesTheClosingBracketOfTheRunsAfterIt()
    {
        // The bracket would turn the later text "](u)" into a link that swallows the emphasis marker.
        Assert.Equal("**\\[a** b](u)\n", Convert(P(R("[a", Bold), R(" b](u)"))));
    }

    [Fact]
    public void MD_ESC_03_LinkSuppliesOnlyABacktickToTheTextBeforeIt()
    {
        string tick = ConvertWithLink(P(R("a `b"), Break, R("x "), Link("rId1", R("c`d"))));
        string star = ConvertWithLink(P(R("a *b"), Break, R("x "), Link("rId1", R("c*d"))));

        Assert.Equal("a \\`b\\\nx [c`d](http://x/)\n", tick);
        Assert.Equal("a *b\\\nx [c*d](http://x/)\n", star);
    }

    [Fact]
    public void MD_ESC_03_LinkTextIsSearchedOnItsOwn()
    {
        // The text before the link assumes a partner, because a link can follow it. The label does not see the star after the link.
        string markdown = ConvertWithLink(P(R("[a *b "), Link("rId1", R("c *d")), R(" e*")));

        Assert.Equal("\\[a \\*b [c *d](http://x/) e*\n", markdown);
    }

    private static string ConvertWithLink(string body) => Md.Convert(Docx(body, s_styles, relationships: HyperlinkRelationships(("rId1", "http://x/"))));

    [Fact]
    public void MD_ESC_03_DelimiterBeforeALinkNoteReferenceOrStyledRunIsEscaped()
    {
        Assert.Equal("a\\_[x](http://x/)\n", ConvertWithLink(P(R("a_"), Link("rId1", R("x")))));
        Assert.Equal("a\\_[^1]\n\n[^1]: note\n", ConvertWithNote(P(R("a_"), FootnoteRef(1))));
        Assert.Equal("a\\_**b**\n", Convert(P(R("a_"), R("b", Bold))));
    }

    // ---- Written markup is a neighbour (MD-LNK-04) ----

    [Fact]
    public void MD_LNK_04_AnchorInsideTheTextCountsAsANonSpaceNeighbour()
    {
        Assert.Equal("a * b c*\n", Convert(PT("a * b c*")));
        Assert.Equal(RefToLine("x") + "a \\*<a id=\"x\"></a> b c*\n", Convert(RefTo("x") + P(R("a *"), Bookmark("x"), R(" b c*"))));
    }

    [Fact]
    public void MD_LNK_04_AnchorBeforeAClosingDelimiterMakesItAPartner()
    {
        Assert.Equal(RefToLine("x") + "a \\*b <a id=\"x\"></a>*\n", Convert(RefTo("x") + P(R("a *b "), Bookmark("x"), R("*"))));
    }

    [Fact]
    public void MD_LNK_04_AnchorAfterTheRunMakesTheFinalDelimiterAnOpener()
    {
        Assert.Equal(RefToLine("x") + "a\\_<a id=\"x\"></a>b_\n", Convert(RefTo("x") + P(R("a_"), Bookmark("x"), R("b_"))));
        Assert.Equal(RefToLine("x") + "a_<a id=\"x\"></a>\n", Convert(RefTo("x") + P(R("a_"), Bookmark("x"))));
    }

    [Fact]
    public void MD_ESC_03_CheckBoxHardBreakAndNoteReferenceAreNonSpaceNeighbours()
    {
        Assert.Equal("a \\*[x] b c*\n", Convert(P(R("a *"), s_checkbox, R(" b c*"))));
        Assert.Equal("a \\*\\\nb c*\n", Convert(P(R("a *"), Break, R("b c*"))));
        Assert.Equal("a \\*[^1] b c*\n\n[^1]: note\n", ConvertWithNote(P(R("a *"), FootnoteRef(1), R(" b c*"))));
        Assert.Contains("a \\*<br>b c*", Convert(TwoColumns(P(R("a *"), Break, R("b c*")))), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_ESC_03_BracketOfACheckBoxIsNoPartnerForAnEarlierOpenBracket()
    {
        Assert.Equal("[a [x] b\n", Convert(P(R("[a "), s_checkbox, R(" b"))));
        Assert.Equal("\\[a[^1]\n\n[^1]: note\n", ConvertWithNote(P(R("[a"), FootnoteRef(1))));
    }

    // ---- Table cell ----

    [Fact]
    public void MD_TBL_05_OpenerOfAnEarlierBlockEscapesTheClosersOfTheLaterBlocks()
    {
        Assert.Contains("| *a<br>b\\* |", Convert(TwoColumns(PT("*a"), PT("b*"))), StringComparison.Ordinal);
        Assert.Contains("| a _b<br>c\\_ d |", Convert(TwoColumns(PT("a _b"), PT("c_ d"))), StringComparison.Ordinal);
        Assert.Contains("| ~a<br>b\\~ |", Convert(TwoColumns(PT("~a"), PT("b~"))), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_05_FinalUnderscoreBeforeTheNextBlockDoesNotPairWithAnUnderscoreOfThatBlock()
    {
        Assert.Contains("| x_<br>y\\_ z |", Convert(TwoColumns(PT("x_"), PT("y_ z"))), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_05_BlocksWithoutAnOpenerAreEscapedOnlyByTheirOwnPartners()
    {
        Assert.Contains("| a<br>b* |", Convert(TwoColumns(PT("a"), PT("b*"))), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_05_UnescapedBracketOfAnEarlierBlockEscapesTheClosingBracketsOfTheLaterBlocks()
    {
        Assert.Contains("| [a<br>b\\](u) |", Convert(TwoColumns(PT("[a"), PT("b](u)"))), StringComparison.Ordinal);
        Assert.Contains("| \\[a b](u) |", Convert(TwoColumns(PT("[a b](u)"))), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_05_CarryReachesAcrossTheCellsOfATableInsideACell()
    {
        string inner = Table(2, Tr(Cell("a _b"), Cell("c_ d")));
        string markdown = Convert(Table(2, Tr(Tc(inner), Cell("x")), Row("p", "q")));

        Assert.Contains("a _b / c\\_ d", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_05_CarryStartsAgainInTheNextCell()
    {
        string markdown = Convert(Table(2, Tr(Cell("*a"), Cell("b*")), Row("p", "q")));

        Assert.Contains("| *a | b* |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_ESC_03_EveryBacktickOfACellIsEscaped()
    {
        Assert.Contains("| a \\`b\\` c |", Convert(TwoColumns(PT("a `b` c"))), StringComparison.Ordinal);
        Assert.Contains("| one \\` tick |", Convert(TwoColumns(PT("one ` tick"))), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_ESC_03_BacktickOfTheCellStaysEscapedBeforeAndAfterACellCodeSpan()
    {
        string before = Convert(TwoColumns(PT("x`y"), CodeTests.C("code")));
        string after = Convert(TwoColumns(CodeTests.C("code"), PT("x`y")));
        string both = Convert(TwoColumns(PT("`a"), CodeTests.C("c`d"), PT("b`")));

        Assert.Contains("| x\\`y<br>`code` |", before, StringComparison.Ordinal);
        Assert.Contains("| `code`<br>x\\`y |", after, StringComparison.Ordinal);
        Assert.Contains("| \\`a<br>``c`d``<br>b\\` |", both, StringComparison.Ordinal);
    }

    // ---- The additions to the escaping rules ----

    [Fact]
    public void MD_ESC_03_LiteralDelimiterNextToAWrittenMarkerOfTheSameCharacterIsEscaped()
    {
        Assert.Equal("**b**\\*x\n", Convert(P(R("b", Bold), R("*x"))));
        Assert.Equal("~~s~~\\~x\n", Convert(P(R("s", Strike), R("~x"))));
        Assert.Equal("**b** *x\n", Convert(P(R("b", Bold), R(" *x"))));
        Assert.Equal("**b**_x\n", Convert(P(R("b", Bold), R("_x"))));
    }

    [Fact]
    public void MD_ESC_04_PipeAtTheStartOfALineIsEscapedOutsideATable()
    {
        Assert.Equal("\\| a\n", Convert(PT("| a")));
        Assert.Equal("a\\\n\\| b\n", Convert(P(R("a"), Break, R("| b"))));
        Assert.Equal("a | b\n", Convert(PT("a | b")));
        Assert.Equal("# | a\n", Convert(PWith(Heading, R("| a"))));
    }

    [Theory]
    [InlineData("Invoice #", "# Invoice \\#")]
    [InlineData("Invoice ##", "# Invoice \\##")]
    [InlineData("Invoice # ", "# Invoice \\#")]
    [InlineData("#", "# \\#")]
    [InlineData("C#", "# C#")]
    [InlineData("Invoice # x", "# Invoice # x")]
    public void MD_ESC_04_ClosingHashesOfAHeadingAreEscaped(string text, string expected)
    {
        Assert.Equal(expected + "\n", Convert(PWith(Heading, R(text))));
    }

    [Fact]
    public void MD_ESC_04_HashesAtTheEndOfAParagraphOrBeforeMarkupAreNotEscaped()
    {
        Assert.Equal("Invoice #\n", Convert(PT("Invoice #")));
        Assert.Equal("# Invoice #**x**\n", Convert(PWith(Heading, R("Invoice #"), R("x", Bold))));
    }

    [Theory]
    [InlineData("---|---", "\\---|---")]
    [InlineData(":--|--:", "\\:--|--:")]
    [InlineData("-|-|-", "\\-|-|-")]
    [InlineData("--- | ---", "\\--- | ---")]
    [InlineData("-:", "\\-:")]
    [InlineData(":-:", "\\:-:")]
    [InlineData("--- x |", "--- x |")]
    [InlineData("---", "\\---")]
    public void MD_ESC_04_DelimiterRowAfterAHardBreakDoesNotMakeATable(string line, string expected)
    {
        Assert.Equal("a | b\\\n" + expected + "\n", Convert(P(R("a | b"), Break, R(line))));
    }

    [Fact]
    public void MD_ESC_04_DelimiterRowAtTheStartOfAParagraphHasNoHeaderRowBeforeIt()
    {
        Assert.Equal("---|---\n", Convert(PT("---|---")));
    }

    [Fact]
    public void MD_ESC_06_FenceRunAtTheStartOfALineIsEscapedUnconditionally()
    {
        Assert.Equal("\\`\\`\\`\n", Convert(PT("```")));
        Assert.Equal("\\~\\~\\~ info\n", Convert(PT("~~~ info")));
        Assert.Equal("a\\\n\\`\\`\\`\n", Convert(P(R("a"), Break, R("```"))));
        Assert.Equal("a \\`\\``\n", Convert(PT("a ```")));
    }

    [Fact]
    public void MD_ESC_07_BracketBeforeACaretIsEscapedWhateverFollows()
    {
        Assert.Equal("\\[^1] and \\[^x\n", Convert(PT("[^1] and [^x")));
        Assert.Equal("a\\[^\n", Convert(PT("a[^")));
    }

    [Fact]
    public void MD_ESC_05_BracketAfterABangIsEscaped()
    {
        Assert.Equal("a !\\[b\n", Convert(PT("a ![b")));
    }

    // ---- Pieces of a long paragraph ----

    [Fact]
    public void MD_LIM_02_PieceThatIsNotTheLastAssumesEveryPartnerAndTheLastPieceSearchesItsOwnText()
    {
        string filler = string.Join(' ', Enumerable.Repeat("word", 60));
        string body = PT("x *y " + filler + " p *q");

        string whole = Convert(body);
        string pieces = Md.Convert(Docx(body, s_styles), Options(new DocxLimits { ParagraphBufferBytes = 64 }));

        Assert.StartsWith("x *y ", whole, StringComparison.Ordinal);
        Assert.EndsWith(" p *q\n", whole, StringComparison.Ordinal);
        Assert.StartsWith("x \\*y ", pieces, StringComparison.Ordinal);
        Assert.EndsWith(" p *q\n", pieces, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_02_PiecesDoNotChangeTheTextOnlyTheBackslashes()
    {
        string body = PT(string.Join(' ', Enumerable.Range(0, 80).Select(static i => i % 3 == 0 ? "a*b_c" : i % 3 == 1 ? "[x" : "`q")));

        string whole = Convert(body);
        string pieces = Md.Convert(Docx(body, s_styles), Options(new DocxLimits { ParagraphBufferBytes = 48 }));

        Assert.Equal(Unescape(whole), Unescape(pieces));
        Assert.True(pieces.Count(static c => c == '\\') >= whole.Count(static c => c == '\\'));
    }

    // ---- The search itself ----

    [Theory]
    [InlineData("a b", 0)]
    [InlineData("a*", 1)]
    [InlineData("*a", 1)]
    [InlineData("a *b", 0)]
    [InlineData("(*a", 0)]
    [InlineData("(*)", 1)]
    [InlineData("a_b", 0)]
    [InlineData("a_ ", 2)]
    [InlineData("a~~", 4)]
    [InlineData("a $5", 0)]
    [InlineData("a$", 32)]
    [InlineData("a$5", 0)]
    [InlineData("x `y", 8)]
    [InlineData("x ]", 16)]
    [InlineData("x [", 0)]
    public void MD_ESC_03_RunOfDelimitersIsAPartnerWhenItCanClose(string text, int expected)
    {
        Assert.Equal((Delims)expected, PartnerSearch.Closers(Encoding.UTF8.GetBytes(text), default));
    }

    [Fact]
    public void MD_ESC_03_AnchorNextToARunMakesItsNeighboursUnknownAndSoAPartner()
    {
        byte[] text = Encoding.UTF8.GetBytes("a *b");

        Assert.Equal(Delims.None, PartnerSearch.Closers(text, default));
        Assert.Equal(Delims.Star, PartnerSearch.Closers(text, [2]));
        Assert.Equal(Delims.Star, PartnerSearch.Closers(text, [3]));
        Assert.Equal(Delims.None, PartnerSearch.Closers(text, [0]));
    }

    [Fact]
    public void MD_ESC_03_StyledTextSuppliesItsEmphasisCharacterABacktickAClosingBracketAndADollar()
    {
        Assert.Equal(Delims.Star, PartnerSearch.StyledClosers("x"u8, RunToggles.Bold));
        Assert.Equal(Delims.Star, PartnerSearch.StyledClosers("x"u8, RunToggles.Italic));
        Assert.Equal(Delims.Tilde, PartnerSearch.StyledClosers("x"u8, RunToggles.Strike));
        Assert.Equal(Delims.Star | Delims.Backtick, PartnerSearch.StyledClosers("a`b]c"u8, RunToggles.Bold));
        Assert.Equal(Delims.Star | Delims.CloseBracket, PartnerSearch.StyledClosers("a](b"u8, RunToggles.Bold));
        Assert.Equal(Delims.Star | Delims.CloseBracket, PartnerSearch.StyledClosers("a]"u8, RunToggles.Bold));
        Assert.Equal(Delims.Dollar, PartnerSearch.StyledClosers("a$5"u8, RunToggles.Italic) & Delims.Dollar);
        Assert.Equal(Delims.None, PartnerSearch.StyledClosers("a $5"u8, RunToggles.Italic) & Delims.Dollar);
    }

    // ---- Generated text: nothing is lost, whatever the reader does ----

    private static readonly string[] s_tokens =
    [
        "a", "b", "x1", "word", "_", "__", "*", "**", "~", "~~", "`", "``", "[", "]", "(", ")", "$", "$5", "!", "#", "|", "-", ":", ".", "<", ">", "&", "\\", "^", "1.", "+", "=", "€", "©", "→", "“", "”",
    ];

    private static readonly char[] s_runCharacters = ['*', '_', '~', '`', '$', '[', ']', '#', '-'];

    // One token in twelve is a run of 3 to 300 identical delimiters, so the generated text holds long runs as well as the two-character tokens.
    private static string Token(Random random) =>
        random.Next(12) == 0 ? new string(s_runCharacters[random.Next(s_runCharacters.Length)], random.Next(3, 301)) : s_tokens[random.Next(s_tokens.Length)];

    private static string RandomText(Random random)
    {
        var text = new StringBuilder();
        int count = random.Next(1, 14);
        for (int i = 0; i < count; i++)
        {
            text.Append(Token(random));
            if (random.Next(3) == 0)
            {
                text.Append(' ');
            }
        }

        return string.Join(' ', text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string Unescape(string markdown)
    {
        var text = new StringBuilder();
        for (int i = 0; i < markdown.Length; i++)
        {
            if (markdown[i] == '\\' && i + 1 < markdown.Length && char.IsAsciiLetterOrDigit(markdown[i + 1]) == false && markdown[i + 1] != '\n')
            {
                text.Append(markdown[++i]);
            }
            else if (string.CompareOrdinal(markdown, i, "&amp;", 0, 5) == 0)
            {
                text.Append('&');
                i += 4;
            }
            else
            {
                text.Append(markdown[i]);
            }
        }

        return text.ToString();
    }

    // DOCSIGHT_ESCAPE_SEEDS raises the number of seeds for a long run of the renderer check.
    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, int.TryParse(Environment.GetEnvironmentVariable("DOCSIGHT_ESCAPE_SEEDS"), System.Globalization.CultureInfo.InvariantCulture, out int count) ? count : 300)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void MD_ESC_01_GeneratedParagraphHeadingAndCellKeepEveryCharacter(int seed)
    {
        var random = new Random(seed);
        string a = RandomText(random);
        string b = RandomText(random);
        string c = RandomText(random);

        string paragraph = Convert(P(R(a)));
        string withBreak = Convert(P(R(a), Break, R(b)));
        string heading = Convert(PWith(Heading, R(a)));
        string cell = Convert(TwoColumns(PT(a), PT(b), PT(c)));

        Assert.Equal(a, Unescape(paragraph).TrimEnd('\n'));
        Assert.Equal(a + "\\\n" + b, Unescape(withBreak).TrimEnd('\n'));
        Assert.Equal("# " + a, Unescape(heading).TrimEnd('\n'));
        Assert.Contains(a + "<br>" + b + "<br>" + c, Unescape(cell), StringComparison.Ordinal);
        Dump(seed, "paragraph", [a], paragraph);
        Dump(seed, "break", [a, b], withBreak);
        Dump(seed, "heading", [a], heading);
        Dump(seed, "cell", [a, b, c], cell);
    }

    // A paragraph buffer of 128 bytes ends a piece inside most long runs, so the escaper meets the second piece of a run that the first piece started.
    [Theory]
    [MemberData(nameof(Seeds))]
    public void MD_ESC_01_GeneratedTextWithLongRunsKeepsEveryCharacterAcrossPieces(int seed)
    {
        var random = new Random(seed + 9000);
        string a = RandomText(random) + " " + new string(s_runCharacters[random.Next(s_runCharacters.Length)], random.Next(100, 400)) + RandomText(random);
        var small = new DocxLimits { ParagraphBufferBytes = 128 };

        string paragraph = Md.Convert(Docx(P(R(a)), s_styles), Options(small));

        Assert.Equal(a, Unescape(paragraph).TrimEnd('\n'));
        Dump(seed, "paragraph", [a], paragraph);
    }

    private static readonly string[] s_styles2 = [Bold, "<w:i/>", Strike, Bold + "<w:i/>"];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void MD_ESC_01_GeneratedTextAroundMarkupKeepsEveryCharacter(int seed)
    {
        var random = new Random(seed + 5000);
        string a = RandomText(random);
        string b = RandomText(random);
        string c = RandomText(random);
        string style = s_styles2[random.Next(s_styles2.Length)];

        string styled = Convert(P(R(a + " "), R(b, style), R(" " + c)));
        string link = ConvertWithLink(P(R(a + " "), Link("rId1", R(b)), R(" " + c)));
        string anchor = Convert(P(R(a + " "), Bookmark("x"), R(b)));

        Assert.Contains(a, Unescape(styled), StringComparison.Ordinal);
        Assert.Contains("](http://x/)", link, StringComparison.Ordinal);
        Dump(seed, "styled", [a, b, c], styled);
        Dump(seed, "link", [a, b, c], link);
        Dump(seed, "anchor", [a, b], anchor);

        string d = RandomText(random);
        Dump(seed, "cellstyled", [a, b, c, d], Convert(TwoColumns(P(R(a + " "), R(b, style), R(" " + c)), PT(d))));

        const string Equation = "<m:oMath><m:r><m:t>x</m:t></m:r></m:oMath>";
        Dump(seed, "math", [a, "$x$", c], Convert(P(R(a + " "), Equation, R(" " + c))));
        Dump(seed, "cellmath", [a, "$x$", c, d], Convert(TwoColumns(P(R(a + " "), Equation, R(" " + c)), PT(d))));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void MD_ORD_03_GeneratedTextGivesTheSameMarkdownAtEveryReadSizeAndWithARecorder(int seed)
    {
        var random = new Random(seed + 1000);
        string body = P(R(RandomText(random)), Break, R(RandomText(random), Bold), R(RandomText(random)))
            + TwoColumns(PT(RandomText(random)), P(R(RandomText(random)), Break, R(RandomText(random))), PT(RandomText(random)));
        byte[] docx = Docx(body, s_styles);
        string reference = Md.Convert(docx);

        foreach (int readSize in new[] { 1, 16, 257 })
        {
            Assert.Equal(reference, Md.Convert(docx, Options(new DocxLimits { LexerReadSize = readSize })));
        }

        Assert.Equal(reference, Md.ConvertWithStats(docx).Markdown);
    }

    // The cases of the generated tests go to a file for a renderer check when DOCSIGHT_ESCAPE_CASES names one.
    private static readonly Lock s_dumpLock = new();

    private static void Dump(int seed, string kind, string[] blocks, string markdown)
    {
        string? path = Environment.GetEnvironmentVariable("DOCSIGHT_ESCAPE_CASES");
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        string line = System.Text.Json.JsonSerializer.Serialize(new { seed, kind, blocks, markdown });
        lock (s_dumpLock)
        {
            File.AppendAllText(path, line + "\n");
        }
    }
}
