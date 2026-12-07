using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Note references in the body, and the definitions that follow it (MD-NOTE-01 to MD-NOTE-03).
public sealed class NoteReferenceTests
{
    private static string Footnotes(params string[] notes) => NotesXml.Footnotes(Separators() + string.Concat(notes));

    private static string Endnotes(params string[] notes) => NotesXml.Endnotes(Separators(endnote: true) + string.Concat(notes));

    // ---- MD-NOTE-01: numbers ----

    [Fact]
    public void MD_NOTE_01_NumberFollowsTheFirstReferenceInTheText_NotTheId()
    {
        string body = P(R("a"), FootnoteRef(2), R(" b"), FootnoteRef(1));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "note one"), TextNote(2, "note two")));

        Assert.Equal("a[^1] b[^2]\n\n[^2]: note one\n\n[^1]: note two\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_01_FootnotesAndEndnotesShareOneSequence()
    {
        string body = P(R("a"), EndnoteRef(1), R(" b"), FootnoteRef(1), R(" c"), EndnoteRef(2));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "foot")), Endnotes(TextNote(1, "end one", endnote: true), TextNote(2, "end two", endnote: true)));

        Assert.Equal("a[^1] b[^2] c[^3]\n\n[^2]: foot\n\n[^1]: end one\n\n[^3]: end two\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_01_RepeatedReferenceKeepsItsNumberAndWritesOneDefinition()
    {
        string body = P(R("a"), FootnoteRef(1)) + P(R("b"), FootnoteRef(2), R(" c"), FootnoteRef(1));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "one"), TextNote(2, "two")));

        Assert.Equal("a[^1]\n\nb[^2] c[^1]\n\n[^1]: one\n\n[^2]: two\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_01_ReferenceInATableCellAndInAHeadingCounts()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));
        string body = Table(Tr(Tc(P(R("cell"), FootnoteRef(1))))) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Head"), FootnoteRef(2));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "one"), TextNote(2, "two")), styles: styles);

        string markdown = Convert(docx);

        Assert.Contains("cell[^1]", markdown, StringComparison.Ordinal);
        Assert.Contains("# Head[^2]\n", markdown, StringComparison.Ordinal);
        Assert.EndsWith("\n\n[^1]: one\n\n[^2]: two\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_NOTE_01_ReferenceInATextBoxCountsInSourceOrder()
    {
        string box = "<w:r><w:drawing><wp:inline><a:graphic><a:graphicData><wps:wsp><wps:txbx><w:txbxContent>" + P(R("in box"), FootnoteRef(2)) + "</w:txbxContent></wps:txbx></wps:wsp></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";
        string body = P(R("before"), FootnoteRef(1), box, R(" after"));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "one"), TextNote(2, "two")));

        string markdown = Convert(docx);

        Assert.Contains("in box[^2]", markdown, StringComparison.Ordinal);
        Assert.StartsWith("before[^1]", markdown, StringComparison.Ordinal);
        Assert.EndsWith("[^1]: one\n\n[^2]: two\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_NOTE_01_ReferenceInTheTextOfANoteIsNumberedWhenItsHostIsWritten()
    {
        string body = P(R("a"), FootnoteRef(1));
        byte[] docx = DocxWithNotes(body, Footnotes(Note("1", P(R("host"), FootnoteRef(2))), TextNote(2, "inner")));

        Assert.Equal("a[^1]\n\n[^1]: host[^2]\n\n[^2]: inner\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_01_CustomMarkFollowsIsIgnoredAndTheMarkIsOrdinaryText()
    {
        string body = P(R("a"), "<w:r><w:footnoteReference w:customMarkFollows=\"1\" w:id=\"1\"/><w:t>*</w:t></w:r>");
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "one")));

        Assert.Equal("a[^1]*\n\n[^1]: one\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_01_ManyReferencesInOneParagraphAreAllWrittenWhenTheBufferHoldsFewItems()
    {
        string body = P(string.Concat(Enumerable.Range(1, 30).Select(static i => R("w" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " ") + FootnoteRef(1))));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "one")));

        string markdown = Convert(docx, Options(new DocSight.Internal.Package.DocxLimits { ParagraphBufferItems = 8 }));

        Assert.Equal(30, markdown[..markdown.IndexOf("\n\n[^1]: one", StringComparison.Ordinal)].Split("[^1]").Length - 1);
        Assert.EndsWith("\n\n[^1]: one\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_NOTE_01_ParagraphThatHoldsOnlyAReferenceWritesIt()
    {
        byte[] docx = DocxWithNotes(P(FootnoteRef(1)) + PT("next"), Footnotes(TextNote(1, "one")));

        Assert.Equal("[^1]\n\nnext\n\n[^1]: one\n", Convert(docx));
    }

    // ---- MD-NOTE-02: notes without a definition ----

    [Fact]
    public void MD_NOTE_02_ReferenceToABlankNoteWritesNothing()
    {
        string body = P(R("a"), FootnoteRef(1), R(" b"), FootnoteRef(2));
        byte[] docx = DocxWithNotes(body, Footnotes(BlankNote(1), TextNote(2, "two")));

        Assert.Equal("a b[^1]\n\n[^1]: two\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_ReferenceToAMissingNoteOrToASeparatorWritesNothing()
    {
        string body = P(R("a"), FootnoteRef(9), R(" b"), FootnoteRef(-1), R(" c"), FootnoteRef(0), R(" d"), EndnoteRef(1));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "one")));

        Assert.Equal("a b c d\n\n[^1]: one\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_ReferenceWithoutANotesPartWritesNothing()
    {
        Assert.Equal("a b\n", Convert(DocxWithNotes(P(R("a"), FootnoteRef(1), R(" b")))));
    }

    [Fact]
    public void MD_NOTE_02_FirstNonBlankDefinitionOfAnIdWins()
    {
        string body = P(R("a"), FootnoteRef(1));
        byte[] docx = DocxWithNotes(body, Footnotes(BlankNote(1), TextNote(1, "second"), TextNote(1, "third")));

        Assert.Equal("a[^1]\n\n[^1]: second\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_NoteThatNoReferenceNamesIsWrittenAtItsFilePositionWithTheNextNumber()
    {
        string body = P(R("a"), FootnoteRef(2));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "unreferenced"), TextNote(2, "referenced"), TextNote(3, "also unreferenced")));

        Assert.Equal("a[^1]\n\n[^2]: unreferenced\n\n[^1]: referenced\n\n[^3]: also unreferenced\n", Convert(docx));
    }

    // ---- Suppressed references (MD-DOC-05, D4) ----

    [Fact]
    public void MD_DOC_05_ReferenceInAHiddenRunIsDroppedAndSoIsItsNote()
    {
        string body = P(R("a"), FootnoteRef(1, "<w:vanish/>"), R(" b"), FootnoteRef(2));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "only hidden"), TextNote(2, "shown")));

        Assert.Equal("a b[^1]\n\n[^1]: shown\n", Convert(docx));
    }

    [Fact]
    public void MD_DOC_05_NoteWithAHiddenAndAShownReferenceIsKept()
    {
        string body = P(R("a"), FootnoteRef(1, "<w:vanish/>"), R(" b"), FootnoteRef(1));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "kept")));

        Assert.Equal("a b[^1]\n\n[^1]: kept\n", Convert(docx));
    }

    [Fact]
    public void MD_SPC_02_ReferenceInAPlaceholderIsKept()
    {
        string body = P(R("a")) + P(Sdt("<w:showingPlcHdr/>", R("hint") + FootnoteRef(1)));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "gone")));

        Assert.Equal("a\n\n<!-- placeholder -->\nhint[^1]<!-- /placeholder -->\n\n[^1]: gone\n", Convert(docx));
    }

    [Fact]
    public void MD_SPC_04_ReferenceInADeletedRowIsDropped()
    {
        string body = PT("a") + Table(TrWith(DeletedRow, Tc(P(R("x"), FootnoteRef(1)))), Row("y"));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "gone")));

        string markdown = Convert(docx);

        Assert.DoesNotContain("[^", markdown, StringComparison.Ordinal);
    }

    // ---- MD-NOTE-03: definitions ----

    [Fact]
    public void MD_NOTE_03_DefinitionsFollowTheBodyInFileOrderAndEndnotesFollowFootnotes()
    {
        string body = P(R("a"), EndnoteRef(1), FootnoteRef(1));
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "foot")), Endnotes(TextNote(1, "end", endnote: true)));

        Assert.Equal("a[^1][^2]\n\n[^2]: foot\n\n[^1]: end\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_03_FurtherParagraphsOfADefinitionAreIndentedAndBlankLinesStayBlank()
    {
        string body = P(R("a"), FootnoteRef(1));
        byte[] docx = DocxWithNotes(body, Footnotes(Note("1", PT("first") + PT("second") + P(R("third"), "<w:r><w:br/></w:r>", R("fourth")))));

        Assert.Equal("a[^1]\n\n[^1]: first\n\n    second\n\n    third\\\n    fourth\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_03_DefinitionWithALinkUsesTheRelationshipsOfTheNotesPart()
    {
        string body = P(R("a"), FootnoteRef(1));
        string notes = Footnotes(Note("1", P(Link("rId5", R("see here")))));
        byte[] docx = DocxWithNotes(body, notes, footnoteRelationships: NoteLinks(("rId5", "http://note.example/")));

        Assert.Equal("a[^1]\n\n[^1]: [see here](http://note.example/)\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_03_StrictNotesPartIsWritten()
    {
        string strict = Footnotes(TextNote(1, "strict")).Replace(DocxBuilder.TransitionalWordNamespace, DocxBuilder.StrictWordNamespace, StringComparison.Ordinal);

        Assert.Equal("a[^1]\n\n[^1]: strict\n", Convert(DocxWithNotes(P(R("a"), FootnoteRef(1)), strict)));
    }

    [Fact]
    public void MD_NOTE_03_NoteThatIsTheOnlyContentIsNotPrecededByABlankLine()
    {
        Assert.Equal("[^1]: x\n", Convert(DocxWithNotes(string.Empty, Footnotes(TextNote(1, "x")))));
    }

    [Fact]
    public void MD_NOTE_03_LeadingBlankParagraphOfANoteDoesNotMoveThePrefix()
    {
        string body = P(R("a"), FootnoteRef(1));
        byte[] docx = DocxWithNotes(body, Footnotes(Note("1", "<w:p/>" + PT("text"))));

        Assert.Equal("a[^1]\n\n[^1]: text\n", Convert(docx));
    }

    // ---- MD-ORD-02: one block for each definition ----

    [Fact]
    public void MD_ORD_02_DefinitionIsOneBlockAfterTheBody()
    {
        string body = P(R("a"), FootnoteRef(1));
        byte[] docx = DocxWithNotes(body, Footnotes(Note("1", PT("one") + PT("two")), TextNote(2, "unreferenced")));
        var log = new BlockLog();

        string markdown = Convert(docx, Options(observer: log));

        Assert.Equal("a[^1]\n\n[^1]: one\n\n    two\n\n[^2]: unreferenced\n", markdown);
        Assert.Equal([(0, DocSight.Internal.Diagnostics.BlockKind.Paragraph), (1, DocSight.Internal.Diagnostics.BlockKind.NoteDefinition), (2, DocSight.Internal.Diagnostics.BlockKind.NoteDefinition)], log.Blocks.Select(static b => (b.Ordinal, b.Kind)));
        Assert.Equal(markdown.IndexOf("[^1]: one", StringComparison.Ordinal), log.Blocks[1].Offset);
        Assert.Equal(markdown.IndexOf("[^2]: unref", StringComparison.Ordinal), log.Blocks[2].Offset);
    }
}
