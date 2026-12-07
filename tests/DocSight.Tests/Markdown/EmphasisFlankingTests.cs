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
        Assert.Equal("x\\*\n", Convert(P(R("x"), R("*", Bold))));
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
    public void MD_INL_03_SharedMarkersStayOpenAcrossAThreeRunChain()
    {
        Assert.Equal("***A*B*C***\n", Convert(P(R("A", BoldItalic), R("B", Bold), R("C", BoldItalic))));
    }

    [Fact]
    public void MD_INL_10_EmphasisStaysTheSameAcrossPieces()
    {
        string text = string.Join(' ', Enumerable.Repeat("alpha", 30));
        var limits = new DocSight.Internal.Package.DocxLimits { ParagraphBufferBytes = 40 };

        string markdown = Convert(Docx(P(R(text, Bold), R(".", Bold), R("tail"))), options: Options(limits));

        Assert.DoesNotContain("***", markdown, StringComparison.Ordinal);
    }
}
