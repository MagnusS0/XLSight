using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.StoryXml;

namespace DocSight.Tests.Markdown;

/// <summary>The comment markers and the comment list that <see cref="DocxMarkdownOptions.IncludeComments"/> writes (MD-NOTE-04, MD-NOTE-05).</summary>
public sealed class CommentTests
{
    private static string List(params string[] items) => "<!-- comments -->\n\n" + string.Join("\n\n", items) + "\n\n<!-- /comments -->\n";

    [Fact]
    public void MD_DOC_05_CommentsAreNotWrittenByDefault()
    {
        byte[] docx = StoryXml.Docx(P(Commented(1, R("Text"))), C(CommentsPart(Comment(1, "Ann", PT("Check this")))));

        Assert.Equal("Text\n", Md.Convert(docx));
    }

    [Fact]
    public void MD_NOTE_04_MarkerGoesAtTheReferenceAndTheListComesLast()
    {
        byte[] docx = StoryXml.Docx(P(R("Some "), Commented(1, R("text")), R(" here.")), C(CommentsPart(Comment(1, "Ann Lee", PT("Check this")))));

        Assert.Equal("Some text<!-- comment 1 --> here.\n\n" + List("- Comment 1 (Ann Lee): Check this"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_04_NumbersFollowTheMarkersAndTheListFollowsTheFile()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(7, R("first")), R(" and "), Commented(3, R("second"))),
            C(CommentsPart(Comment(3, "Bo", PT("On second")), Comment(7, "Ann", PT("On first")))));

        Assert.Equal(
            "first<!-- comment 1 --> and second<!-- comment 2 -->\n\n" + List("- Comment 2 (Bo): On second", "- Comment 1 (Ann): On first"),
            StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_04_AnchorInHiddenTextOrADeletedRowDropsTheComment()
    {
        byte[] docx = StoryXml.Docx(
            P(R("Shown"), Ref(1, "<w:vanish/>"), R(" text"), Ref(3)) + Tbl.Table(Tbl.TrWith(Tbl.DeletedRow, Tbl.Tc(P(R("gone"), Ref(2)))), Tbl.Row("y"))
                + P(R("Box"), StoryHarness.HiddenBox(P(R("hidden box"), Ref(4)))),
            C(CommentsPart(Comment(1, "Ann", PT("Hidden")), Comment(2, "Bo", PT("Deleted")), Comment(3, "Cy", PT("Kept")), Comment(4, "Di", PT("Boxed")))));

        Assert.Equal("Shown text<!-- comment 1 -->\n\n|  |\n| --- |\n| y |\n\nBox\n\n" + List("- Comment 1 (Cy): Kept"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_04_AnchorInATrackedDeletionIsNotReadSoTheCommentCountsAsUnreferenced()
    {
        byte[] docx = StoryXml.Docx(
            P(R("Kept"), "<w:del w:id=\"9\" w:author=\"X\">" + Ref(1) + "</w:del>"),
            C(CommentsPart(Comment(1, "Ann", PT("On deleted text")))));

        Assert.Equal("Kept\n\n" + List("- Comment 1 (Ann): On deleted text"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_04_BlankCommentHasNoMarkerAndNoItem()
    {
        byte[] docx = StoryXml.Docx(P(Commented(1, R("Text"))), C(CommentsPart(Comment(1, "Ann", "<w:p/>"))));

        Assert.Equal("Text\n", StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_04_MarkerThatStartsALineGoesOnALineOfItsOwn()
    {
        byte[] docx = StoryXml.Docx(
            P(Ref(1), R("# not a heading")) + P(R("line"), "<w:r><w:br/></w:r>", Ref(2), R("next")),
            C(CommentsPart(Comment(1, "Ann", PT("One")), Comment(2, "Bo", PT("Two")))));

        Assert.Equal(
            "<!-- comment 1 -->\n\\# not a heading\n\nline<!-- comment 2 -->\\\nnext\n\n" + List("- Comment 1 (Ann): One", "- Comment 2 (Bo): Two"),
            StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_04_MarkerAloneInAParagraphStaysOnItsLine()
    {
        byte[] docx = StoryXml.Docx(PT("Before") + P(Ref(1)), C(CommentsPart(Comment(1, "Ann", PT("Note")))));

        Assert.Equal("Before\n\n<!-- comment 1 -->\n\n" + List("- Comment 1 (Ann): Note"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_04_MarkerInLinkTextGoesAfterTheLink()
    {
        byte[] docx = StoryXml.Docx(
            P(Link("rId1", R("site"), Ref(1)), R(" end")),
            C(CommentsPart(Comment(1, "Ann", PT("Link note")))),
            Hyperlink("rId1", "https://example.com"));

        Assert.Equal("[site](https://example.com)<!-- comment 1 --> end\n\n" + List("- Comment 1 (Ann): Link note"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_04_MarkerInATableCellAndInATextBox()
    {
        byte[] docx = StoryXml.Docx(
            Tbl.Table(Tbl.Row("A", "B"), Tbl.Tr(Tbl.Tc(P(R("cell"), Ref(1))), Tbl.Cell("x"))) + P(R("Anchor "), StoryHarness.Box(P(R("boxed"), Ref(2)))),
            C(CommentsPart(Comment(1, "Ann", PT("In cell")), Comment(2, "Bo", PT("In box")))));

        Assert.Equal(
            "| A | B |\n| --- | --- |\n| cell<!-- comment 1 --> | x |\n\nAnchor\n\nboxed<!-- comment 2 -->\n\n"
                + List("- Comment 1 (Ann): In cell", "- Comment 2 (Bo): In box"),
            StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_04_CellWithOnlyAMarkerKeepsItsColumn()
    {
        byte[] docx = StoryXml.Docx(
            Tbl.Table(Tbl.Row("A", ""), Tbl.Tr(Tbl.Cell("b"), Tbl.Tc(P(Ref(1))))),
            C(CommentsPart(Comment(1, "Ann", PT("Row note")))));

        Assert.Equal("| A |  |\n| --- | --- |\n| b | <!-- comment 1 --> |\n\n" + List("- Comment 1 (Ann): Row note"), StoryXml.Convert(docx, Comments));
        Assert.Equal("| A |\n| --- |\n| b |\n", Md.Convert(docx));
    }

    [Fact]
    public void MD_NOTE_04_MarkerInACodeBlockIsDroppedAndTheCommentStaysListed()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Code", name: "Source Code"));
        byte[] docx = StoryXml.Docx(
            PWith("<w:pStyle w:val=\"Code\"/>", R("x = 1"), Ref(1)),
            null,
            null,
            styles,
            C(CommentsPart(Comment(1, "Ann", PT("Code note")))));

        Assert.Equal("```\nx = 1\n```\n\n" + List("- Comment 1 (Ann): Code note"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_05_RepliesGoUnderTheirThreadWhenCommentsExtendedGivesIt()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Text")), R(" more"), Commented(3, R("other"))),
            C(CommentsPart(
                Comment(1, "Ann", CommentParagraph("00000001", "Question")),
                Comment(2, "Bo", CommentParagraph("00000002", "Answer")),
                Comment(4, "Ann", CommentParagraph("0000000A", "Thanks")),
                Comment(3, "Cy", CommentParagraph("00000003", "Separate")))),
            X(Threads(("00000001", null), ("00000002", "00000001"), ("0000000A", "00000002"), ("00000003", null))));

        Assert.Equal(
            "Text<!-- comment 1 --> moreother<!-- comment 2 -->\n\n"
                + List("- Comment 1 (Ann): Question", "  - Comment 3 (Bo): Answer", "  - Comment 4 (Ann): Thanks", "- Comment 2 (Cy): Separate"),
            StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_05_WithoutCommentsExtendedTheListIsFlat()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Text"))),
            C(CommentsPart(Comment(1, "Ann", CommentParagraph("00000001", "Question")), Comment(2, "Bo", CommentParagraph("00000002", "Answer")))));

        Assert.Equal("Text<!-- comment 1 -->\n\n" + List("- Comment 1 (Ann): Question", "- Comment 2 (Bo): Answer"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_05_DamagedCommentsExtendedGivesAFlatList()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Text"))),
            C(CommentsPart(Comment(1, "Ann", CommentParagraph("00000001", "Question")), Comment(2, "Bo", CommentParagraph("00000002", "Answer")))),
            X("<?xml version=\"1.0\" encoding=\"utf-16\"?><w15:commentsEx><w15:commentEx w15:paraId=\"00000002\" w15:paraIdParent=\"00000001\"/></w15:commentsEx>"));

        Assert.Equal("Text<!-- comment 1 -->\n\n" + List("- Comment 1 (Ann): Question", "- Comment 2 (Bo): Answer"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_05_ThreadThatLoopsIsFlat()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Text"))),
            C(CommentsPart(Comment(1, "Ann", CommentParagraph("00000001", "One")), Comment(2, "Bo", CommentParagraph("00000002", "Two")))),
            X(Threads(("00000001", "00000002"), ("00000002", "00000001"))));

        Assert.Equal("Text<!-- comment 1 -->\n\n" + List("- Comment 1 (Ann): One", "- Comment 2 (Bo): Two"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_05_ParagraphsOfACommentAreContinuationBlocksOfItsItem()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Text"))),
            C(CommentsPart(Comment(1, "Ann", PT("First paragraph"), PT("Second paragraph")))),
            X(Threads()));

        Assert.Equal("Text<!-- comment 1 -->\n\n" + List("- Comment 1 (Ann): First paragraph\n\n  Second paragraph"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_05_AuthorIsCleanedEscapedAndCut()
    {
        string longName = new string('a', 120) + " é" + new string('b', 20);
        byte[] docx = StoryXml.Docx(
            P(Ref(1), R("x"), Ref(2), Ref(3)),
            C(CommentsPart(Comment(1, "  Ann\t*[Bot]*  <x> ", PT("One")), Comment(2, null, PT("Two")), Comment(3, longName, PT("Three")))));

        string output = StoryXml.Convert(docx, Comments);

        Assert.Contains("- Comment 1 (Ann \\*\\[Bot\\]\\* \\<x\\>): One", output, StringComparison.Ordinal);
        Assert.Contains("- Comment 2: Two", output, StringComparison.Ordinal);
        Assert.Contains("- Comment 3 (" + new string('a', 120) + " é" + new string('b', 5) + "): Three", output, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_NOTE_05_UnreferencedCommentGetsTheNextNumber()
    {
        byte[] docx = StoryXml.Docx(P(Commented(2, R("Text"))), C(CommentsPart(Comment(1, "Ann", PT("Orphan")), Comment(2, "Bo", PT("Anchored")))));

        Assert.Equal("Text<!-- comment 1 -->\n\n" + List("- Comment 2 (Ann): Orphan", "- Comment 1 (Bo): Anchored"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_05_NoteReferenceInsideACommentWritesNothing()
    {
        byte[] docx = StoryXml.Docx(
            P(R("Body"), NotesXml.FootnoteRef(1), Ref(1)),
            NotesXml.SeparatedFootnotes(NotesXml.TextNote(1, "Note"), NotesXml.TextNote(2, "Only in comment")),
            null,
            null,
            C(CommentsPart(Comment(1, "Ann", P(R("See"), NotesXml.FootnoteRef(2), Ref(1))))));

        Assert.Equal("Body[^1]<!-- comment 1 -->\n\n[^1]: Note\n\n[^2]: Only in comment\n\n" + List("- Comment 1 (Ann): See"), StoryXml.Convert(docx, Comments));
    }

    [Fact]
    public void MD_NOTE_05_OutputOrderIsHeaderBodyFooterNotesComments()
    {
        byte[] docx = StoryXml.Docx(
            P(R("Body"), NotesXml.FootnoteRef(1)),
            NotesXml.SeparatedFootnotes(NotesXml.TextNote(1, "Note")),
            null,
            null,
            H("header1.xml", Header(P(R("Head"), Ref(1)))),
            F("footer1.xml", Footer(PT("Foot"))),
            C(CommentsPart(Comment(1, "Ann", PT("On header")))));

        Assert.Equal(
            "<!-- header -->\n\nHead<!-- comment 1 -->\n\n<!-- /header -->\n\nBody[^1]\n\n<!-- footer -->\n\nFoot\n\n<!-- /footer -->\n\n[^1]: Note\n\n"
                + List("- Comment 1 (Ann): On header"),
            StoryXml.Convert(docx, Both));
    }

    [Fact]
    public void MD_NOTE_05_EachItemCountsAsOneBlock()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Text"))),
            C(CommentsPart(Comment(1, "Ann", PT("One"), PT("Two")), Comment(2, "Bo", PT("Three")))));

        Assert.Equal(3, StoryXml.Counted(docx, Comments).BlockCount);
    }

    [Fact]
    public void MD_NOTE_05_TruncationInsideTheListLeavesItsClosingLineOut()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Text")), Commented(2, R(" more"))),
            C(CommentsPart(Comment(1, "Ann", PT("Short")), Comment(2, "Bo", PT("A second comment that does not fit in the output")))));
        string kept = "Text<!-- comment 1 --> more<!-- comment 2 -->\n\n<!-- comments -->\n\n- Comment 1 (Ann): Short\n\n";
        long limit = kept.Length + TruncationTests.Notice(1000).Length;

        Assert.Equal(kept + TruncationTests.Notice(limit), StoryXml.Convert(docx, Comments, maxOutputBytes: limit));
    }

    [Fact]
    public void MD_NOTE_05_EveryOutputCapEndsAtAUnitWithTheNotice()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Text")), R(" and "), Commented(2, R("more"))),
            C(CommentsPart(Comment(1, "Ann", PT("One"), PT("Two")), Comment(2, "Bo", PT("Three")))));
        string full = StoryXml.Convert(docx, Comments);

        for (long limit = 0; limit <= full.Length + 1; limit++)
        {
            string output = StoryXml.Convert(docx, Comments, maxOutputBytes: limit);
            Assert.True(output.Length <= limit, $"limit {limit}: {output.Length} bytes");
            if (output.Length > 0 && !string.Equals(output, full, StringComparison.Ordinal))
            {
                Assert.EndsWith(TruncationTests.Notice(limit), output, StringComparison.Ordinal);
                Assert.StartsWith(output[..^TruncationTests.Notice(limit).Length], full, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void MD_NOTE_05_CommentsPartOverTheLimitFailsAfterTheBody()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Text"))),
            C(CommentsPart(Comment(1, "Ann", string.Concat(Enumerable.Repeat(PT("Comment text"), 50))))));
        var options = new DocxMarkdownOptions { IncludeComments = true, Limits = new DocxLimits { MaxMainPartBytes = 2000 } };

        (string output, DocSightException? error) = TryConvert(docx, options);

        Assert.Equal(DocSightErrorKind.LimitExceeded, error?.Kind);
        Assert.Equal("Text\n", output);
    }

    [Fact]
    public void MD_ORD_03_InputChunkSizeChangesNeitherTheMarkdownNorTheBlockCountWithComments()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Text")), R(" more"), Commented(3, R("other"))) + P(Ref(2), R("Start")),
            C(CommentsPart(
                Comment(1, "Ann", CommentParagraph("00000001", "Question"), PT("More")),
                Comment(2, "Bo", CommentParagraph("00000002", "Answer")),
                Comment(3, "Cy", CommentParagraph("00000003", "Separate")))),
            X(Threads(("00000001", null), ("00000002", "00000001"), ("00000003", null))),
            H("header1.xml", Header(PT("Head"))));
        var reference = StoryXml.Counted(docx, Both, new DocxLimits());

        foreach (int readSize in new[] { 1, 16, 64, 257 })
        {
            Assert.Equal(reference, StoryXml.Counted(docx, Both, new DocxLimits { LexerReadSize = readSize }));
        }
    }
}
