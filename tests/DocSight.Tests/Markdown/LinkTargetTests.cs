using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// MD-LNK-04: a bookmark gets an anchor only when an internal link that showed text has ended before it. The decision uses the read order only.
public sealed partial class LinkTargetTests
{
    private static string Mark(string name, int id = 1) => BookmarkStart(name, id);

    private static string Footnotes(params string[] notes) => NotesXml.Footnotes(Separators() + string.Concat(notes));

    private static string Endnotes(params string[] notes) => NotesXml.Endnotes(Separators(endnote: true) + string.Concat(notes));

    [GeneratedRegex("<a id=\"(?<id>[^\"]*)\"></a>", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AnchorPattern();

    [GeneratedRegex(@"\]\(#n\d\)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LinkToNumberedNamePattern();

    private static string[] Anchors(string markdown) => [.. AnchorPattern().Matches(markdown).Select(static m => m.Groups["id"].Value)];

    private static (string Markdown, string[] Sidecar) WithSidecar(byte[] docx, DocxLimits? limits = null) => ConvertWithStats(docx, limits);

    // ---- Forward and backward links ----

    [Fact]
    public void MD_LNK_04_LinkThatEndedBeforeTheBookmarkWritesTheAnchor()
    {
        string markdown = Convert(P(BookmarkLink("t", R("go"))) + P(R("x "), Mark("t"), R("target")));

        Assert.Equal("[go](#t)\n\nx <a id=\"t\"></a>target\n", markdown);
    }

    [Fact]
    public void MD_LNK_04_LinkAfterTheBookmarkIsPlainTextAndTheBookmarkGetsNoAnchor()
    {
        string markdown = Convert(P(R("x "), Mark("t"), R("target")) + P(BookmarkLink("t", R("go"))));

        Assert.Equal("x target\n\ngo\n", markdown);
    }

    [Fact]
    public void MD_LNK_04_LinkToAnUnknownNameStaysALink()
    {
        Assert.Equal("[go](#nowhere)\n\nx\n", Convert(P(BookmarkLink("nowhere", R("go"))) + PT("x")));
    }

    [Fact]
    public void MD_LNK_04_BookmarkNoLinkNamesGetsNoAnchor()
    {
        Assert.Equal("x target\n", Convert(P(R("x "), Mark("lonely"), R("target"))));
    }

    [Fact]
    public void MD_LNK_04_OneLinkAnchorsEveryBookmarkWithThatName()
    {
        string markdown = Convert(RefTo("d") + P(R("a "), Mark("d", 1), R("b ")) + P(R("c "), Mark("d", 2), R("e")));

        Assert.Equal(RefToLine("d") + "a <a id=\"d\"></a>b\n\nc <a id=\"d\"></a>e\n", markdown);
    }

    [Fact]
    public void MD_LNK_04_BookmarkOfWordAndOfTheTableOfContentsNeedNoSpecialCase()
    {
        // _GoBack and _Toc names are ordinary names: a link from the body to one of them gets its anchor, and without a link they get none.
        string body = P(BookmarkLink("_Toc7", R("see"))) + P(Mark("_Toc7"), R("Head")) + P(Mark("_GoBack", 2), R("tail"));

        Assert.Equal("[see](#_Toc7)\n\n<a id=\"_Toc7\"></a>Head\n\ntail\n", Convert(body));
    }

    [Fact]
    public void MD_LNK_04_FieldLinkNamesTheBookmarkWhenItsResultEnds()
    {
        string body = P(Field("HYPERLINK \\l \"fld\"", R("go"))) + P(Mark("fld"), R("target"));

        Assert.Equal("[go](#fld)\n\n<a id=\"fld\"></a>target\n", Convert(body));
    }

    [Fact]
    public void MD_LNK_04_FieldLinkThatTheParagraphEndsStillNamesTheBookmark()
    {
        string body = "<w:p>" + FldBegin + FldInstr("HYPERLINK \\l \"open\"") + FldSeparate + R("go") + "</w:p>" + P(Mark("open"), R("target"));

        Assert.Equal("[go](#open)\n\n<a id=\"open\"></a>target\n", Convert(body));
    }

    [Fact]
    public void MD_LNK_04_FragmentOfAnExternalLinkIsNoBookmarkName()
    {
        string markdown = ConvertWithLinks(P(LinkWith("rId1", " w:anchor=\"frag\"", R("t"))) + P(Mark("frag"), R("x")), "file.docx");

        Assert.Equal("[t](file.docx#frag)\n\nx\n", markdown);
    }

    [Fact]
    public void MD_LNK_04_BookmarkInsideItsOwnLinkTextGetsNoAnchorAndLaterLinksToItAreText()
    {
        string body = P(BookmarkLink("t", Mark("t") + R("go"))) + P(BookmarkLink("t", R("again")));

        Assert.Equal("[go](#t)\n\nagain\n", Convert(body));
    }

    // ---- Links that do not count ----

    [Fact]
    public void MD_LNK_04_LinkWithEmptyOrWhiteSpaceTextDoesNotCount()
    {
        string body = P(BookmarkLink("e1", "")) + P(BookmarkLink("e2", R("  "))) + P(Mark("e1", 1), Mark("e2", 2), R("target"));

        Assert.Equal("target\n", Convert(body));
    }

    [Fact]
    public void MD_LNK_04_LinkWithOnlyHiddenTextDoesNotCount()
    {
        string body = P(R("a "), BookmarkLink("h", R("hidden", "<w:vanish/>"))) + P(Mark("h"), R("target"));

        Assert.Equal("a\n\ntarget\n", Convert(body));
    }

    [Fact]
    public void MD_LNK_04_LinkWithOnlyANoteReferenceDoesNotCount()
    {
        byte[] docx = DocxWithNotes(P(BookmarkLink("n", FootnoteRef(1))) + P(Mark("n"), R("target")), Footnotes(TextNote(1, "note")));

        Assert.Equal("[^1]\n\ntarget\n\n[^1]: note\n", Convert(docx));
    }

    [Fact]
    public void MD_LNK_04_LinkInsideTheTextOfAnotherLinkDoesNotCountButTheOuterLinkDoes()
    {
        string body = P(BookmarkLink("outer", R("a ") + BookmarkLink("inner", R("b")))) + P(Mark("inner", 1), R("x ")) + P(Mark("outer", 2), R("y"));

        Assert.Equal("[a b](#outer)\n\nx\n\n<a id=\"outer\"></a>y\n", Convert(body));
    }

    [Fact]
    public void MD_LNK_04_LinkInACodeParagraphDoesNotCount()
    {
        string body = CodeTests.C(R("see "), BookmarkLink("c", R("code link"))) + P(Mark("c"), R("target"));

        Assert.Equal("```\nsee code link\n```\n\ntarget\n", Md.Convert(body, CodeTests.s_styles));
    }

    [Fact]
    public void MD_LNK_04_LinkInATableOfContentsCountsAndAnchorsTheHeadingAfterIt()
    {
        string entry = P(Field("HYPERLINK \\l \"_Toc9\"", R("Entry"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc9 \\h", R("8"))));
        string body = "<w:p>" + FldBegin + FldInstr("TOC \\o \"1-3\"") + FldSeparate + "</w:p>" + entry + "<w:p>" + FldEnd + "</w:p>" + P(Mark("_Toc9"), R("Head"));

        Assert.Equal("[Entry 8](#_Toc9)\n\n<a id=\"_Toc9\"></a>Head\n", Convert(body));
    }

    // ---- Notes ----

    [Fact]
    public void MD_LNK_04_LinkInANoteToABodyBookmarkIsTextBecauseTheBodyWasReadFirst()
    {
        // The probe reads the notes before the body and records no link: the body bookmark gets no anchor, and the link in the note is text.
        string body = P(R("a "), Mark("bm"), R("b"), FootnoteRef(1));
        byte[] docx = DocxWithNotes(body, Footnotes(Note("1", P(BookmarkLink("bm", R("go"))))));

        Assert.Equal("a b[^1]\n\n[^1]: go\n", Convert(docx));
    }

    [Fact]
    public void MD_LNK_04_LinkInTheBodyToABookmarkInANoteWritesTheAnchorInTheDefinition()
    {
        byte[] docx = DocxWithNotes(P(BookmarkLink("nb", R("see")), FootnoteRef(1)), Footnotes(Note("1", P(Mark("nb"), R("text")))));

        Assert.Equal("[see](#nb)[^1]\n\n[^1]: <a id=\"nb\"></a>text\n", Convert(docx));
    }

    [Fact]
    public void MD_LNK_04_LinksInNotesCountInTheOrderOfTheSecondPass()
    {
        byte[] forward = DocxWithNotes(
            P(R("a"), FootnoteRef(1), FootnoteRef(2)),
            Footnotes(Note("1", P(R("text "), BookmarkLink("late", R("l")))), Note("2", P(Mark("late"), R("target")))));
        byte[] backward = DocxWithNotes(
            P(R("a"), FootnoteRef(1), FootnoteRef(2)),
            Footnotes(Note("1", P(Mark("early"), R("target"))), Note("2", P(BookmarkLink("early", R("l"))))));

        Assert.Equal("a[^1][^2]\n\n[^1]: text [l](#late)\n\n[^2]: <a id=\"late\"></a>target\n", Convert(forward));
        Assert.Equal("a[^1][^2]\n\n[^1]: target\n\n[^2]: l\n", Convert(backward));
    }

    [Fact]
    public void MD_LNK_04_LinkInANoteThatIsReadOnlyForTheReportNamesNothing()
    {
        // Footnote 2 is referenced from hidden text only, so it is dropped and read for the report (a recorder is attached). Its link marks nothing,
        // and the endnote that is read after it gets no anchor. The Markdown is the same without a recorder.
        string body = P(R("a"), FootnoteRef(2, "<w:vanish/>"), EndnoteRef(1));
        byte[] docx = DocxWithNotes(
            body,
            Footnotes(Note("2", P(R("dropped "), BookmarkLink("eb", R("l"))))),
            Endnotes(Note("1", P(Mark("eb"), R("target")), endnote: true)));

        (string withRecorder, _) = WithSidecar(docx);

        Assert.Equal("a[^1]\n\n[^1]: target\n", withRecorder);
        Assert.Equal(withRecorder, Convert(docx));
    }

    // ---- Text boxes ----

    [Fact]
    public void MD_LNK_04_LinkBeforeATextBoxAnchorsTheBookmarkInTheBox()
    {
        string body = P(BookmarkLink("bx", R("see"))) + P(R("host "), Box(P(R("in "), Mark("bx"), R("box"))));

        Assert.Equal("[see](#bx)\n\nhost\n\nin <a id=\"bx\"></a>box\n", Output(body));
    }

    [Fact]
    public void MD_LNK_04_LinkAfterATextBoxToItsBookmarkIsText()
    {
        string body = P(R("host "), Box(P(R("in "), Mark("bx"), R("box")))) + P(BookmarkLink("bx", R("see")));

        Assert.Equal("host\n\nin box\n\nsee\n", Output(body));
    }

    [Fact]
    public void MD_LNK_04_LinkInATextBoxNamesABookmarkOfTheBodyThatFollows()
    {
        string body = P(R("host "), Box(P(BookmarkLink("after", R("l"))))) + P(Mark("after"), R("target"));

        Assert.Equal("host\n\n[l](#after)\n\n<a id=\"after\"></a>target\n", Output(body));
    }

    [Fact]
    public void MD_LNK_04_LinkInATextBoxToAnEarlierBookmarkOfTheBodyIsText()
    {
        string body = P(Mark("before"), R("target ")) + P(R("host "), Box(P(BookmarkLink("before", R("l")))));

        Assert.Equal("target\n\nhost\n\nl\n", Output(body));
    }

    // ---- Names ----

    [Fact]
    public void MD_LNK_04_NameWithEntitiesAndNonAsciiCharactersMatchesAndTheFragmentIsPercentEncoded()
    {
        // The XML text of the name decodes to a&b|\u00E9 c in the link and in the bookmark.
        const string Raw = "a&amp;b|\u00E9 c";
        string link = "<w:p><w:hyperlink w:anchor=\"" + Raw + "\">" + R("go") + "</w:hyperlink></w:p>";

        Assert.Equal("[go](#a%26b%7C%C3%A9%20c)\n\n<a id=\"a&amp;b|\u00E9 c\"></a>t\n", Convert(link + P(Mark(Raw), R("t"))));
    }

    [Fact]
    public void MD_LNK_04_AnchorNameWithAPipeIsAnEntityInATableCellAndPlainOutsideIt()
    {
        string link = P(BookmarkLink("p|q", R("go")));
        string inCell = Convert(link + Table(Tr(Tc(P(R("a "), Mark("p|q"), R("b"))), Cell("x"))));
        string outside = Convert(link + P(R("a "), Mark("p|q"), R("b")));

        Assert.Contains("<a id=\"p&#124;q\"></a>b", inCell, StringComparison.Ordinal);
        Assert.DoesNotContain("<a id=\"p|q\">", inCell, StringComparison.Ordinal);
        Assert.Equal("[go](#p%7Cq)\n\na <a id=\"p|q\"></a>b\n", outside);
    }

    [Fact]
    public void MD_LNK_04_PercentSignInANameIsAPercentSignInTheAnchorAndPercent25InTheFragment()
    {
        string markdown = Convert(P(BookmarkLink("a%20b", R("go"))) + P(R("x "), Mark("a%20b"), R("y")));

        Assert.Equal("[go](#a%2520b)\n\nx <a id=\"a%20b\"></a>y\n", markdown);
    }

    [Fact]
    public void MD_LNK_04_BookmarkOutsideAParagraphGetsItsAnchorInTheHeadingThatFollows()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));
        string body = P(BookmarkLink("h", R("a")), BookmarkLink("l", R("b"))) + Mark("l", 2) + PWith("<w:pStyle w:val=\"Heading1\"/>", Mark("h", 1), R("Title"));

        Assert.Equal("[a](#h)[b](#l)\n\n# <a id=\"l\"></a><a id=\"h\"></a>Title\n", Convert(body, styles));
    }

    // ---- The table ----

    [Fact]
    public void MD_LNK_04_FullTableRecordsNoNewNameAndLinksToThemStayLinksWithoutAnchors()
    {
        const int Cap = 3;
        var limits = new DocxLimits { MaxLinkTargets = Cap };
        string links = string.Concat(Enumerable.Range(1, 5).Select(static i => P(BookmarkLink("n" + i.ToString(CultureInfo.InvariantCulture), R("l" + i.ToString(CultureInfo.InvariantCulture))))));
        string marks = string.Concat(Enumerable.Range(1, 5).Select(static i => P(Mark("n" + i.ToString(CultureInfo.InvariantCulture), i), R("t" + i.ToString(CultureInfo.InvariantCulture)))));

        (string markdown, string[] sidecar) = WithSidecar(Docx(links + marks), limits);

        Assert.Equal(["n1", "n2", "n3"], Anchors(markdown));
        Assert.Equal(5, LinkToNumberedNamePattern().Count(markdown));
        Assert.Contains(sidecar, static l => l.Contains("\"feature\":\"link_targets\"", StringComparison.Ordinal) && l.Contains("MD-LIM-01", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_LNK_04_PassedNamesFillTheTableAndALinkToAnUnrecordedBookmarkStaysALink()
    {
        var limits = new DocxLimits { MaxLinkTargets = 2 };
        string body = P(Mark("p1", 1), R("a")) + P(Mark("p2", 2), R("b")) + P(Mark("p3", 3), R("c")) + P(BookmarkLink("p1", R("l1"))) + P(BookmarkLink("p3", R("l3")));

        string markdown = Md.Convert(Docx(body), Options(limits));

        Assert.Equal("a\n\nb\n\nc\n\nl1\n\n[l3](#p3)\n", markdown);
    }

    [Fact]
    public void MD_LNK_04_DefaultTableHoldsEightThousandOneHundredNinetyTwoNames()
    {
        const int Names = 8193;
        var body = new StringBuilder();
        for (int i = 0; i < Names; i++)
        {
            body.Append(P(BookmarkLink("n" + i.ToString(CultureInfo.InvariantCulture), R("l"))));
        }

        for (int i = 0; i < Names; i++)
        {
            body.Append(P(Mark("n" + i.ToString(CultureInfo.InvariantCulture), i), R("t")));
        }

        string markdown = Convert(body.ToString());
        string[] anchors = Anchors(markdown);

        Assert.Equal(8192, anchors.Length);
        Assert.Equal("n0", anchors[0]);
        Assert.Equal("n8191", anchors[^1]);
    }

    // ---- Sidecar ----

    [Fact]
    public void MD_LNK_04_LinkWrittenAsTextIsOneInternalLinkLessInTheSidecar()
    {
        (string markdown, string[] sidecar) = ConvertWithStats(P(Mark("t"), R("x ")) + P(BookmarkLink("t", R("go"))));

        Assert.Equal("x\n\ngo\n", markdown);
        Assert.Contains("{\"rule\":\"MD-LNK-04\",\"kind\":\"structure\",\"feature\":\"links_internal\",\"delta\":-1}", sidecar);
    }

    [Fact]
    public void MD_LNK_04_LinkOfAMergeChainThatEndsInCodeLeavesAnAnchorThatTheSidecarCounts()
    {
        const string DeletedMark = "<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>";
        string body = PWith(DeletedMark, BookmarkLink("c", R("x "))) + CodeTests.C("code") + P(Mark("c"), R("target"));

        (string markdown, string[] sidecar) = ConvertWithStats(body, CodeTests.s_styles);

        Assert.Equal("```\nx code\n```\n\n<a id=\"c\"></a>target\n", markdown);
        Assert.Contains("{\"rule\":\"MD-LNK-04\",\"kind\":\"structure\",\"feature\":\"anchors\",\"delta\":1}", sidecar);
    }

    [Fact]
    public void MD_LNK_04_RecorderChangesNothingInTheMarkdown()
    {
        string body = RefTo("a") + P(R("one "), Mark("a", 1), R("two ")) + P(Mark("b", 2), R("x ")) + P(BookmarkLink("b", R("back")));
        byte[] docx = Docx(body);

        (string withRecorder, _) = WithSidecar(docx);

        Assert.Equal(Convert(docx), withRecorder);
    }

    // ---- Invariance and truncation ----

    private static string[] InvarianceFixtures() =>
    [
        RefTo("a") + P(R("one "), Mark("a", 1), R("two")) + P(Mark("b", 2), R("x ")) + P(BookmarkLink("b", R("back"))),
        P(BookmarkLink("long", R(string.Join(' ', Enumerable.Repeat("link text that is longer than a tiny buffer", 4))))) + P(R("pre "), Mark("long"), R("post")),
        P(R(string.Join(' ', Enumerable.Repeat("filler words", 30))), BookmarkLink("far", R("link"))) + P(R(string.Join(' ', Enumerable.Repeat("more filler", 30))), Mark("far"), R("target")),
        P(Field("HYPERLINK \\l \"f\"", R("field text that is long enough to split "), R("again and again"))) + P(Mark("f"), R("target")),
    ];

    public static TheoryData<int> FixtureIndexes() => [0, 1, 2, 3];

    [Theory]
    [MemberData(nameof(FixtureIndexes))]
    public void MD_LNK_04_ReadSizeChangesNeitherTheMarkdownNorTheSidecar(int index)
    {
        string body = InvarianceFixtures()[index];
        (string Markdown, string[] Sidecar) reference = ConvertWithStats(Docx(body));

        foreach (int readSize in new[] { 1, 7, 64, 257 })
        {
            (string Markdown, string[] Sidecar) actual = ConvertWithStats(Docx(body), new DocxLimits { LexerReadSize = readSize });
            Assert.Equal(reference.Markdown, actual.Markdown);
            Assert.Equal(reference.Sidecar, actual.Sidecar);
        }
    }

    [Theory]
    [MemberData(nameof(FixtureIndexes))]
    public void MD_LNK_04_ParagraphBufferSizeChangesNoAnchorAndNoLinkThatBecameText(int index)
    {
        string body = InvarianceFixtures()[index];
        string reference = Md.Convert(Docx(body), Options(new DocxLimits()));

        foreach (int bufferBytes in new[] { 16, 32, 100 })
        {
            string small = Md.Convert(Docx(body), Options(new DocxLimits { ParagraphBufferBytes = bufferBytes }));
            Assert.Equal(Anchors(reference), Anchors(small));
            Assert.Equal(reference.Contains("](#", StringComparison.Ordinal), small.Contains("](#", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void MD_LNK_04_TruncationCutsTheOutputAtABlockAndNeverChangesAnAnchorBeforeTheCut()
    {
        byte[] docx = Docx(InvarianceFixtures()[0] + P(BookmarkLink("c", R("go"))) + P(R("tail "), Mark("c", 3), R("end")));
        string full = Encoding.UTF8.GetString(TruncationTests.Run(docx, long.MaxValue).Bytes);

        Assert.Contains("<a id=\"a\"></a>", full, StringComparison.Ordinal);
        Assert.Contains("<a id=\"c\"></a>", full, StringComparison.Ordinal);
        for (long limit = 0; limit <= full.Length + 80; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = TruncationTests.Run(docx, limit);
            TruncationTests.AssertCutAtFlushUnit(full, limit, bytes, result);
        }
    }

    // ---- Notes of a recorder-free run and the sidecar of a dropped link ----

    [Fact]
    public void MD_LNK_04_RecorderlessReadWritesTheSameAnchorsAsARecordedRead()
    {
        byte[] docx = DocxWithNotes(
            P(BookmarkLink("nb", R("see")), FootnoteRef(1)),
            Footnotes(Note("1", P(Mark("nb"), R("text")))));
        using var sidecar = new MemoryStream();
        string recorded;
        using (var recorder = new DeviationRecorder(sidecar))
        {
            recorded = Convert(docx, Options(deviations: recorder));
        }

        Assert.Equal(Convert(docx), recorded);
    }
}
