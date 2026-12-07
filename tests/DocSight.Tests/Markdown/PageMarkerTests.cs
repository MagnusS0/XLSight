using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.NumberingXml;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// MD-DOC-10: a page marker at each w:lastRenderedPageBreak of the main body.
public sealed class PageMarkerTests
{
    private const string Break = "<w:r><w:lastRenderedPageBreak/></w:r>";

    private static string Page(int number) => $"<!-- page {number} -->";

    private static readonly DocxMarkdownOptions s_off = new() { PageMarkers = false };

    [Fact]
    public void MD_DOC_10_BreakBeforeTheTextOfAParagraphWritesTheMarkerBetweenBlocks()
    {
        string markdown = Convert(PT("one") + P(Break, R("two")) + PT("three"));

        Assert.Equal($"one\n\n{Page(2)}\n\ntwo\n\nthree\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_BreakInTheMiddleOfAParagraphWritesTheMarkerInline()
    {
        Assert.Equal($"one {Page(2)}two\n", Convert(P(R("one "), Break, R("two"))));
    }

    [Fact]
    public void MD_DOC_10_BreakAfterLeadingSpacesStillStartsTheBlock()
    {
        Assert.Equal($"one\n\n{Page(2)}\n\ntwo\n", Convert(PT("one") + P(R("  "), Break, R("two"))));
    }

    [Fact]
    public void MD_DOC_10_FirstPageHasNoMarker()
    {
        Assert.Equal("one\n\ntwo\n", Convert(PT("one") + PT("two")));
    }

    [Fact]
    public void MD_DOC_10_PageNumberIncreasesAtEachBreak()
    {
        string body = PT("a") + P(Break, R("b")) + P(R("c "), Break, R("d")) + P(Break, R("e"));

        Assert.Equal($"a\n\n{Page(2)}\n\nb\n\nc {Page(3)}d\n\n{Page(4)}\n\ne\n", Convert(body));
    }

    [Fact]
    public void MD_DOC_10_TwoBreaksBeforeOneBlockWriteTheLastPageNumber()
    {
        string body = PT("a") + P(Break) + P(Break, R("b"));

        Assert.Equal($"a\n\n{Page(3)}\n\nb\n", Convert(body));
    }

    [Fact]
    public void MD_DOC_10_MarkerWaitsOverAnEmptyParagraph()
    {
        Assert.Equal($"a\n\n{Page(2)}\n\nb\n", Convert(PT("a") + P(Break) + PT("b")));
    }

    [Fact]
    public void MD_DOC_10_BreakAtTheEndOfTheDocumentWritesNothing()
    {
        Assert.Equal("a\n", Convert(PT("a") + P(Break)));
    }

    [Fact]
    public void MD_DOC_10_MarkerBeforeAHeadingStaysOutsideTheHeadingLine()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));
        string markdown = Convert(PT("a") + PWith("<w:pStyle w:val=\"Heading1\"/>", Break, R("Title")), styles);

        Assert.Equal($"a\n\n{Page(2)}\n\n# Title\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_MarkerBeforeAListItemStaysOutsideTheItem()
    {
        string item = PWith(NumPr(2, 0), Break, R("second"));
        string markdown = Convert(PWith(NumPr(2, 0), R("first")) + item, numbering: BulletAndDecimal());

        Assert.Equal($"1. first\n\n{Page(2)}\n\n2. second\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_MarkerBeforeATableStaysOutsideTheTable()
    {
        string markdown = Convert(PT("a") + P(Break) + Table(Row("x", "y"), Row("1", "2")));

        Assert.Equal($"a\n\n{Page(2)}\n\n| x | y |\n| --- | --- |\n| 1 | 2 |\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_MarkerAfterATableGoesOnALineOfItsOwn()
    {
        string markdown = Convert(Table(Row("x", "y"), Row("1", "2")) + P(Break, R("* star"), "<w:r><w:tab/><w:t>text</w:t></w:r>"));

        Assert.Equal($"| x | y |\n| --- | --- |\n| 1 | 2 |\n\n{Page(2)}\n\n\\* star text\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_MarkerInALayoutTableDoesNotChangeTheEscapingOfTheText()
    {
        string markdown = Convert(Table(Tr(Tc(P(Break, R("* star"))))));

        Assert.Equal($"{Page(2)}\n\n\\* star\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_BreakInATableCellWritesTheMarkerInsideTheCell()
    {
        string table = Table(Row("head", "other"), Tr(Tc(P(Break, R("cell"))), Cell("next")));

        Assert.Equal($"| head | other |\n| --- | --- |\n| {Page(2)}cell | next |\n", Convert(table));
    }

    [Fact]
    public void MD_DOC_10_MarkerInAHeaderRowKeepsTheRowSyntax()
    {
        string table = Table(Tr(Tc(P(R("head "), Break, R("one"))), Cell("two")), Row("1", "2"));

        Assert.Equal($"| head {Page(2)}one | two |\n| --- | --- |\n| 1 | 2 |\n", Convert(table));
    }

    [Fact]
    public void MD_DOC_10_MarkerBetweenEmphasisedRunsDoesNotBreakThePairing()
    {
        string markdown = Convert(P(R("bold ", "<w:b/>"), Break, R("text", "<w:b/>")));

        Assert.Equal($"**bold {Page(2)}text**\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_MarkerAtTheEdgeOfEmphasisStaysOutsideTheMarkers()
    {
        string markdown = Convert(P(R("plain "), Break, R("bold", "<w:b/>")));

        Assert.Equal($"plain {Page(2)}**bold**\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_BreakInATextBoxIsNotCounted()
    {
        string markdown = Convert(PT("a") + P(R("b "), StoryHarness.Box(P(Break, R("inside")))) + P(Break, R("c")));

        Assert.Equal($"a\n\nb\n\ninside\n\n{Page(2)}\n\nc\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_BreakInAFootnoteIsNotCounted()
    {
        string body = PT("a") + P(R("b"), FootnoteRef(1)) + P(Break, R("c"));
        byte[] docx = DocxWithNotes(body, Footnotes(Note("1", P(Break, R("note")))));

        Assert.Equal($"a\n\nb[^1]\n\n{Page(2)}\n\nc\n\n[^1]: note\n", Convert(docx));
    }

    [Fact]
    public void MD_DOC_10_BreakInADeletedRunIsNotCounted()
    {
        string deleted = $"<w:del w:id=\"1\" w:author=\"a\">{Break}<w:r><w:delText>gone</w:delText></w:r></w:del>";

        Assert.Equal("a b\n", Convert(P(R("a "), deleted, R("b"))));
    }

    [Fact]
    public void MD_DOC_10_BreakInAnInsertedRunIsCounted()
    {
        string inserted = $"<w:ins w:id=\"1\" w:author=\"a\">{Break}<w:r><w:t>new</w:t></w:r></w:ins>";

        Assert.Equal($"a\n\n{Page(2)}\n\nnew\n", Convert(PT("a") + P(inserted)));
    }

    [Fact]
    public void MD_DOC_10_BreakInHiddenTextIsCounted()
    {
        string hidden = "<w:r><w:rPr><w:vanish/></w:rPr><w:lastRenderedPageBreak/><w:t>secret</w:t></w:r>";

        Assert.Equal($"a\n\n{Page(2)}\n\nb\n", Convert(PT("a") + P(hidden, R("b"))));
    }

    [Fact]
    public void MD_DOC_10_ExplicitPageBreakWithoutARenderedBreakWritesNoMarker()
    {
        string markdown = Convert(P(R("a "), "<w:r><w:br w:type=\"page\"/></w:r>", R("b")));

        Assert.Equal("a b\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_ExplicitPageBreakIsNotCountedBesideTheRenderedBreak()
    {
        string markdown = Convert(PT("a") + P("<w:r><w:br w:type=\"page\"/></w:r>") + P(Break, R("b")));

        Assert.Equal($"a\n\n{Page(2)}\n\nb\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_OptionOffWritesNoMarker()
    {
        string body = PT("a") + P(Break, R("b")) + P(R("c "), Break, R("d"));

        Assert.Equal("a\n\nb\n\nc d\n", Convert(Docx(body), s_off));
    }

    [Fact]
    public void MD_DOC_10_MarkerIsNotABlockOfTheOrdinal()
    {
        var observer = new RecordingObserver();
        Convert(Docx(PT("a") + P(Break, R("b"))), Options(observer: observer));

        Assert.Equal([0, 1], observer.Ordinals);
    }

    [Fact]
    public void MD_DOC_10_MarkerEndsTheListThatItInterrupts()
    {
        string markdown = Convert(PWith(NumPr(1, 0), R("a")) + PWith(NumPr(1, 0), Break, R("b")) + PWith(NumPr(1, 0), R("c")), numbering: BulletAndDecimal());

        Assert.Equal($"- a\n\n{Page(2)}\n\n- b\n- c\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_TruncationCanFallAfterTheMarkerAndKeepsTheOutputWithinTheLimit()
    {
        string body = PT("first") + P(Break, R("second block of text"));
        string markdown = Convert(Docx(body), Options(maxOutputBytes: 120));

        Assert.True(markdown.Length <= 120);
    }

    private sealed class RecordingObserver : DocSight.Internal.Diagnostics.IBlockObserver
    {
        public List<int> Ordinals { get; } = [];

        public void OnBlock(int ordinal, DocSight.Internal.Diagnostics.BlockKind kind, long offset) => Ordinals.Add(ordinal);
    }
}
