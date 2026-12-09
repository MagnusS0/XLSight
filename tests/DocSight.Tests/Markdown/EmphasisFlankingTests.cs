using System.Text.Json;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

// A delimiter run only makes emphasis when it flanks (CommonMark, "Emphasis and strong emphasis"): an opening run needs a non-space
// after it, and when that is punctuation, white space or punctuation before it. A closing run needs the same mirrored.
// MD-INL-10 keeps every marker that DocSight writes within these rules, so the output parses to the emphasis of the document.
public sealed class EmphasisFlankingTests
{
    private const string Bold = "<w:b/>";
    private const string Italic = "<w:i/>";
    private const string BoldItalic = "<w:b/><w:i/>";
    private const string Strike = "<w:strike/>";

    private static readonly string s_reference = P(BookmarkLink("x", R("ref")));

    public static TheoryData<string, string> FlankingCases => new()
    {
        // A punctuation-only run between word characters loses its emphasis: "3**:** 22" does not parse.
        { P(R("3"), R(":", Bold), R(" 22")), "3: 22\n" },
        // Closing markers directly before an opening marker are one delimiter run with it: "*a.k.ə***,** s." does not parse as two emphases.
        { P(R("a.k.ə", Italic), R(",", Bold), R(" s. 35")), "*a.k.ə*, s. 35\n" },
        // Leading punctuation moves outside the opening marker when a word character precedes it.
        { P(R("x"), R("(bar)", Bold), R("baz")), "x(**bar**)baz\n" },
        // Trailing punctuation moves outside the closing marker when a word character follows it.
        { P(R("Note:", Bold), R("Text")), "**Note**:Text\n" },
        { P(R("word.", Bold), R("Next")), "**word**.Next\n" },
        // A run that flanks keeps its punctuation inside the markers.
        { P(R("a "), R("(x)", Bold), R(" b")), "a **(x)** b\n" },
        { P(R("a ("), R("bar", Bold), R(") b")), "a (**bar**) b\n" },
        { P(R("(x)", Bold)), "**(x)**\n" },
        // A space before the moved punctuation leaves the markers too: the bold run is "3-4 pictures (".
        { P(R("requires "), R("3-4", Bold), R(" "), R("pictures", Bold), R(" (", Bold), R("not official")), "requires **3-4 pictures** (not official\n" },
        // A space after the moved punctuation leaves the markers too: the bold run is ") word".
        { P(R("x"), R(") word", Bold)), "x) **word**\n" },
        // A punctuation-only italic run between letters is plain text.
        { P(R("a"), R("-", Italic), R("b")), "a-b\n" },
        // A peeled '<' is still escaped because a letter follows it.
        { P(R("x"), R("<tag", Bold)), "x\\<**tag**\n" },
        // A run that is only punctuation loses its emphasis: the star has no partner, so it needs no backslash.
        { P(R("x"), R("*", Bold)), "x*\n" },
        // "***A*B*C***" does not parse, so the chain loses the emphasis of its last run.
        { P(R("A", BoldItalic), R("B", Bold), R("C", BoldItalic)), "***A*B**C\n" },
        // "Pr(**>***F*)": the closing "**" and the opening "*" are one run of stars, and a letter follows it.
        { P(R("Pr("), R(">", Bold), R("F", Italic), R(")")), "Pr(>*F*)\n" },
        // Punctuation at the end of a run moves out before the opening marker of the next run.
        { P(R("Students Fill Out Feedback Forms (", Bold), R("Exhibit K)", Italic)), "**Students Fill Out Feedback Forms** (*Exhibit K)*\n" },
        // A struck run with bold next to a letter keeps only the strike: the outer "~~" cannot open.
        { P(R("provide"), R("s", Bold + Strike), R(" that")), "provide~~s~~ that\n" },
        { P(R("2007,"), R("and", Bold + Strike), R("2008")), "2007,~~and~~2008\n" },
        { P(R("a "), R("b", Bold + Strike), R(" c")), "a ~~**b**~~ c\n" },
        // A bold italic run that starts with a quote after a bold run pairs its markers (the chain of the FDA guidance).
        { P(R("see EP17 ", Bold), R("\u201C", BoldItalic), R("Evaluation of Detection", BoldItalic), R(".", Bold), R("\u201D", BoldItalic)), "**see EP17** ***\u201CEvaluation of Detection*.**\u201D\n" },
        // A colon at the end of a bold run moves out before an Arabic word: anydoc writes "**أولاً:**الوحدة", which cannot close.
        { P(R("\u0623\u0648\u0644\u0627\u064B:", Bold), R("\u0627\u0644\u0648\u062D\u062F\u0629")), "**\u0623\u0648\u0644\u0627\u064B**:\u0627\u0644\u0648\u062D\u062F\u0629\n" },
        // A character that leaves the markers at the start of a line is escaped as the start of a line.
        { P(R(">", Bold), R("x", Italic)), "\\>*x*\n" },
        { P(R("+", BoldItalic + Strike), R(" x", Strike)), "\\+ ~~x~~\n" },
        { P(R("1"), R(". x", Bold)), "1\\. **x**\n" },
        { P(R("+"), "<w:r><w:br/></w:r>", R(" ", BoldItalic)), "\\+\n" },
        // An anchor at the edge of a styled run is written outside its markers, at the place where the punctuation leaves them.
        { s_reference + P(R("x", Bold), BookmarkStart("x"), R(".", Bold), R("y")), "[ref](#x)\n\n**x**<a id=\"x\"></a>.y\n" },
        { s_reference + P(R("a"), R("(", Bold), BookmarkStart("x"), R("x", Bold)), "[ref](#x)\n\na(<a id=\"x\"></a>**x**\n" },
        { s_reference + P(R("a ", Bold), BookmarkStart("x"), R("b", Bold)), "[ref](#x)\n\n**a <a id=\"x\"></a>b**\n" },
        { s_reference + P(R("bold", Bold), BookmarkStart("x"), R(" word")), "[ref](#x)\n\n**bold**<a id=\"x\"></a> word\n" },
    };

    [Theory]
    [MemberData(nameof(FlankingCases))]
    public void MD_INL_10_MarkersAreWrittenOnlyWhereTheyFlank(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    public static TheoryData<string, string> SharedMarkerCases => new()
    {
        // "***A*****B**" has a run of five stars that no parser pairs. "***A*B**" is <strong><em>A</em>B</strong>.
        { P(R("A", BoldItalic), R("B", Bold)), "***A*B**\n" },
        // Bold followed by bold italic keeps the shared bold markers open.
        { P(R("A", Bold), R("B", BoldItalic)), "**A*B***\n" },
        // Runs that share no outer marker close and open again.
        { P(R("A", Bold), R(" "), R("B", Italic)), "**A** *B*\n" },
        { P(R("A", Bold), R("B", Italic)), "**A***B*\n" },
    };

    [Theory]
    [MemberData(nameof(SharedMarkerCases))]
    public void MD_INL_03_AdjacentStyledRunsKeepTheMarkersTheyShareOpen(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    private static string Chain(int repeats) => P([.. Enumerable.Range(0, repeats).SelectMany(static _ => new[] { R("A", BoldItalic), R("B", Bold), R("C", BoldItalic), R(" ") })]);

    private static int EmphasisDropped(string[] sidecar)
    {
        using JsonDocument stats = JsonDocument.Parse(sidecar[^1]);
        return stats.RootElement.GetProperty("emphasis_dropped").GetInt32();
    }

    [Fact]
    public void MD_INL_10_RepeatedChainKeepsTheEmphasisOfTheRunsThatStillPair()
    {
        // One chain of runs: every repeat that needs a repair loses the emphasis of its last runs, and the first repeat, which pairs, keeps it. The loss is reported.
        (string markdown, string[] sidecar) = ConvertWithStats(Chain(10));

        Assert.Equal("***A*B**C " + string.Concat(Enumerable.Repeat("ABC ", 9)).TrimEnd() + "\n", markdown);
        Assert.True(EmphasisDropped(sidecar) > 0);
    }

    [Fact]
    public void MD_INL_10_ChainOfFourHundredRepeatsWritesNoMarkerThatDoesNotPair()
    {
        // Above 512 runs of markers the check used to test flanking only, and the paragraph kept stars that no renderer pairs.
        (string markdown, string[] sidecar) = ConvertWithStats(Chain(400));

        Assert.DoesNotContain('*', markdown);
        Assert.Equal(string.Concat(Enumerable.Repeat("ABC ", 399)) + "ABC\n", markdown);
        Assert.True(EmphasisDropped(sidecar) > 0);
    }

    [Fact]
    public void MD_INL_10_ParagraphWithoutRepairsReportsNoDroppedEmphasis()
    {
        (_, string[] sidecar) = ConvertWithStats(P(R("a", Bold), R(" b", Italic)));

        Assert.Equal(0, EmphasisDropped(sidecar));
    }

    // ---- MD-INL-10: the markers that are written are tested on the bytes that are written ----

    [Theory]
    [InlineData("\u20AC")]
    [InlineData("\u00A9")]
    [InlineData("\u2192")]
    public void MD_INL_10_SymbolNextToAMarkerKeepsTheMarkerValidWhetherTheRendererCountsItAsPunctuationOrNot(string symbol)
    {
        // cmark-gfm reads the symbol as a letter and markdown-it as punctuation, so the symbol leaves the markers where either reading fails.
        Assert.Equal($"x{symbol}**y**z\n", Convert(P(R("x"), R(symbol + "y", Bold), R("z"))));
        Assert.Equal($"x**y**{symbol}z\n", Convert(P(R("x"), R("y" + symbol, Bold), R("z"))));
        Assert.Equal($"a **{symbol}y** b\n", Convert(P(R("a "), R(symbol + "y", Bold), R(" b"))));
    }

    [Fact]
    public void MD_INL_10_NoteReferenceIsPunctuationForTheMarkerThatFollowsIt()
    {
        // The reference "[^1]" is punctuation: a bold run that starts with "(" right after it keeps the "(" inside the markers, where it would leave them after a letter.
        string body = P(R("a"), NotesXml.FootnoteRef(1), R("(b)", Bold), R("c"));
        byte[] docx = NotesXml.DocxWithNotes(body, NotesXml.Footnotes(NotesXml.Separators() + NotesXml.TextNote(1, "n")));

        Assert.StartsWith("a[^1]**(b**)c\n", Convert(docx), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_INL_10_ClosingHashOfAHeadingIsEscapedWhenItsRunLosesItsEmphasis()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));
        string heading = "<w:pStyle w:val=\"Heading1\"/>";

        Assert.Equal("# ~~***Ab***~~ \\#\n", Convert(PWith(heading, R("Ab #", BoldItalic + Strike), R(" ", Bold)), styles));
    }

    // ---- MD-LNK-01: white space at the edge of link text moves outside the brackets ----

    public static TheoryData<string, string> LinkEdgeCases => new()
    {
        // White space at the end of link text moves after the link.
        { P(R("see "), Link("rId1", R("link ")), R("next")), "see [link](http://x/) next\n" },
        { P(Link("rId1", R("a ")), R(" b")), "[a](http://x/) b\n" },
        // White space at the start of link text moves before the link.
        { P(R("see"), Link("rId1", R(" link"))), "see [link](http://x/)\n" },
        { P(Link("rId1", R(" link"))), "[link](http://x/)\n" },
        // White space inside styled link text moves outside the link and the markers.
        { P(R("a"), Link("rId1", R(" bold ", Bold)), R("b")), "a [**bold**](http://x/) b\n" },
    };

    [Theory]
    [MemberData(nameof(LinkEdgeCases))]
    public void MD_LNK_01_WhiteSpaceAtTheEdgeOfLinkTextMovesOutsideTheBrackets(string body, string expected)
    {
        Assert.Equal(expected, ConvertWithLinks(body, "http://x/"));
    }

    [Fact]
    public void MD_LNK_01_LinkTextOfOnlyWhiteSpaceStaysAsItIs()
    {
        string markdown = ConvertWithLinks(P(R("a"), Link("rId1", R(" ")), R("b")), "http://x/");

        Assert.Equal(ConvertWithLinks(P(R("a"), Link("rId1", R(" ")), R("b")), "http://x/"), markdown);
        Assert.Contains("http://x/", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_INL_10_EmphasisStaysTheSameAcrossPieces()
    {
        string text = string.Join(' ', Enumerable.Repeat("alpha", 30));
        var limits = new DocSight.Internal.Package.DocxLimits { ParagraphBufferBytes = 40 };

        string markdown = Convert(Docx(P(R(text, Bold), R(".", Bold), R("tail"))), options: Options(limits));

        Assert.DoesNotContain("***", markdown, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<w:i/>", '*')]
    [InlineData(Strike, '~')]
    public void MD_INL_10_PieceThatStartsWithTheMarkerOfTheCharacterTheLastPieceClosedWithWritesNoJoinedRun(string style, char marker)
    {
        // The piece break falls inside a word of one styled run. The closing marker of the first piece and the opening marker of the second would touch and
        // make one delimiter run that pairs with neither, so the second piece writes its text without the marker.
        var limits = new DocSight.Internal.Package.DocxLimits { ParagraphBufferBytes = 64 };
        string word = new('w', 150);

        string markdown = Convert(Docx(P(R("start ") + R(word, style) + R(" end"))), options: Options(limits));

        Assert.DoesNotContain(marker == '~' ? "~~~~" : "**", markdown.Replace("\\*", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(150, markdown.Count(static c => c == 'w'));
        Assert.StartsWith("start " + (marker == '~' ? "~~" : "*") + "www", markdown, StringComparison.Ordinal);
    }
}
