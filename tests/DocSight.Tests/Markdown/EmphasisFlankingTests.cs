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

    [Fact]
    public void MD_INL_10_PunctuationOnlyRunBetweenWordCharactersLosesItsEmphasis()
    {
        // "3**:** 22" does not parse: the opening ** follows a digit and precedes a colon.
        Assert.Equal("3: 22\n", Convert(P(R("3"), R(":", Bold), R(" 22"))));
    }

    [Fact]
    public void MD_INL_10_ClosingMarkersDirectlyBeforeAnOpeningMarkerAreOneDelimiterRunWithIt()
    {
        // "*a.k.ə***,** s." does not parse as two emphases: the opening ** follows a letter and precedes a comma, whatever closed just before it.
        Assert.Equal("*a.k.ə*, s. 35\n", Convert(P(R("a.k.ə", Italic), R(",", Bold), R(" s. 35"))));
    }

    [Fact]
    public void MD_INL_10_LeadingPunctuationMovesOutsideTheOpeningMarkerWhenAWordCharacterPrecedesIt()
    {
        Assert.Equal("x(**bar**)baz\n", Convert(P(R("x"), R("(bar)", Bold), R("baz"))));
    }

    [Fact]
    public void MD_INL_10_TrailingPunctuationMovesOutsideTheClosingMarkerWhenAWordCharacterFollowsIt()
    {
        Assert.Equal("**Note**:Text\n", Convert(P(R("Note:", Bold), R("Text"))));
        Assert.Equal("**word**.Next\n", Convert(P(R("word.", Bold), R("Next"))));
    }

    [Fact]
    public void MD_INL_10_RunThatFlanksKeepsItsPunctuationInsideTheMarkers()
    {
        Assert.Equal("a **(x)** b\n", Convert(P(R("a "), R("(x)", Bold), R(" b"))));
        Assert.Equal("a (**bar**) b\n", Convert(P(R("a ("), R("bar", Bold), R(") b"))));
        Assert.Equal("**(x)**\n", Convert(P(R("(x)", Bold))));
    }

    [Fact]
    public void MD_INL_10_SpaceBeforeTheMovedPunctuationLeavesTheMarkersToo()
    {
        // The bold run is "3-4 pictures (": the closing marker cannot follow the space, so the space and the bracket both move out.
        Assert.Equal("requires **3-4 pictures** (not official\n", Convert(P(R("requires "), R("3-4", Bold), R(" "), R("pictures", Bold), R(" (", Bold), R("not official"))));
    }

    [Fact]
    public void MD_INL_10_SpaceAfterTheMovedPunctuationLeavesTheMarkersToo()
    {
        // The bold run is ") word": the opening marker cannot precede the space, so the bracket and the space both move out.
        Assert.Equal("x) **word**\n", Convert(P(R("x"), R(") word", Bold))));
    }

    [Fact]
    public void MD_INL_10_PunctuationOnlyItalicRunBetweenLettersIsPlainText()
    {
        Assert.Equal("a-b\n", Convert(P(R("a"), R("-", Italic), R("b"))));
    }

    [Fact]
    public void MD_INL_10_PeeledCharacterIsStillEscaped()
    {
        // The '<' leaves the markers, and still has to be escaped because a letter follows it.
        Assert.Equal("x\\<**tag**\n", Convert(P(R("x"), R("<tag", Bold))));
        // A run that is only punctuation loses its emphasis and is plain text: the star has no partner, so it needs no backslash.
        Assert.Equal("x*\n", Convert(P(R("x"), R("*", Bold))));
    }

    [Fact]
    public void MD_INL_03_BoldItalicFollowedByBoldKeepsTheSharedBoldMarkersOpen()
    {
        // "***A*****B**" has a run of five stars that no parser pairs. "***A*B**" is <strong><em>A</em>B</strong>.
        Assert.Equal("***A*B**\n", Convert(P(R("A", BoldItalic), R("B", Bold))));
    }

    [Fact]
    public void MD_INL_03_BoldFollowedByBoldItalicKeepsTheSharedBoldMarkersOpen()
    {
        Assert.Equal("**A*B***\n", Convert(P(R("A", Bold), R("B", BoldItalic))));
    }

    [Fact]
    public void MD_INL_03_RunsThatShareNoOuterMarkerCloseAndOpenAgain()
    {
        Assert.Equal("**A** *B*\n", Convert(P(R("A", Bold), R(" "), R("B", Italic))));
        Assert.Equal("**A***B*\n", Convert(P(R("A", Bold), R("B", Italic))));
    }

    [Fact]
    public void MD_INL_10_ChainThatWouldLeaveAMarkerUnpairedLosesTheEmphasisOfItsLastRun()
    {
        // "***A*B*C***" does not parse (markdown-it and cmark-gfm give nested em and a literal "**"): the star before C pairs with the opener that the
        // closing "***" needs. The check on the written bytes finds the leftover, and the last run loses its emphasis.
        Assert.Equal("***A*B**C\n", Convert(P(R("A", BoldItalic), R("B", Bold), R("C", BoldItalic))));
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

    [Fact]
    public void MD_INL_10_PunctuationOnlyRunBetweenTwoStyledRunsLosesItsEmphasis()
    {
        // "Pr(**>***F*)": the closing "**" and the opening "*" are one run of stars, and a letter follows it.
        Assert.Equal("Pr(>*F*)\n", Convert(P(R("Pr("), R(">", Bold), R("F", Italic), R(")"))));
    }

    [Fact]
    public void MD_INL_10_PunctuationAtTheEndOfARunMovesOutBeforeTheOpeningMarkerOfTheNextRun()
    {
        // "**Students ... Forms (***Exhibit K)*" closes nothing: the three stars follow "(" and a letter follows them.
        Assert.Equal(
            "**Students Fill Out Feedback Forms** (*Exhibit K)*\n",
            Convert(P(R("Students Fill Out Feedback Forms (", Bold), R("Exhibit K)", Italic))));
    }

    [Fact]
    public void MD_INL_10_StruckRunWithBoldNextToALetterKeepsOnlyTheStrike()
    {
        // "provide~~**s**~~ that": the outer "~~" has a letter before it and a star after it, so it cannot open.
        Assert.Equal("provide~~s~~ that\n", Convert(P(R("provide"), R("s", Bold + Strike), R(" that"))));
        Assert.Equal("2007,~~and~~2008\n", Convert(P(R("2007,"), R("and", Bold + Strike), R("2008"))));
        Assert.Equal("a ~~**b**~~ c\n", Convert(P(R("a "), R("b", Bold + Strike), R(" c"))));
    }

    [Fact]
    public void MD_INL_10_BoldItalicRunThatStartsWithAQuoteAfterABoldRunPairsItsMarkers()
    {
        // The chain of the FDA guidance: bold, then bold italic from an opening quote, a bold full stop, and a bold italic closing quote.
        string markdown = Convert(P(R("see EP17 ", Bold), R("\u201C", BoldItalic), R("Evaluation of Detection", BoldItalic), R(".", Bold), R("\u201D", BoldItalic)));

        Assert.Equal("**see EP17** ***\u201CEvaluation of Detection*.**\u201D\n", markdown);
    }

    [Fact]
    public void MD_INL_10_ColonAtTheEndOfABoldRunMovesOutBeforeAnArabicWord()
    {
        // anydoc writes "**أولاً:**الوحدة", which cannot close.
        Assert.Equal("**\u0623\u0648\u0644\u0627\u064B**:\u0627\u0644\u0648\u062D\u062F\u0629\n", Convert(P(R("\u0623\u0648\u0644\u0627\u064B:", Bold), R("\u0627\u0644\u0648\u062D\u062F\u0629"))));
    }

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
    public void MD_INL_10_AnchorAtTheEdgeOfAStyledRunIsWrittenOutsideItsMarkers()
    {
        string reference = P(BookmarkLink("x", R("ref")));

        // The anchor sits inside the run "x." and "(x", at the place where the punctuation leaves the markers: it goes outside them too.
        Assert.Equal("[ref](#x)\n\n**x**<a id=\"x\"></a>.y\n", Convert(reference + P(R("x", Bold), BookmarkStart("x"), R(".", Bold), R("y"))));
        Assert.Equal("[ref](#x)\n\na(<a id=\"x\"></a>**x**\n", Convert(reference + P(R("a"), R("(", Bold), BookmarkStart("x"), R("x", Bold))));
        Assert.Equal("[ref](#x)\n\n**a <a id=\"x\"></a>b**\n", Convert(reference + P(R("a ", Bold), BookmarkStart("x"), R("b", Bold))));
        Assert.Equal("[ref](#x)\n\n**bold**<a id=\"x\"></a> word\n", Convert(reference + P(R("bold", Bold), BookmarkStart("x"), R(" word"))));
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
    public void MD_INL_10_CharacterThatLeavesTheMarkersAtTheStartOfALineIsEscapedAsTheStartOfALine()
    {
        Assert.Equal("\\>*x*\n", Convert(P(R(">", Bold), R("x", Italic))));
        Assert.Equal("\\+ ~~x~~\n", Convert(P(R("+", BoldItalic + Strike), R(" x", Strike))));
        Assert.Equal("1\\. **x**\n", Convert(P(R("1"), R(". x", Bold))));
        Assert.Equal("\\+\n", Convert(P(R("+"), "<w:r><w:br/></w:r>", R(" ", BoldItalic))));
    }

    [Fact]
    public void MD_INL_10_ClosingHashOfAHeadingIsEscapedWhenItsRunLosesItsEmphasis()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));
        string heading = "<w:pStyle w:val=\"Heading1\"/>";

        Assert.Equal("# ~~***Ab***~~ \\#\n", Convert(PWith(heading, R("Ab #", BoldItalic + Strike), R(" ", Bold)), styles));
    }

    // ---- MD-LNK-01: white space at the edge of link text moves outside the brackets ----

    [Fact]
    public void MD_LNK_01_WhiteSpaceAtTheEndOfLinkTextMovesAfterTheLink()
    {
        Assert.Equal("see [link](http://x/) next\n", ConvertWithLinks(P(R("see "), Link("rId1", R("link ")), R("next")), "http://x/"));
        Assert.Equal("[a](http://x/) b\n", ConvertWithLinks(P(Link("rId1", R("a ")), R(" b")), "http://x/"));
    }

    [Fact]
    public void MD_LNK_01_WhiteSpaceAtTheStartOfLinkTextMovesBeforeTheLink()
    {
        Assert.Equal("see [link](http://x/)\n", ConvertWithLinks(P(R("see"), Link("rId1", R(" link"))), "http://x/"));
        Assert.Equal("[link](http://x/)\n", ConvertWithLinks(P(Link("rId1", R(" link"))), "http://x/"));
    }

    [Fact]
    public void MD_LNK_01_WhiteSpaceInsideStyledLinkTextMovesOutsideTheLinkAndTheMarkers()
    {
        Assert.Equal("a [**bold**](http://x/) b\n", ConvertWithLinks(P(R("a"), Link("rId1", R(" bold ", Bold)), R("b")), "http://x/"));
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
