using System.Text;
using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// A damaged slide part or notes part does not fail the conversion: PS-ERR-02, PS-ERR-03.
public sealed class SalvageTests
{
    private static readonly int[] s_readSizes = [1, 16, 64, 257];

    private static string Notice(int slide) => $"> **[PptSight: slide {slide} could not be read completely]**";

    private static string Convert(DeckBuilder deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null) =>
        TestSupport.Convert.ToMarkdown(deck, options, limits);

    // The slide XML up to the first occurrence of cut: a part that ends inside markup.
    private static string Cut(string shapes, string cut)
    {
        string xml = Pml.Slide(shapes);
        return xml[..xml.IndexOf(cut, StringComparison.Ordinal)];
    }

    private static DeckBuilder ThreeSlides(string middle) =>
        new DeckBuilder().Slide(Pml.Title("One") + Pml.TextBox("first")).Slide(Pml.Title("Two")).Part("ppt/slides/slide2.xml", middle).Slide(Pml.Title("Three") + Pml.TextBox("third"));

    [Fact]
    public void PS_ERR_02_SlideCutInsideAShapeKeepsTheTextBeforeTheCutAndWritesTheNotice()
    {
        string xml = Cut(Pml.Title("T") + Pml.TextBox("before") + Pml.TextBox("Tail"), "<a:t>Tail");
        DeckBuilder deck = ThreeSlides(xml);

        Assert.Equal(
            $"# Slide 1: One\n\nfirst\n\n# Slide 2: T\n\nbefore\n\n{Notice(2)}\n\n# Slide 3: Three\n\nthird\n",
            Convert(deck));
    }

    [Fact]
    public void PS_ERR_02_SlideCutBeforeItsTitleHasTheHeadingWithoutATitle()
    {
        string xml = Cut(Pml.TextBox("Head") + Pml.Title("Hello"), "Head");

        Assert.Equal($"# Slide 1: One\n\nfirst\n\n# Slide 2\n\n{Notice(2)}\n\n# Slide 3: Three\n\nthird\n", Convert(ThreeSlides(xml)));
    }

    [Fact]
    public void PS_ERR_02_SlideCutAfterItsTitleKeepsTheTitle()
    {
        string xml = Cut(Pml.Title("Hello") + Pml.TextBox("Tail"), "<a:t>Tail");

        Assert.Equal($"# Slide 1: One\n\nfirst\n\n# Slide 2: Hello\n\n{Notice(2)}\n\n# Slide 3: Three\n\nthird\n", Convert(ThreeSlides(xml)));
    }

    [Fact]
    public void PS_ERR_02_SlideWithADocumentTypeDeclarationHasOnlyItsHeadingAndTheNotice()
    {
        string xml = Pml.Slide(Pml.Title("Hello")).Replace("?><p:sld", "?><!DOCTYPE p:sld [<!ENTITY e \"x\">]><p:sld", StringComparison.Ordinal);

        Assert.Equal($"# Slide 1: One\n\nfirst\n\n# Slide 2\n\n{Notice(2)}\n\n# Slide 3: Three\n\nthird\n", Convert(ThreeSlides(xml)));
    }

    [Fact]
    public void PS_ERR_02_SlideThatIsNotXmlHasOnlyItsHeadingAndTheNotice()
    {
        Assert.Equal($"# Slide 1: One\n\nfirst\n\n# Slide 2\n\n{Notice(2)}\n\n# Slide 3: Three\n\nthird\n", Convert(ThreeSlides("this is not xml")));
    }

    [Fact]
    public void PS_ERR_02_SlidePartWithAnotherRootHasOnlyItsHeadingAndTheNotice()
    {
        Assert.Equal(
            $"# Slide 1: One\n\nfirst\n\n# Slide 2\n\n{Notice(2)}\n\n# Slide 3: Three\n\nthird\n",
            Convert(ThreeSlides(Pml.Part("sldLayout", Pml.Title("Hello")))));
    }

    [Fact]
    public void PS_ERR_02_SlideWithACorruptDeflateStreamHasANoticeAndTheNextSlideGoesOn()
    {
        byte[] bytes = new DeckBuilder().Slide(Pml.Title("One")).Slide(Pml.Title(new string('a', 4000))).Slide(Pml.Title("Three")).ToBytes();
        CorruptEntry(bytes, "ppt/slides/slide2.xml");

        string markdown = TestSupport.Convert.ToMarkdown(bytes);

        Assert.StartsWith("# Slide 1: One\n\n# Slide 2", markdown, StringComparison.Ordinal);
        Assert.Contains($"{Notice(2)}\n\n# Slide 3: Three\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_ERR_02_SlideCutInsideATableKeepsTheRowsThatWereComplete()
    {
        string table = Pml.Table("firstRow=\"1\"", 2, Pml.Tr(Pml.Tc("a"), Pml.Tc("b")), Pml.Tr(Pml.Tc("c"), Pml.Tc("d")));
        string xml = Cut(Pml.Title("T") + Pml.TextBox("before") + table, "<a:tr h=\"100\"><a:tc ><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>c");

        string markdown = Convert(new DeckBuilder().Slide(Pml.Title("x")).Part("ppt/slides/slide1.xml", xml));

        Assert.Equal($"# Slide 1: T\n\nbefore\n\n| a | b |\n| --- | --- |\n\n{Notice(1)}\n", markdown);
    }

    [Fact]
    public void PS_ERR_02_SlideCutInsideARowWritesTheCellsThatWereRead()
    {
        string table = Pml.Table("firstRow=\"1\"", 3, Pml.Tr(Pml.Tc("a"), Pml.Tc("b"), Pml.Tc("c")), Pml.Tr(Pml.Tc("d"), Pml.Tc("e"), Pml.Tc("f")));
        string xml = Pml.Slide(Pml.Title("T") + table);
        xml = xml[..xml.IndexOf("<a:t>f", StringComparison.Ordinal)];

        string markdown = Convert(new DeckBuilder().Slide(Pml.Title("x")).Part("ppt/slides/slide1.xml", xml));

        Assert.Equal($"# Slide 1: T\n\n| a | b | c |\n| --- | --- | --- |\n| d | e |  |\n\n{Notice(1)}\n", markdown);
    }

    [Fact]
    public void PS_ERR_02_SlideCutInsideAParagraphKeepsTheCompleteRunsOfThatParagraph()
    {
        string xml = Cut(Pml.TextBox("before") + Pml.Box(Pml.P(Pml.R("kept "), Pml.R("lost"))), "<a:r><a:t>lost");

        string markdown = Convert(new DeckBuilder().Slide(Pml.Title("x")).Part("ppt/slides/slide1.xml", xml));

        Assert.Equal($"# Slide 1\n\nbefore\n\nkept\n\n{Notice(1)}\n", markdown);
    }

    [Fact]
    public void PS_ERR_02_DamagedHiddenSlideKeepsItsHiddenFlag()
    {
        string xml = Pml.Slide(Pml.Title("Secret") + Pml.TextBox("Tail"), hidden: true);
        xml = xml[..xml.IndexOf("<a:t>Tail", StringComparison.Ordinal)];

        string markdown = Convert(new DeckBuilder().Slide(Pml.Title("x")).Part("ppt/slides/slide1.xml", xml));

        Assert.Equal($"# Slide 1: Secret\n\n<!-- slide 1 hidden -->\n\n{Notice(1)}\n", markdown);
    }

    [Fact]
    public void PS_ERR_02_DamagedHiddenSlideThatTheOptionsSkipIsNotReadPastItsRoot()
    {
        string full = Pml.Slide(Pml.Title("Secret"), hidden: true);
        string xml = full[..full.IndexOf("<p:cSld>", StringComparison.Ordinal)];
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("x")).Part("ppt/slides/slide1.xml", xml).Slide(Pml.Title("Next"));
        var options = new PptxMarkdownOptions { IncludeHiddenSlides = false };

        Assert.Equal("# Slide 2: Next\n", Convert(deck, options));
    }

    [Fact]
    public void PS_ERR_02_DamagedSlideStillWritesItsNotes()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Title("T")).Notes(Pml.NotesBody("say it"))
            .Part("ppt/slides/slide1.xml", "broken <<<");

        Assert.Equal($"# Slide 1\n\n{Notice(1)}\n\n## Notes\n\nsay it\n", Convert(deck));
    }

    [Fact]
    public void PS_ERR_03_DamagedNotesPartKeepsTheSlideAndWritesTheNotice()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Title("T") + Pml.TextBox("body")).NotesPart("not xml at all")
            .Slide(Pml.Title("U")).Notes(Pml.NotesBody("fine"));

        Assert.Equal($"# Slide 1: T\n\nbody\n\n{Notice(1)}\n\n# Slide 2: U\n\n## Notes\n\nfine\n", Convert(deck));
    }

    [Fact]
    public void PS_ERR_03_NotesCutInTheMiddleKeepTheParagraphsBeforeTheCut()
    {
        string notes = Pml.Part("notes", Pml.NotesBody("first", "second"));
        notes = notes[..notes.IndexOf("<a:t>second", StringComparison.Ordinal)];
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T")).NotesPart(notes).Slide(Pml.Title("U"));

        Assert.Equal($"# Slide 1: T\n\n## Notes\n\nfirst\n\n{Notice(1)}\n\n# Slide 2: U\n", Convert(deck));
    }

    [Fact]
    public void PS_ERR_03_SlideAndNotesBothDamagedHaveOneNotice()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T")).NotesPart("not xml at all").Part("ppt/slides/slide1.xml", "broken <<<");

        string markdown = Convert(deck);

        Assert.Equal($"# Slide 1\n\n{Notice(1)}\n", markdown);
    }

    [Fact]
    public void PS_ERR_03_DamagedNotesPartIsNotReadWhenNotesAreOff()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T")).NotesPart("not xml at all");

        Assert.Equal("# Slide 1: T\n", Convert(deck, new PptxMarkdownOptions { IncludeNotes = false }));
    }

    [Fact]
    public void PS_ERR_03_NotesPageWithAnotherRootIsDamaged()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T")).NotesPart(Pml.Slide(Pml.NotesBody("wrong root")));

        Assert.Equal($"# Slide 1: T\n\n{Notice(1)}\n", Convert(deck));
    }

    [Fact]
    public void PS_ERR_03_NotesMasterThatIsDamagedLeavesNotesWithoutInheritedBullets()
    {
        DeckBuilder deck = new DeckBuilder()
            .NotesMaster(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty)), Pml.Level(1, Pml.BulletChar))
            .Slide(Pml.Title("T")).Notes(Pml.NotesBody("plain"))
            .Part("ppt/notesMasters/notesMaster1.xml", "broken <<<");

        Assert.Equal("# Slide 1: T\n\n## Notes\n\nplain\n", Convert(deck));
    }

    [Fact]
    public void PS_ERR_02_SalvagedOutputDoesNotDependOnTheReadSize()
    {
        string slide = Cut(Pml.Title("T") + Pml.TextBox("before") + Pml.TextBox("Tail"), "<a:t>Tail");
        string notes = Pml.Part("notes", Pml.NotesBody("first", "second"));
        notes = notes[..notes.IndexOf("<a:t>second", StringComparison.Ordinal)];
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Title("A")).NotesPart(notes)
            .Slide(Pml.Title("B")).Part("ppt/slides/slide2.xml", slide)
            .Slide(Pml.Title("C")).Part("ppt/slides/slide3.xml", "broken <<<");
        string expected = Convert(deck);

        Assert.Contains(Notice(3), expected, StringComparison.Ordinal);
        foreach (int readSize in s_readSizes)
        {
            Assert.Equal(expected, Convert(deck, limits: new PptxLimits { LexerReadSize = readSize }));
        }
    }

    [Fact]
    public void PS_ERR_02_CorruptDeflateOutputDoesNotDependOnTheReadSize()
    {
        byte[] bytes = new DeckBuilder().Slide(Pml.Title("One")).Slide(Pml.Title(new string('a', 4000))).Slide(Pml.Title("Three")).ToBytes();
        CorruptEntry(bytes, "ppt/slides/slide2.xml");
        string expected = TestSupport.Convert.ToMarkdown(bytes);

        foreach (int readSize in s_readSizes)
        {
            Assert.Equal(expected, TestSupport.Convert.ToMarkdown(bytes, limits: new PptxLimits { LexerReadSize = readSize }));
        }
    }

    [Fact]
    public void PS_ERR_02_LimitInASlideStaysFatalAndKeepsTheOutputBeforeIt()
    {
        string rows = string.Concat(Enumerable.Range(0, 5).Select(static _ => Pml.Tr(Pml.Tc("a"))));
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("One")).Slide(Pml.Title("Two") + Pml.Table(string.Empty, 1, rows));
        using PptxDocument document = PptxDocument.Open(deck.ToStream(), new PptxLimits { MaxTableRows = 3 });
        using var output = new MemoryStream();

        PptSightException exception = Assert.Throws<PptSightException>(() => document.ConvertToMarkdown(output));

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
        Assert.StartsWith("# Slide 1: One\n\n# Slide 2: Two\n", Encoding.UTF8.GetString(output.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public void PS_ERR_03_LimitInANotesPartStaysFatal()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Title("T")).Notes(Pml.NotesBody(new string('x', 5000)));

        PptSightException exception = TestSupport.Convert.Fails(deck.ToBytes(), limits: new PptxLimits { MaxSlidePartBytes = 4000 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_ERR_03_NotesSharedByManySlidesAreReadForEachSlideAndChargeTheInflateBudget()
    {
        string notes = Pml.Part("notes", Pml.NotesBody(new string('x', 3000)));
        var deck = new DeckBuilder();
        for (int i = 0; i < 20; i++)
        {
            deck.Slide(Pml.Title("S" + i.ToString(System.Globalization.CultureInfo.InvariantCulture))).NotesPart(notes);
        }

        PptSightException exception = TestSupport.Convert.Fails(deck.ToBytes(), limits: new PptxLimits { MaxInflateBytes = 30_000 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    // Overwrites bytes inside the compressed data of one entry. The local header is 30 bytes plus the name and the extra field.
    private static void CorruptEntry(byte[] bytes, string name)
    {
        byte[] marker = Encoding.ASCII.GetBytes(name);
        int nameAt = bytes.AsSpan().IndexOf(marker);
        int dataStart = nameAt + marker.Length;
        for (int i = 0; i < 24; i++)
        {
            bytes[dataStart + 4 + i] = 0xFF;
        }
    }
}
