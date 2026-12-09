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

    // A run of identical delimiters is one delimiter run, which cannot pair with itself.
    [Theory]
    [InlineData("a***b")]
    [InlineData("a __ b")]
    public void MD_ESC_03_PartnerInTheSameRunCountsOnlyWhenItIsInALaterDelimiterRun(string text)
    {
        Assert.Equal(text + "\n", Convert(PT(text)));
    }

    [Theory]
    [InlineData("_____", "\\_____")]
    [InlineData("_ _ _", "\\_ _ _")]
    [InlineData("__", "__")]
    public void MD_ESC_03_LineOfOnlyUnderscoresKeepsOneEscapeSoThatItIsNoThematicBreak(string text, string expected)
    {
        Assert.Equal(expected + "\n", Convert(PT(text)));
    }

    // ---- Later runs of the paragraph (delims_of) ----

    public static TheoryData<string, string> NeighbourRunCases => new()
    {
        // A partner in a later plain run after a hard break pairs with an earlier delimiter.
        { P(R("a *b"), Break, R("c*d")), "a \\*b\\\nc*d\n" },
        { P(R("a [b"), Break, R("c]")), "a \\[b\\\nc]\n" },
        // No partner in the later runs leaves the delimiter unescaped.
        { P(R("a *b"), Break, R("c d")), "a *b\\\nc d\n" },
        // A later styled run supplies its emphasis delimiter but not an underscore.
        { P(R("a *b"), Break, R("c", Bold)), "a \\*b\\\n**c**\n" },
        { P(R("a ~b"), Break, R("c", Strike)), "a \\~b\\\n~~c~~\n" },
        { P(R("a _b"), Break, R("c", Bold)), "a _b\\\n**c**\n" },
        // A later styled run supplies a backtick and a bracket of its text.
        { P(R("a `b"), Break, R("c`d", Bold)), "a \\`b\\\n**c\\`d**\n" },
        { P(R("a [b"), Break, R("c]", Bold)), "a \\[b\\\n**c]**\n" },
        // A styled run sees the closing bracket of the runs after it, which would turn "](u)" into a link that swallows the marker.
        { P(R("[a", Bold), R(" b](u)")), "**\\[a** b](u)\n" },
        // A literal delimiter next to a written marker of the same character is escaped.
        { P(R("b", Bold), R("*x")), "**b**\\*x\n" },
        { P(R("s", Strike), R("~x")), "~~s~~\\~x\n" },
        { P(R("b", Bold), R(" *x")), "**b** *x\n" },
        { P(R("b", Bold), R("_x")), "**b**_x\n" },
    };

    [Theory]
    [MemberData(nameof(NeighbourRunCases))]
    public void MD_ESC_03_PartnerSearchCoversTheLaterRunsAndTheWrittenMarkersOfTheParagraph(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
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

    public static TheoryData<string, string> AnchorNeighbourCases => new()
    {
        // Without an anchor, a star between spaces is no opener.
        { PT("a * b c*"), "a * b c*\n" },
        // An anchor inside the text counts as a non-space neighbour.
        { RefTo("x") + P(R("a *"), Bookmark("x"), R(" b c*")), RefToLine("x") + "a \\*<a id=\"x\"></a> b c*\n" },
        // An anchor before a closing delimiter makes it a partner.
        { RefTo("x") + P(R("a *b "), Bookmark("x"), R("*")), RefToLine("x") + "a \\*b <a id=\"x\"></a>*\n" },
        // An anchor after the run makes the final delimiter an opener.
        { RefTo("x") + P(R("a_"), Bookmark("x"), R("b_")), RefToLine("x") + "a\\_<a id=\"x\"></a>b_\n" },
        { RefTo("x") + P(R("a_"), Bookmark("x")), RefToLine("x") + "a_<a id=\"x\"></a>\n" },
    };

    [Theory]
    [MemberData(nameof(AnchorNeighbourCases))]
    public void MD_LNK_04_AnchorIsANonSpaceNeighbourForTheDelimitersAroundIt(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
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

    public static TheoryData<string, string> CellCarryCases => new()
    {
        // The opener of an earlier block escapes the closers of the later blocks.
        { TwoColumns(PT("*a"), PT("b*")), "| *a<br>b\\* |" },
        { TwoColumns(PT("a _b"), PT("c_ d")), "| a _b<br>c\\_ d |" },
        { TwoColumns(PT("~a"), PT("b~")), "| ~a<br>b\\~ |" },
        // A final underscore before the next block does not pair with an underscore of that block.
        { TwoColumns(PT("x_"), PT("y_ z")), "| x_<br>y\\_ z |" },
        // Blocks without an opener are escaped only by their own partners.
        { TwoColumns(PT("a"), PT("b*")), "| a<br>b* |" },
        // An unescaped bracket of an earlier block escapes the closing brackets of the later blocks.
        { TwoColumns(PT("[a"), PT("b](u)")), "| [a<br>b\\](u) |" },
        { TwoColumns(PT("[a b](u)")), "| \\[a b](u) |" },
        // The carry reaches across the cells of a table inside a cell.
        { Table(2, Tr(Tc(Table(2, Tr(Cell("a _b"), Cell("c_ d")))), Cell("x")), Row("p", "q")), "a _b / c\\_ d" },
        // The carry starts again in the next cell.
        { Table(2, Tr(Cell("*a"), Cell("b*")), Row("p", "q")), "| *a | b* |" },
    };

    [Theory]
    [MemberData(nameof(CellCarryCases))]
    public void MD_TBL_05_TableCellCarriesTheOpenersOfItsEarlierBlocks(string body, string expectedRow)
    {
        Assert.Contains(expectedRow, Convert(body), StringComparison.Ordinal);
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

    public static TheoryData<string, string> LineStartCases => new()
    {
        // A pipe at the start of a line is escaped outside a table.
        { PT("| a"), "\\| a\n" },
        { P(R("a"), Break, R("| b")), "a\\\n\\| b\n" },
        { PT("a | b"), "a | b\n" },
        { PWith(Heading, R("| a")), "# | a\n" },
        // Hashes at the end of a paragraph or before markup are not escaped.
        { PT("Invoice #"), "Invoice #\n" },
        { PWith(Heading, R("Invoice #"), R("x", Bold)), "# Invoice #**x**\n" },
        // A delimiter row at the start of a paragraph has no header row before it.
        { PT("---|---"), "---|---\n" },
    };

    [Theory]
    [MemberData(nameof(LineStartCases))]
    public void MD_ESC_04_PipesHashesAndDelimiterRowsAreEscapedOnlyWhereTheyWouldParse(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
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
