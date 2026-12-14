using System.Globalization;
using System.Text;
using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// The comments of a slide, written with IncludeComments: PS-CMT-01 to PS-CMT-05 and PS-EXC-09. The parts are built in code.
public sealed class CommentTests
{
    private const string LegacyType = Pml.RelationshipNamespace + "/comments";
    private const string ModernType = "http://schemas.microsoft.com/office/2018/10/relationships/comments";
    private const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string ThreadUri = "{C676402C-5697-4E1C-873F-D02D1690AC5C}";
    private const string Notice = "> **[PptSight: slide 1 could not be read completely]**";

    private static readonly PptxMarkdownOptions s_on = new() { IncludeComments = true };

    private static string Rel(string id, string type, string target) =>
        $"""<Relationship Id="{id}" Type="{type}" Target="{target}"/>""";

    // A legacy comment. The parent is the author and number of the comment that this one answers.
    private static string Cm(int author, int number, string text, (int Author, int Number)? parent = null) =>
        $"""<p:cm authorId="{author}" dt="2024-01-01T00:00:00" idx="{number}"><p:pos x="1" y="1"/><p:text>{Pml.Xml(text)}</p:text>"""
        + (parent is { } p ? $"""<p:extLst><p:ext uri="{ThreadUri}"><p15:threadingInfo timeZoneBias="0"><p15:parentCm authorId="{p.Author}" idx="{p.Number}"/></p15:threadingInfo></p:ext></p:extLst>""" : string.Empty)
        + "</p:cm>";

    private static string LegacyList(params string[] comments) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><p:cmLst xmlns:p="{Pml.PresentationNamespace}" xmlns:p15="{P15}">{string.Concat(comments)}</p:cmLst>""";

    private static string LegacyAuthors(params string[] names) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><p:cmAuthorLst xmlns:p="{Pml.PresentationNamespace}">{string.Concat(names.Select(static (name, i) => $"""<p:cmAuthor id="{i}" name="{Pml.Xml(name)}" initials="x" lastIdx="1" clrIdx="{i}"/>"""))}</p:cmAuthorLst>""";

    private static string Paragraphs(params string[] paragraphs) =>
        $"<p188:txBody xmlns:a=\"{Pml.DrawingNamespace}\"><a:bodyPr/><a:lstStyle/>{string.Concat(paragraphs.Select(static text => $"<a:p><a:r><a:rPr lang=\"en-US\"/><a:t>{Pml.Xml(text)}</a:t></a:r></a:p>"))}</p188:txBody>";

    private static string ModernReply(string author, params string[] paragraphs) =>
        $"""<p188:reply id="R1" authorId="{author}" created="2024-01-01T00:00:00">{Paragraphs(paragraphs)}</p188:reply>""";

    private static string ModernCm(string author, string[] paragraphs, params string[] replies) =>
        $"""<p188:cm id="C1" authorId="{author}" created="2024-01-01T00:00:00"><p188:pos x="1" y="1"/>"""
        + (replies.Length > 0 ? $"<p188:replyLst>{string.Concat(replies)}</p188:replyLst>" : string.Empty)
        + Paragraphs(paragraphs) + "</p188:cm>";

    private static string ModernList(params string[] comments) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><p188:cmLst xmlns:p188="{P188}">{string.Concat(comments)}</p188:cmLst>""";

    private static string ModernAuthors(params (string Id, string Name)[] authors) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><p188:authorLst xmlns:p188="{P188}">{string.Concat(authors.Select(static a => $"""<p188:author id="{a.Id}" name="{Pml.Xml(a.Name)}" initials="x" userId="u" providerId="AD"/>"""))}</p188:authorLst>""";

    // A deck with one slide, titled T, whose relationships name the comments parts. The presentation names the authors part when there is one.
    private static DeckBuilder Deck(string? legacy = null, string? modern = null, string? legacyAuthors = null, string? modernAuthors = null, string body = "", bool notes = false)
    {
        var slideRelationships = new List<string> { Pml.LayoutRelationship() };
        if (notes)
        {
            slideRelationships.Add(Pml.Rel("rId90", "notesSlide", "../notesSlides/notesSlide1.xml"));
        }

        var presentationRelationships = new List<string> { Pml.SlideRelationship("rId10", "slides/slide1.xml") };
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T") + body);
        if (legacy is not null)
        {
            slideRelationships.Add(Rel("rId20", LegacyType, "../comments/comment1.xml"));
            deck.Part("ppt/comments/comment1.xml", legacy);
        }

        if (modern is not null)
        {
            slideRelationships.Add(Rel("rId21", ModernType, "../comments/modernComment_1.xml"));
            deck.Part("ppt/comments/modernComment_1.xml", modern);
        }

        if (legacyAuthors is not null)
        {
            presentationRelationships.Add(Rel("rId30", Pml.RelationshipNamespace + "/commentAuthors", "commentAuthors.xml"));
            deck.Part("ppt/commentAuthors.xml", legacyAuthors);
        }

        if (modernAuthors is not null)
        {
            presentationRelationships.Add(Rel("rId31", "http://schemas.microsoft.com/office/2018/10/relationships/authors", "authors.xml"));
            deck.Part("ppt/authors.xml", modernAuthors);
        }

        return deck
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf([.. slideRelationships]))
            .Part("ppt/_rels/presentation.xml.rels", Pml.RelationshipsOf([.. presentationRelationships]));
    }

    private static string Convert(DeckBuilder deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null) =>
        TestSupport.Convert.ToMarkdown(deck, options ?? s_on, limits);

    [Fact]
    public void PS_CMT_01_CommentsAreNotWrittenByDefault()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "Check this")), legacyAuthors: LegacyAuthors("Ann"));

        Assert.Equal("# Slide 1: T\n", Convert(deck, new PptxMarkdownOptions()));
        Assert.Equal("# Slide 1: T\n", Convert(deck, new PptxMarkdownOptions { IncludeComments = false }));
    }

    [Fact]
    public void PS_EXC_09_CommentsAreNotWrittenByDefaultAndTheDefaultOutputIsThatOfADeckWithoutThem()
    {
        string withComments = Convert(Deck(LegacyList(Cm(0, 1, "x")), legacyAuthors: LegacyAuthors("Ann")), new PptxMarkdownOptions());
        string without = Convert(Deck(), new PptxMarkdownOptions());

        Assert.Equal(without, withComments);
    }

    [Fact]
    public void PS_CMT_01_CommentsFollowTheNotesUnderACommentsHeading()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "Check this"), Cm(1, 1, "Done")), legacyAuthors: LegacyAuthors("Ann Lee", "Bo"), body: Pml.TextBox("Body"), notes: true)
            .Notes(Pml.NotesBody("Say hello"));

        Assert.Equal("# Slide 1: T\n\nBody\n\n## Notes\n\nSay hello\n\n## Comments\n\n- Ann Lee: Check this\n- Bo: Done\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_01_CommentsAreWrittenWithoutNotesWhenNotesAreOff()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "Check this")), legacyAuthors: LegacyAuthors("Ann"), notes: true).Notes(Pml.NotesBody("Say hello"));

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: Check this\n", Convert(deck, new PptxMarkdownOptions { IncludeComments = true, IncludeNotes = false }));
    }

    [Fact]
    public void PS_CMT_01_SlideWithoutCommentsWritesNoHeading()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T"));

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_01_CommentsOfASlideThatIsNotWrittenAreNotWritten()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "x")), legacyAuthors: LegacyAuthors("Ann"));

        Assert.Equal(string.Empty, Convert(deck, new PptxMarkdownOptions { IncludeComments = true, Slides = new SlideRange(2, 3) }));
    }

    [Fact]
    public void PS_CMT_01_CommentsAndTheNoticeOfADamagedCommentsPartAreInTheSliceOfTheirSlide()
    {
        string damaged = LegacyList(Cm(0, 1, "Third"), Cm(0, 2, "Lost"));
        damaged = damaged[..damaged.IndexOf("Lost", StringComparison.Ordinal)];
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Title("One"))
            .Slide(Pml.Title("Two"))
            .Slide(Pml.Title("Three"))
            .Part("ppt/_rels/presentation.xml.rels", Pml.RelationshipsOf(
                Pml.SlideRelationship("rId10", "slides/slide1.xml"),
                Pml.SlideRelationship("rId11", "slides/slide2.xml"),
                Pml.SlideRelationship("rId12", "slides/slide3.xml"),
                Rel("rId30", Pml.RelationshipNamespace + "/commentAuthors", "commentAuthors.xml")))
            .Part("ppt/commentAuthors.xml", LegacyAuthors("Ann"))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Rel("rId20", LegacyType, "../comments/comment1.xml")))
            .Part("ppt/slides/_rels/slide3.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Rel("rId20", LegacyType, "../comments/comment3.xml")))
            .Part("ppt/comments/comment1.xml", LegacyList(Cm(0, 1, "First")))
            .Part("ppt/comments/comment3.xml", damaged);
        string full = Convert(deck);
        string[] slides = full.Split("\n\n# Slide ", StringSplitOptions.None);

        Assert.Equal(3, slides.Length);
        Assert.Contains("## Comments\n\n- Ann: First", slides[0], StringComparison.Ordinal);
        Assert.Contains("- Ann: Third\n\n> **[PptSight: slide 3 could not be read completely]**", slides[2], StringComparison.Ordinal);
        for (int number = 1; number <= 3; number++)
        {
            string expected = (number == 1 ? slides[0] : "# Slide " + slides[number - 1]).TrimEnd('\n') + "\n";

            Assert.Equal(expected, Convert(deck, new PptxMarkdownOptions { IncludeComments = true, Slides = new SlideRange(number, number) }));
        }
    }

    [Fact]
    public void PS_CMT_02_ALegacyReplyIsAnItemOneLevelDownUnderItsParent()
    {
        DeckBuilder deck = Deck(
            LegacyList(Cm(0, 1, "Question"), Cm(0, 2, "Other"), Cm(1, 1, "Answer", (0, 1)), Cm(0, 3, "Thanks", (1, 1))),
            legacyAuthors: LegacyAuthors("Ann", "Bo"));

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: Question\n  - Bo: Answer\n  - Ann: Thanks\n- Ann: Other\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_02_ALegacyReplyThatComesBeforeItsParentGoesUnderIt()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(1, 1, "Answer", (0, 1)), Cm(0, 1, "Question")), legacyAuthors: LegacyAuthors("Ann", "Bo"));

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: Question\n  - Bo: Answer\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_02_ALegacyReplyToAMissingParentIsATopLevelComment()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "First"), Cm(1, 1, "Lost", (0, 99))), legacyAuthors: LegacyAuthors("Ann", "Bo"));

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: First\n- Bo: Lost\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_02_ReplyChainsThatLoopGiveTopLevelComments()
    {
        DeckBuilder deck = Deck(
            LegacyList(Cm(0, 1, "A", (1, 1)), Cm(1, 1, "B", (0, 1)), Cm(0, 2, "Self", (0, 2)), Cm(0, 3, "Tail", (0, 1))),
            legacyAuthors: LegacyAuthors("Ann", "Bo"));

        string markdown = Convert(deck);

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: A\n- Bo: B\n- Ann: Self\n- Ann: Tail\n", markdown);
    }

    [Fact]
    public void PS_CMT_02_ModernCommentsWriteTheirRepliesUnderThem()
    {
        DeckBuilder deck = Deck(
            modern: ModernList(
                ModernCm("{A}", ["Can you add a note?"], ModernReply("{B}", "How is this?"), ModernReply("{A}", "Good")),
                ModernCm("{B}", ["Second thread"])),
            modernAuthors: ModernAuthors(("{A}", "Ann Lee"), ("{B}", "Bo")));

        Assert.Equal(
            "# Slide 1: T\n\n## Comments\n\n- Ann Lee: Can you add a note?\n  - Bo: How is this?\n  - Ann Lee: Good\n- Bo: Second thread\n",
            Convert(deck));
    }

    [Fact]
    public void PS_CMT_02_TheParagraphsOfACommentAreLinesOfOneItem()
    {
        DeckBuilder deck = Deck(modern: ModernList(ModernCm("{A}", ["First", "Second"])), modernAuthors: ModernAuthors(("{A}", "Ann")));

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: First\\\n  Second\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_01_ASlideWithBothFormatsWritesTheModernCommentsOnly()
    {
        DeckBuilder deck = Deck(
            legacy: LegacyList(Cm(0, 1, "Legacy copy")),
            modern: ModernList(ModernCm("{A}", ["Modern text"])),
            legacyAuthors: LegacyAuthors("Ann"),
            modernAuthors: ModernAuthors(("{A}", "Ann")));

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: Modern text\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_04_ACommentWithoutAuthorsPartHasNoName()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "Anonymous")));

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Anonymous\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_04_ACommentOfAnUnknownAuthorHasNoName()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(7, 1, "Who?"), Cm(0, 1, "Known")), legacyAuthors: LegacyAuthors("Ann"));

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Who?\n- Ann: Known\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_04_ADamagedAuthorsPartGivesNoNamesAndNoNotice()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "Text")), legacyAuthors: "<p:cmAuthorLst xmlns:p=\"" + Pml.PresentationNamespace + "\"><p:cmAuthor id=\"0\" name=\"Ann");

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Text\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_04_AuthorNamesAreCutAndEscapedAsText()
    {
        string name = "*Ann* [x](y) <b>" + new string('n', 200);
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "Text")), legacyAuthors: LegacyAuthors(name));

        string markdown = Convert(deck);

        Assert.StartsWith("# Slide 1: T\n\n## Comments\n\n- \\*Ann* \\[x](y) \\<b>nn", markdown, StringComparison.Ordinal);
        Assert.True(markdown.Split('\n')[4].Length < 160);
    }

    [Fact]
    public void PS_CMT_04_AuthorsPastTheLimitHaveNoNameAndALineSaysSo()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "One"), Cm(2, 1, "Three")), legacyAuthors: LegacyAuthors("Ann", "Bo", "Cy"));

        string markdown = Convert(deck, limits: new PptxLimits { MaxCommentAuthors = 2 });

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: One\n- Three\n\n> **[PptSight: the authors past the first 2 have no name]**\n", markdown);
    }

    [Fact]
    public void PS_CMT_03_CommentsPastTheLimitAreCountedInALine()
    {
        string[] comments = [.. Enumerable.Range(1, 5).Select(i => Cm(0, i, "c" + i.ToString(CultureInfo.InvariantCulture)))];
        DeckBuilder deck = Deck(LegacyList(comments), legacyAuthors: LegacyAuthors("Ann"));

        string markdown = Convert(deck, limits: new PptxLimits { MaxSlideComments = 3 });

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: c1\n- Ann: c2\n- Ann: c3\n\n> **[PptSight: 2 more comments not written]**\n", markdown);
    }

    [Fact]
    public void PS_CMT_03_RepliesPastTheLimitAreCountedToo()
    {
        DeckBuilder deck = Deck(
            modern: ModernList(ModernCm("{A}", ["Top"], ModernReply("{A}", "r1"), ModernReply("{A}", "r2"), ModernReply("{A}", "r3"))),
            modernAuthors: ModernAuthors(("{A}", "Ann")));

        string markdown = Convert(deck, limits: new PptxLimits { MaxSlideComments = 2 });

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: Top\n  - Ann: r1\n\n> **[PptSight: 2 more comments not written]**\n", markdown);
    }

    [Fact]
    public void PS_CMT_03_AThousandCommentsWriteTheFirstOnesAndCountTheRest()
    {
        string[] comments = [.. Enumerable.Range(1, 5000).Select(i => Cm(0, i, "c"))];
        DeckBuilder deck = Deck(LegacyList(comments), legacyAuthors: LegacyAuthors("Ann"));

        string markdown = Convert(deck);

        Assert.Equal(256, markdown.Split('\n').Count(static line => line.StartsWith("- Ann: c", StringComparison.Ordinal)));
        Assert.EndsWith("\n> **[PptSight: 4744 more comments not written]**\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_CMT_03_ALongCommentIsCutAtACodePointAndEndsWithAnEllipsis()
    {
        string text = new string('é', 40);
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, text)));

        string markdown = Convert(deck, limits: new PptxLimits { MaxCommentTextBytes = 11 });

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- ééééé…\n", markdown);
    }

    [Fact]
    public void PS_CMT_03_TheTextOfAllCommentsOfASlideIsBounded()
    {
        string[] comments = [.. Enumerable.Range(1, 6).Select(i => Cm(0, i, new string('x', 50)))];
        DeckBuilder deck = Deck(LegacyList(comments));

        string markdown = Convert(deck, limits: new PptxLimits { MaxSlideCommentBytes = 120 });

        Assert.Contains("more comments not written]**", markdown, StringComparison.Ordinal);
        Assert.True(markdown.Count(static c => c == 'x') <= 120);
    }

    [Fact]
    public void PS_CMT_02_ABlankCommentWritesNoItemAndNoHeading()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "   ")), legacyAuthors: LegacyAuthors("Ann"));

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_02_TextIsEscapedAsAnyText()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "# not a heading <script> [a](b) *x*")), legacyAuthors: LegacyAuthors("Ann"));

        string markdown = Convert(deck);

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: # not a heading \\<script> \\[a](b) \\*x*\n", markdown);
    }

    [Fact]
    public void PS_CMT_05_ADamagedCommentsPartKeepsTheCommentsReadAndGivesTheNotice()
    {
        string part = LegacyList(Cm(0, 1, "Whole")).Replace("</p:cmLst>", "<p:cm authorId=\"0\" idx=\"2\"><p:text>Cut", StringComparison.Ordinal);
        DeckBuilder deck = Deck(part, legacyAuthors: LegacyAuthors("Ann"));

        string markdown = Convert(deck);

        Assert.StartsWith("# Slide 1: T\n\n## Comments\n\n- Ann: Whole\n", markdown, StringComparison.Ordinal);
        Assert.EndsWith("\n\n" + Notice + "\n", markdown, StringComparison.Ordinal);
        Assert.Equal(2, markdown.Split(Notice).Length);
    }

    [Fact]
    public void PS_CMT_05_ACommentsPartWithAnotherRootGivesTheNotice()
    {
        DeckBuilder deck = Deck("<x/>", legacyAuthors: LegacyAuthors("Ann"));

        Assert.Equal("# Slide 1: T\n\n" + Notice + "\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_05_ADamagedCommentsPartAndADamagedNotesPageGiveOneNotice()
    {
        DeckBuilder deck = Deck("<p:cmLst xmlns:p=\"" + Pml.PresentationNamespace + "\"><p:cm", legacyAuthors: LegacyAuthors("Ann"), notes: true).NotesPart("not xml at all");

        string markdown = Convert(deck);

        Assert.Equal(2, markdown.Split(Notice).Length);
    }

    [Fact]
    public void PS_CMT_05_ADamagedCommentsPartCountsTheSlideAsDamaged()
    {
        DeckBuilder deck = Deck("<x/>");

        PptxMarkdownResult result = TestSupport.Convert.ToResult(deck, s_on);

        Assert.Equal(1, result.DamagedSlideCount);
    }

    [Fact]
    public void PS_CMT_05_ADamagedCommentsPartIsNotReadWithoutTheOption()
    {
        DeckBuilder deck = Deck("<x/>");

        Assert.Equal("# Slide 1: T\n", Convert(deck, new PptxMarkdownOptions()));
    }

    [Fact]
    public void PS_CMT_01_ARelationshipToAMissingPartWritesNothing()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "x")), legacyAuthors: LegacyAuthors("Ann")).Remove("ppt/comments/comment1.xml");

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_01_AnExternalCommentsRelationshipIsNeverFollowed()
    {
        DeckBuilder deck = Deck()
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), $"""<Relationship Id="rId20" Type="{LegacyType}" Target="http://example.com/comment1.xml" TargetMode="External"/>"""));

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_01_ARelationshipOfAnotherKindIsNotAComment()
    {
        DeckBuilder deck = Deck()
            .Part("ppt/comments/comment1.xml", LegacyList(Cm(0, 1, "x")))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Rel("rId20", Pml.RelationshipNamespace + "/hyperlink", "../comments/comment1.xml")));

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_02_ADoctypeInACommentsPartIsDamage()
    {
        DeckBuilder deck = Deck("<!DOCTYPE x [<!ENTITY e \"v\">]>" + LegacyList(Cm(0, 1, "&e;")), legacyAuthors: LegacyAuthors("Ann"));

        Assert.EndsWith("\n" + Notice + "\n", Convert(deck), StringComparison.Ordinal);
    }

    [Fact]
    public void PS_CMT_02_TheCommentsOfEachSlideAreItsOwn()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Title("One"))
            .Slide(Pml.Title("Two"))
            .Part("ppt/_rels/presentation.xml.rels", Pml.RelationshipsOf(Pml.SlideRelationship("rId10", "slides/slide1.xml"), Pml.SlideRelationship("rId11", "slides/slide2.xml"), Rel("rId30", Pml.RelationshipNamespace + "/commentAuthors", "commentAuthors.xml")))
            .Part("ppt/commentAuthors.xml", LegacyAuthors("Ann"))
            .Part("ppt/slides/_rels/slide2.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Rel("rId20", LegacyType, "../comments/comment1.xml")))
            .Part("ppt/comments/comment1.xml", LegacyList(Cm(0, 1, "Only on two")));

        Assert.Equal("# Slide 1: One\n\n# Slide 2: Two\n\n## Comments\n\n- Ann: Only on two\n", Convert(deck));
    }

    [Fact]
    public void PS_CMT_05_ACommentsSectionThatTheOutputLimitCutsEndsAtAUnit()
    {
        DeckBuilder deck = Deck(LegacyList(Cm(0, 1, "First comment"), Cm(0, 2, "Second comment")), legacyAuthors: LegacyAuthors("Ann"));
        string full = Convert(deck);

        for (int limit = 1; limit <= full.Length + 80; limit += 7)
        {
            string cut = Convert(deck, new PptxMarkdownOptions { IncludeComments = true, MaxOutputBytes = limit });

            Assert.True(Encoding.UTF8.GetByteCount(cut) <= limit + 120, "limit " + limit);
            Assert.True(cut.Length == 0 || cut.EndsWith('\n'), "limit " + limit);
        }
    }

    [Fact]
    public void PS_EXC_26_DateResolvedStateAndAnchorOfACommentAreNotWritten()
    {
        string modern = ModernCm("{A}", ["Modern text"])
            .Replace("created=\"2024-01-01T00:00:00\">", "created=\"2031-12-31T23:59:59\" status=\"resolved\"><ac:deMkLst xmlns:ac=\"urn:anchor\"><ac:txMk>ANCHOR TEXT</ac:txMk></ac:deMkLst>", StringComparison.Ordinal);
        DeckBuilder legacy = Deck(
            legacy: LegacyList(Cm(0, 1, "Legacy text").Replace("dt=\"2024-01-01T00:00:00\"", "dt=\"2030-06-15T10:20:30\"", StringComparison.Ordinal)),
            legacyAuthors: LegacyAuthors("Ann"));
        DeckBuilder modernDeck = Deck(modern: ModernList(modern), modernAuthors: ModernAuthors(("{A}", "Bo")));

        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Ann: Legacy text\n", Convert(legacy));
        Assert.Equal("# Slide 1: T\n\n## Comments\n\n- Bo: Modern text\n", Convert(modernDeck));
    }
}
