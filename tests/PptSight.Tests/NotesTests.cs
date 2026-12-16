using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// Speaker notes: PS-NOT-*.
public sealed class NotesTests
{
    private static string Convert(DeckBuilder deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null) =>
        TestSupport.Convert.ToMarkdown(deck, options, limits);

    [Fact]
    public void PS_NOT_01_NotesFollowTheSlideContentUnderANotesHeading()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T") + Pml.TextBox("Body")).Notes(Pml.NotesBody("Say hello", "Then wait"));

        Assert.Equal("# Slide 1: T\n\nBody\n\n## Notes\n\nSay hello\n\nThen wait\n", Convert(deck));
    }

    private static PptxMarkdownResult Result(DeckBuilder deck, long maxOutputBytes = 1_000_000)
    {
        using PptxDocument document = PptxDocument.Open(deck.ToStream());
        using var output = new MemoryStream();
        return document.ConvertToMarkdown(output, new PptxMarkdownOptions { MaxOutputBytes = maxOutputBytes });
    }

    [Fact]
    public void PS_NOT_01_NotesHeadingCountsAsOneBlockWhetherATableOrAParagraphFollows()
    {
        DeckBuilder table = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.Table(string.Empty, 1, Pml.Tr(Pml.Tc("cell"))));
        DeckBuilder paragraph = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.NotesBody("cell"));

        Assert.Equal(3, Result(table).BlockCount);
        Assert.Equal(3, Result(paragraph).BlockCount);
    }

    [Fact]
    public void PS_NOT_01_NotesHeadingAndTableAreCutTogetherAndCountNoBlockWhenTheyDoNotFit()
    {
        string text = new('x', 300);
        DeckBuilder table = new DeckBuilder().Slide(Pml.Title("T") + Pml.TextBox("Body")).Notes(Pml.Table(string.Empty, 1, Pml.Tr(Pml.Tc(text))));
        DeckBuilder paragraph = new DeckBuilder().Slide(Pml.Title("T") + Pml.TextBox("Body")).Notes(Pml.NotesBody(text));

        PptxMarkdownResult cutTable = Result(table, 150);
        PptxMarkdownResult cutParagraph = Result(paragraph, 150);

        Assert.True(cutTable.IsTruncated);
        Assert.True(cutParagraph.IsTruncated);
        Assert.Equal(2, cutParagraph.BlockCount);
        Assert.Equal(2, cutTable.BlockCount);
    }

    [Fact]
    public void PS_NOT_01_NextSlideHeadingFollowsTheNotes()
    {
        var deck = new DeckBuilder()
            .Slide(Pml.Title("One")).Notes(Pml.NotesBody("note one"))
            .Slide(Pml.Title("Two")).Notes(Pml.NotesBody("note two"));

        Assert.Equal("# Slide 1: One\n\n## Notes\n\nnote one\n\n# Slide 2: Two\n\n## Notes\n\nnote two\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_01_NotesWithoutTextWriteNoHeading()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.NotesBody("  ", string.Empty));

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_01_NotesWithOnlyAnEmptyTableWriteNoHeading()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.Table(string.Empty, 2, Pml.Tr(Pml.Tc(string.Empty), Pml.Tc(string.Empty))));

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_01_NotesWithOnlyATableWithoutRowsWriteNoHeading()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.Table(string.Empty, 2));

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_01_NotesWithATableThatHasTextWriteTheHeadingBeforeTheTable()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.Table(string.Empty, 1, Pml.Tr(Pml.Tc("cell"))));

        Assert.StartsWith("# Slide 1: T\n\n## Notes\n\n", Convert(deck), StringComparison.Ordinal);
    }

    [Fact]
    public void PS_NOT_01_NotesWithAOneColumnLayoutTableWriteTheHeadingOnceBeforeItsText()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.Table(string.Empty, 1, Pml.Tr(Pml.Tc("first")), Pml.Tr(Pml.Tc("second"))));

        string markdown = Convert(deck);

        Assert.StartsWith("# Slide 1: T\n\n## Notes\n\n", markdown, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(markdown, "## Notes", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void PS_NOT_01_NotesWithALongTableWriteTheHeadingOnceBeforeTheFirstRow()
    {
        string[] rows = [.. Enumerable.Range(0, 900).Select(static i => Pml.Tr(Pml.Tc("r" + i), Pml.Tc("value " + i + new string((char)120, 200))))];
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.Table("firstRow=\"1\"", 2, rows));

        string markdown = Convert(deck);

        Assert.StartsWith("# Slide 1: T\n\n## Notes\n\n| r0 |", markdown, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(markdown, "## Notes", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void PS_NOT_01_SlideWithoutANotesPageWritesNoHeading()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Slide(Pml.Title("U")).Notes(Pml.NotesBody("only the second"));

        Assert.Equal("# Slide 1: T\n\n# Slide 2: U\n\n## Notes\n\nonly the second\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_01_NotesPageThatThePackageDoesNotHoldWritesNothing()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.NotesBody("lost")).Remove("ppt/notesSlides/notesSlide1.xml");

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_02_SlideImageNumberHeaderFooterAndDatePlaceholdersAreNotWritten()
    {
        string shapes = Pml.Placeholder("sldImg", "image text", "idx=\"2\"")
            + Pml.NotesBody("kept")
            + Pml.Placeholder("sldNum", "7", "idx=\"3\"")
            + Pml.Placeholder("hdr", "header text", "idx=\"4\"")
            + Pml.Placeholder("ftr", "footer text", "idx=\"5\"")
            + Pml.Placeholder("dt", "date text", "idx=\"6\"");
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(shapes);

        Assert.Equal("# Slide 1: T\n\n## Notes\n\nkept\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_02_NotesWithOnlyFurnitureWriteNoHeading()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.Placeholder("sldNum", "7", "idx=\"3\"") + Pml.Placeholder("sldImg", string.Empty, "idx=\"2\""));

        Assert.Equal("# Slide 1: T\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_02_TextBoxOnTheNotesPageIsWritten()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.NotesBody("body") + Pml.TextBox("extra"));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\nbody\n\nextra\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_02_HiddenShapeOnTheNotesPageIsNotWritten()
    {
        string hidden = Pml.Shape("type=\"body\" idx=\"1\"", Pml.TextBody("hidden note"), "hidden=\"1\"");
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(hidden + Pml.TextBox("shown"));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\nshown\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_02_NotesKeepEmphasisFieldsAndLinks()
    {
        string paragraph = $"<a:p>{Pml.Run("bold", "b=\"1\"")}{Pml.R(" and ")}{Pml.Field("slidenum", "9")}{Pml.Br()}{Pml.Run("site", string.Empty, Pml.HlinkClick("rId5"))}</a:p>";
        string notes = Pml.Part("notes", Pml.Shape("type=\"body\" idx=\"1\"", $"<p:txBody><a:bodyPr/><a:lstStyle/>{paragraph}</p:txBody>"));
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T")).NotesPart(notes)
            .Part("ppt/notesSlides/_rels/notesSlide1.xml.rels", Pml.RelationshipsOf(Pml.ExternalRelationship("rId5", "https://example.com/")));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\n**bold** and 1\\\n[site](https://example.com/)\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_03_NotesMasterStyleMakesNotesParagraphsBullets()
    {
        DeckBuilder deck = new DeckBuilder()
            .NotesMaster(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty)), Pml.Level(1, Pml.BulletChar) + Pml.Level(2, Pml.AutoNum()))
            .Slide(Pml.Title("T"))
            .Notes(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty, Pml.Para("first"), Pml.Para("second", string.Empty, "lvl=\"1\""), Pml.Para("third", string.Empty, "lvl=\"1\""))));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\n- first\n  1. second\n  2. third\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_03_NotesMasterPlaceholderStyleWinsOverTheNotesStyle()
    {
        DeckBuilder deck = new DeckBuilder()
            .NotesMaster(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(Pml.Level(1, Pml.NoBullet))), Pml.Level(1, Pml.BulletChar))
            .Slide(Pml.Title("T"))
            .Notes(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty, Pml.Para("plain"))));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\nplain\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_03_ShapeAndParagraphStylesWinOverTheNotesMaster()
    {
        DeckBuilder deck = new DeckBuilder()
            .NotesMaster(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty)), Pml.Level(1, Pml.BulletChar))
            .Slide(Pml.Title("T"))
            .Notes(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(Pml.Level(1, Pml.NoBullet), Pml.Para("plain"), Pml.Para("bullet", Pml.BulletChar))));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\nplain\n\n- bullet\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_03_PresentationDefaultsAndSlideMasterDoNotMakeNotesBullets()
    {
        DeckBuilder deck = new DeckBuilder()
            .DefaultTextStyle(Pml.Level(1, Pml.BulletChar))
            .Master(1, Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty)), Pml.Style("bodyStyle", Pml.Level(1, Pml.BulletChar)))
            .Slide(Pml.Title("T"))
            .Notes(Pml.NotesBody("plain"));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\nplain\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_03_NotesWithoutANotesMasterHaveNoInheritedBullets()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.NotesBody("a", "b"));

        Assert.Equal("# Slide 1: T\n\n## Notes\n\na\n\nb\n", Convert(deck));
    }

    [Fact]
    public void PS_NOT_03_NotesMasterWithLayoutGivesTheSameOutputAtOneCacheEntry()
    {
        DeckBuilder deck = new DeckBuilder()
            .NotesMaster(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty)), Pml.Level(1, Pml.BulletChar))
            .Slide(Pml.Title("A")).Notes(Pml.NotesBody("one"))
            .Slide(Pml.Title("B")).Notes(Pml.NotesBody("two"));

        string full = Convert(deck);

        Assert.Equal(full, Convert(deck, limits: new PptxLimits { MaxMasterCacheEntries = 1, MaxLayoutCacheEntries = 1 }));
        Assert.Equal("# Slide 1: A\n\n## Notes\n\n- one\n\n# Slide 2: B\n\n## Notes\n\n- two\n", full);
    }

    [Fact]
    public void PS_NOT_04_HiddenSlideWritesItsNotesAndASkippedSlideWritesNone()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Title("Shown")).Notes(Pml.NotesBody("shown note"))
            .Slide(Pml.Title("Hidden"), hidden: true).Notes(Pml.NotesBody("hidden note"));

        Assert.Equal(
            "# Slide 1: Shown\n\n## Notes\n\nshown note\n\n# Slide 2: Hidden\n\n<!-- slide 2 hidden -->\n\n## Notes\n\nhidden note\n",
            Convert(deck));
        Assert.Equal("# Slide 1: Shown\n\n## Notes\n\nshown note\n", Convert(deck, new PptxMarkdownOptions { IncludeHiddenSlides = false }));
    }

    [Fact]
    public void PS_NOT_04_NotesPageIsReadOnlyWhenItsSlideIsWritten()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Title("A")).Notes(Pml.NotesBody("one"))
            .Slide(Pml.Title("B")).NotesPart("not xml at all");

        Assert.Equal("# Slide 1: A\n\n## Notes\n\none\n", Convert(deck, new PptxMarkdownOptions { Slides = new SlideRange(1, 1) }));
    }
}
