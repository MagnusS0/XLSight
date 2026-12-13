using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Which notes show something (MD-NOTE-02), as the definitions in the output show it, and the table that records them.
public sealed class NoteTableTests
{
    // A document whose body is one paragraph, with the given notes in its footnotes part. Every note that shows something writes a
    // definition, with or without a reference (MD-NOTE-03), so the definitions show which notes the probe kept.
    private static string Footnotes(params string[] notes) => Convert(DocxWithNotes(PT("body"), footnotes: NotesXml.Footnotes(notes)));

    private static int Definitions(string markdown) => markdown.Split('\n').Count(static line => line.StartsWith("[^", StringComparison.Ordinal));

    private static string Hidden(string text) => P(R(text, "<w:vanish/>"));

    // Footnotes with the given ids. Each paragraph holds the id of its note as text, unless a paragraph is given.
    private static string NumberedNotes(IEnumerable<int> ids, string? paragraph = null)
    {
        var part = new StringBuilder();
        foreach (int id in ids)
        {
            part.Append(CultureInfo.InvariantCulture, $"<w:footnote w:id=\"{id}\">{paragraph ?? PT(id.ToString(CultureInfo.InvariantCulture))}</w:footnote>");
        }

        return part.ToString();
    }

    // ---- Which notes are written ----

    // The notes of one footnotes part, and how many definitions they write.
    public static TheoryData<string, int> RecordCases => new()
    {
        // A note without text is blank.
        { Note("1", "<w:p/>") + Note("2", PT("   ")) + Note("3", PT("")) + Note("4", "<w:p><w:r><w:t/></w:r></w:p>"), 0 },
        // A note with only hidden text is blank.
        { Note("1", Hidden("secret")), 0 },
        // A note with only deleted text is blank.
        { Note("1", "<w:p><w:del w:id=\"1\" w:author=\"a\"><w:r><w:delText>gone</w:delText></w:r></w:del></w:p>"), 0 },
        // A note with only an inserted run is written.
        { Note("1", "<w:p><w:ins w:id=\"1\" w:author=\"a\"><w:r><w:t>new</w:t></w:r></w:ins></w:p>"), 1 },
        // A note with only placeholder text is written.
        { Note("1", P(Sdt("<w:showingPlcHdr/>", R("Click here to enter text")))), 1 },
        // A note with only a check box is written.
        { Note("1", P(Sdt("<w14:checkbox><w14:checked w14:val=\"0\"/></w14:checkbox>", R("☐")))), 1 },
        // A note with only a form-field check box is written.
        { Note("1", P("<w:r><w:fldChar w:fldCharType=\"begin\"><w:ffData><w:checkBox><w:default w:val=\"0\"/></w:checkBox></w:ffData></w:fldChar></w:r>")), 1 },
        // A note with only a field instruction is blank.
        { Note("1", P("<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText>PAGE</w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>")), 0 },
        // A note with only a symbol is written.
        { Note("1", P("<w:r><w:sym w:font=\"Symbol\" w:char=\"F0B7\"/></w:r>")), 1 },
        // A note with text after an empty first paragraph is written.
        { Note("1", "<w:p/>" + PT("later")), 1 },
        // A note with a paragraph whose mark is deleted, and text, is written.
        { Note("1", PWith("<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>", R("held text"))), 1 },
        // A note with a hyperlink is written.
        { Note("1", P(LinkWith("rId9", "", R("label")))), 1 },
        // Tables in notes: a table with text is written.
        { Note("1", Table(Row("a", "b"))), 1 },
        // A table with empty cells is blank.
        { Note("1", Table(Row("", ""))), 0 },
        // A table without rows is blank.
        { Note("1", "<w:tbl><w:tblGrid><w:gridCol w:w=\"1000\"/></w:tblGrid></w:tbl>"), 0 },
        // A table whose text is in a deleted row is blank.
        { Note("1", Table(TrWith(DeletedRow, Cell("gone")))), 0 },
        // A table with text in a row that is not deleted is written.
        { Note("1", Table(TrWith(DeletedRow, Cell("gone")), Row("kept"))), 1 },
        // A table inside a cell is written when the inner table has text.
        { Note("1", Table(Tr(Tc("<w:p/>" + Table(Row("inner")))))), 1 },
        // Text boxes in notes: text in a shown text box is written.
        { Note("1", P(StoryHarness.Box(PT("in the box")))), 1 },
        // Text in a text box with a hidden anchor is blank.
        { Note("1", P("<w:r><w:rPr><w:vanish/></w:rPr>" + StoryHarness.Drawing(PT("in the box")) + "</w:r>")), 0 },
    };

    [Theory]
    [MemberData(nameof(RecordCases))]
    public void MD_NOTE_02_NoteIsWrittenOnlyWhenItShowsSomething(string notes, int expectedDefinitions)
    {
        Assert.Equal(expectedDefinitions, Definitions(Footnotes(notes)));
    }

    // ---- Which elements are notes ----

    // The elements of one footnotes part, and how many definitions they write.
    public static TheoryData<string, int> NoteElementCases => new()
    {
        // A note with type "normal" is written.
        { Note("1", PT("x"), type: "normal"), 1 },
        // A note without an id is skipped.
        { Note(null, PT("x")), 0 },
        // A note whose id is not a 32-bit integer is skipped.
        { Note("abc", PT("x")), 0 },
        { Note("", PT("x")), 0 },
        { Note("1.5", PT("x")), 0 },
        { Note("99999999999", PT("x")), 0 },
        { Note(" 1", PT("x")), 0 },
        // Endnotes in a footnotes part are not notes.
        { Note("1", PT("x"), endnote: true), 0 },
        // Notes inside a wrapper element are not notes.
        { "<w:customXml>" + TextNote(1, "x") + "</w:customXml>", 0 },
    };

    [Theory]
    [MemberData(nameof(NoteElementCases))]
    public void MD_NOTE_02_OnlyAFootnoteElementOfThePartWithAnInt32IdIsANote(string notes, int expectedDefinitions)
    {
        Assert.Equal(expectedDefinitions, Definitions(Footnotes(notes)));
    }

    // ---- Types, ids and order ----

    [Fact]
    public void MD_NOTE_02_SeparatorAndContinuationNotesAreSkippedWhateverTheirIds()
    {
        string markdown = Footnotes(
            Note("5", PT("x"), type: "separator"),
            Note("6", PT("x"), type: "continuationSeparator"),
            Note("7", PT("x"), type: "continuationNotice"),
            Note("8", PT("real")));

        Assert.Equal("body\n\n[^1]: real\n", markdown);
    }

    [Fact]
    public void MD_NOTE_02_TheSeparatorsThatWordWritesAreNotNotes()
    {
        Assert.Equal("body\n\n[^1]: first\n", Footnotes(Separators() + TextNote(1, "first")));
    }

    [Theory]
    [InlineData("-3")]
    [InlineData("0")]
    [InlineData("2147483647")]
    [InlineData("-2147483648")]
    public void MD_NOTE_02_NoteWhoseIdIsAnyInt32IsFoundByItsReference(string id)
    {
        string body = P(R("text"), $"<w:r><w:footnoteReference w:id=\"{id}\"/></w:r>");

        Assert.Equal("text[^1]\n\n[^1]: x\n", Convert(DocxWithNotes(body, NotesXml.Footnotes(Note(id, PT("x"))))));
    }

    [Fact]
    public void MD_NOTE_02_FirstNonBlankDefinitionOfAnIdWins()
    {
        string body = P(R("text"), FootnoteRef(1));

        Assert.Equal("text[^1]\n\n[^1]: first\n", Convert(DocxWithNotes(body, NotesXml.Footnotes(TextNote(1, "first"), TextNote(1, "second")))));
    }

    [Fact]
    public void MD_NOTE_02_BlankFirstDefinitionDoesNotHideALaterDefinitionOfTheSameId()
    {
        string body = P(R("text"), FootnoteRef(1));

        Assert.Equal("text[^1]\n\n[^1]: real\n", Convert(DocxWithNotes(body, NotesXml.Footnotes(BlankNote(1), TextNote(1, "real")))));
    }

    [Fact]
    public void MD_NOTE_02_DuplicateDoesNotUseUpASlot()
    {
        byte[] docx = DocxWithNotes(PT("body"), footnotes: NotesXml.Footnotes(TextNote(1, "a"), TextNote(1, "b"), TextNote(1, "c"), TextNote(2, "d")));

        Assert.Equal("body\n\n[^1]: a\n\n[^2]: d\n", Convert(docx, Options(new DocxLimits { MaxNotes = 2 })));
    }

    [Fact]
    public void MD_NOTE_02_FootnoteAndEndnoteWithTheSameIdAreTwoNotes()
    {
        string body = P(R("text"), EndnoteRef(1), FootnoteRef(1));

        Assert.Equal(
            "text[^1][^2]\n\n[^2]: f\n\n[^1]: e\n",
            Convert(DocxWithNotes(body, NotesXml.Footnotes(TextNote(1, "f")), NotesXml.Endnotes(TextNote(1, "e", endnote: true)))));
    }

    [Fact]
    public void MD_NOTE_02_ReferencesFindTheirNotesWhateverTheOrderInThePart()
    {
        string body = P(R("text"), FootnoteRef(20), EndnoteRef(1), FootnoteRef(10));
        byte[] docx = DocxWithNotes(
            body,
            NotesXml.Footnotes(TextNote(30, "c"), TextNote(10, "a"), TextNote(20, "b")),
            NotesXml.Endnotes(TextNote(2, "y", endnote: true), TextNote(1, "x", endnote: true)));

        Assert.Equal("text[^1][^2][^3]\n\n[^4]: c\n\n[^3]: a\n\n[^1]: b\n\n[^5]: y\n\n[^2]: x\n", Convert(docx));
    }

    // ---- The cap (MD-LIM-04) ----

    [Fact]
    public void MD_LIM_04_NotesAboveTheCapAndTheirReferencesAreDropped()
    {
        string body = P(R("body"), FootnoteRef(4), FootnoteRef(1));
        byte[] docx = DocxWithNotes(body, NotesXml.Footnotes(TextNote(1, "a"), TextNote(2, "b"), TextNote(3, "c"), TextNote(4, "d"), TextNote(5, "e")));

        Assert.Equal("body[^1]\n\n[^1]: a\n\n[^2]: b\n\n[^3]: c\n", Convert(docx, Options(new DocxLimits { MaxNotes = 3 })));
    }

    [Fact]
    public void MD_LIM_04_TheDefaultCapIs16384Notes()
    {
        Assert.Equal(16_384, new DocxLimits().MaxNotes);
        Assert.Equal(12, Unsafe.SizeOf<NoteRecord>());
    }

    [Fact]
    public void MD_LIM_04_TheNoteAfterTheLastSlotOfTheDefaultCapIsDropped()
    {
        string markdown = Convert(DocxWithNotes(PT("body"), NotesXml.Footnotes(NumberedNotes(Enumerable.Range(1, 16_385)))));

        Assert.Equal(16_384, Definitions(markdown));
        Assert.EndsWith("\n\n[^16384]: 16384\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_04_BlankNotesCannotUseUpTheCap()
    {
        string part = NumberedNotes(Enumerable.Range(1, 100_000), "<w:p/>") + TextNote(100_001, "real");

        Assert.Equal("body\n\n[^1]: real\n", Convert(DocxWithNotes(PT("body"), NotesXml.Footnotes(part))));
    }

    [Fact]
    public void MD_LIM_04_NotesInReverseOrderOfIdAreAllFoundByTheirReferences()
    {
        string body = P(R("text"), FootnoteRef(3000), FootnoteRef(1));

        string markdown = Convert(DocxWithNotes(body, NotesXml.Footnotes(NumberedNotes(Enumerable.Range(1, 3000).Reverse()))));

        Assert.Equal(3000, Definitions(markdown));
        Assert.StartsWith("text[^1][^2]\n\n[^1]: 3000\n\n[^3]: 2999\n", markdown, StringComparison.Ordinal);
        Assert.EndsWith("\n\n[^3000]: 2\n\n[^2]: 1\n", markdown, StringComparison.Ordinal);
    }

    // ---- Parts that are missing or damaged ----

    [Fact]
    public void MD_NOTE_02_DocumentWithoutANotesPartWritesNoDefinitions()
    {
        (string markdown, DocSightException? error) = TryConvert(DocxWithNotes(PT("body")));

        Assert.Equal("body\n", markdown);
        Assert.Null(error);
    }

    [Fact]
    public void MD_NOTE_02_RelationshipToAMissingPartGivesAConvertibleDocument()
    {
        Assert.Equal("body\n", Convert(DocxWithNotes(PT("body"), footnotesTarget: "missing.xml")));
    }

    [Fact]
    public void MD_NOTE_02_PartThatIsNotRelatedToTheMainPartIsNotRead()
    {
        // Word always writes the relationship, and a part without one is not a notes part of this document.
        byte[] docx = new DocxBuilder()
            .Add("_rels/.rels", DocxBuilder.PackageRelationshipsXml())
            .Add("word/document.xml", DocumentXml(PT("body")))
            .Add("word/footnotes.xml", NotesXml.Footnotes(TextNote(1, "x")))
            .ToBytes();

        Assert.Equal("body\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_NotesRelationshipThatPointsAtTheMainPartWritesNoDefinitions()
    {
        byte[] docx = DocxWithNotes(PT("body"), footnotes: NotesXml.Footnotes(TextNote(1, "x")), footnotesTarget: "document.xml");

        Assert.Equal("body\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_PartWhoseRootIsNotTheRootOfItsKindHasNoNotes()
    {
        string wrongRoot = NotesXml.Endnotes(TextNote(1, "x", endnote: true));

        Assert.Equal("body\n", Convert(DocxWithNotes(PT("body"), footnotes: wrongRoot)));
    }

    [Fact]
    public void MD_LIM_06_NotesPartWithAnUnsupportedEncodingCountsAsAbsent()
    {
        string latin = NotesXml.Footnotes(TextNote(1, "x")).Replace("encoding=\"UTF-8\"", "encoding=\"ISO-8859-1\"", StringComparison.Ordinal);
        byte[] docx = DocxWithNotes(PT("body"), footnotes: latin, endnotes: NotesXml.Endnotes(TextNote(1, "e", endnote: true)));

        (string markdown, DocSightException? error) = TryConvert(docx);

        Assert.Equal("body\n\n[^1]: e\n", markdown);
        Assert.Null(error);
    }

    [Fact]
    public void MD_LIM_06_NotesPartThatEndsInsideAnElementKeepsTheNotesBeforeTheDamage()
    {
        string cut = NotesXml.Footnotes(TextNote(1, "a"), TextNote(2, "b"));
        cut = cut[..cut.LastIndexOf("</w:t>", StringComparison.Ordinal)];

        Assert.Equal("body\n\n[^1]: a\n\n[^2]: b\n", Convert(DocxWithNotes(PT("body"), footnotes: cut)));
    }

    [Fact]
    public void MD_NOTE_02_StrictNotesPartIsRead()
    {
        string strict = NotesXml.Footnotes(TextNote(1, "x")).Replace(DocxBuilder.TransitionalWordNamespace, DocxBuilder.StrictWordNamespace, StringComparison.Ordinal);

        Assert.Equal("body\n\n[^1]: x\n", Convert(DocxWithNotes(PT("body"), footnotes: strict)));
    }

    [Fact]
    public void MD_NOTE_02_NotesPartsWithNamespacePrefixesOtherThanWAreRead()
    {
        string part = $"<?xml version=\"1.0\"?><x:footnotes xmlns:x=\"{DocxBuilder.TransitionalWordNamespace}\"><x:footnote x:id=\"4\"><x:p><x:r><x:t>x</x:t></x:r></x:p></x:footnote></x:footnotes>";

        Assert.Equal("body\n\n[^1]: x\n", Convert(DocxWithNotes(PT("body"), footnotes: part)));
    }

    // ---- The probe changes nothing ----

    private static readonly string s_numbering = NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Levels()) + NumberingXml.Num(1, 0));

    [Fact]
    public void MD_LST_02_ProbeDoesNotStepListCounters()
    {
        string body = PWith(NumberingXml.NumPr(1, 0), R("one")) + PWith(NumberingXml.NumPr(1, 0), R("two"));
        string numbered = Note("1", PWith(NumberingXml.NumPr(1, 0), R("note item")) + PWith(NumberingXml.NumPr(1, 0), R("another")));
        byte[] withNotes = DocxWithNotes(body, NotesXml.Footnotes(numbered), NotesXml.Endnotes(numbered.Replace("footnote", "endnote", StringComparison.Ordinal)), numbering: s_numbering);
        byte[] without = DocxWithoutNotes(body, numbering: s_numbering);

        // The probe steps no counter, so the body is the same. The definitions then count on from the body: the counters are shared (MD-LST-02).
        Assert.Equal("1. one\n2. two\n", Convert(without));
        Assert.StartsWith(Convert(without), Convert(withNotes), StringComparison.Ordinal);
        Assert.Contains("[^1]: 3. note item\n    4. another\n", Convert(withNotes), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_NOTE_02_ProbeLeavesTheOutputOfTheBodyAsItIs()
    {
        string body = PT("first") + Table(Row("a", "b")) + P(R("bold", "<w:b/>"), R(" and "), R("more", "<w:i/>")) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Head"));
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));
        string notes = NotesXml.Footnotes(Separators() + TextNote(1, "note one") + BlankNote(2) + Note("3", Table(Row("cell"))));

        string withoutNotes = Convert(DocxWithoutNotes(body, styles));

        Assert.StartsWith(withoutNotes, Convert(DocxWithNotes(body, notes, NotesXml.Endnotes(TextNote(1, "end", endnote: true)), styles)), StringComparison.Ordinal);
    }

    // ---- The table itself ----

    [Fact]
    public void Constructor_RejectsACapThatANoteNumberCannotName()
    {
        using var table = new NoteTable(ushort.MaxValue);

        Assert.Throws<ArgumentOutOfRangeException>(() => new NoteTable(ushort.MaxValue + 1));
        Assert.True(table.IsEmpty);
    }

    [Fact]
    public void TryAdd_ReportsAddedDuplicateAndCapped()
    {
        using var table = new NoteTable(2);

        Assert.Equal(NoteAddResult.Added, table.TryAdd(endnote: false, 5, 0));
        Assert.Equal(NoteAddResult.Duplicate, table.TryAdd(endnote: false, 5, 1));
        Assert.Equal(NoteAddResult.Added, table.TryAdd(endnote: true, 5, 0));
        Assert.Equal(NoteAddResult.Capped, table.TryAdd(endnote: false, 6, 2));
        Assert.Equal(2, table.Count);
    }

    [Fact]
    public void TryFind_FindsByKindAndId()
    {
        using var table = new NoteTable(100);
        table.TryAdd(endnote: false, 9, 0);
        table.TryAdd(endnote: false, -4, 1);
        table.TryAdd(endnote: true, 9, 2);

        Assert.True(table.TryFind(endnote: false, 9, out int footnote));
        Assert.Equal(0u, table[footnote].Ordinal);
        Assert.True(table.TryFind(endnote: true, 9, out int endnote));
        Assert.Equal(2u, table[endnote].Ordinal);
        Assert.True(table.TryFind(endnote: false, -4, out _));
        Assert.False(table.TryFind(endnote: true, -4, out int missing));
        Assert.Equal(-1, missing);
    }

    [Fact]
    public void HasKind_IsTrueOnlyForAKindWithARecord()
    {
        using var table = new NoteTable(10);
        Assert.False(table.HasKind(endnote: false));
        table.TryAdd(endnote: true, 1, 0);
        Assert.False(table.HasKind(endnote: false));
        Assert.True(table.HasKind(endnote: true));
        table.TryAdd(endnote: false, 1, 0);
        Assert.True(table.HasKind(endnote: false));
    }

    [Fact]
    public void RemoveKind_KeepsTheOtherKind()
    {
        using var table = new NoteTable(10);
        table.TryAdd(endnote: false, 1, 0);
        table.TryAdd(endnote: false, 2, 1);
        table.TryAdd(endnote: true, 1, 0);

        table.RemoveKind(endnote: false);

        Assert.Equal(1, table.Count);
        Assert.True(table[0].IsEndnote);
        Assert.False(table.TryFind(endnote: false, 1, out _));
    }

    [Fact]
    public void Table_GrowsPastItsFirstCapacityAndKeepsEveryRecord()
    {
        using var table = new NoteTable(16_384);
        for (int id = 0; id < 1000; id++)
        {
            Assert.Equal(NoteAddResult.Added, table.TryAdd(endnote: false, id, (uint)id));
        }

        for (int id = 0; id < 1000; id++)
        {
            Assert.True(table.TryFind(endnote: false, id, out int index));
            Assert.Equal((uint)id, table[index].Ordinal);
        }
    }
}
