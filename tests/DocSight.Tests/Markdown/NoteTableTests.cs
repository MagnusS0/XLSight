using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// The table of notes that show something (D5, D8). The probe reads each notes part before the body. Slice 4 only reads the notes: the output does not change.
public sealed class NoteTableTests
{
    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Entry(bool Endnote, int Id, uint Ordinal);

    private static (Entry[] Records, bool Capped, bool FootnotesStopped, bool EndnotesStopped) Probe(byte[] docx, DocxLimits? limits = null)
    {
        using var stream = new MemoryStream(docx);
        using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream, limits), new DocxMarkdownOptions());
        NoteTable notes = conversion.Notes;
        var records = new Entry[notes.Count];
        for (int i = 0; i < records.Length; i++)
        {
            records[i] = new Entry(notes[i].IsEndnote, notes[i].Id, notes[i].Ordinal);
        }

        return (records, notes.Capped, conversion.ProbeStopped(endnotes: false), conversion.ProbeStopped(endnotes: true));
    }

    private static Entry[] Footnotes(params string[] notes) => Probe(DocxWithNotes(PT("body"), footnotes: NotesXml.Footnotes(notes))).Records;

    private static string Plain(string content) => Note("1", content);

    private static string Hidden(string text) => P(R(text, "<w:vanish/>"));

    // ---- Which notes get a record ----

    [Fact]
    public void MD_NOTE_02_NoteWithoutTextTakesNoRecord()
    {
        Entry[] records = Footnotes(Note("1", "<w:p/>"), Note("2", PT("   ")), Note("3", PT("")), Note("4", "<w:p><w:r><w:t/></w:r></w:p>"));

        Assert.Empty(records);
    }

    [Fact]
    public void MD_NOTE_02_NoteWithOneWordTakesARecord()
    {
        Entry[] records = Footnotes(Note("7", PT("word")));

        Assert.Equal([new Entry(false, 7, 0)], records);
    }

    [Fact]
    public void MD_NOTE_02_NoteWithOnlyHiddenTextTakesNoRecord()
    {
        Assert.Empty(Footnotes(Note("1", Hidden("secret"))));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithOnlyDeletedTextTakesNoRecord()
    {
        Assert.Empty(Footnotes(Note("1", "<w:p><w:del w:id=\"1\" w:author=\"a\"><w:r><w:delText>gone</w:delText></w:r></w:del></w:p>")));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithOnlyAnInsertedRunTakesARecord()
    {
        Assert.Single(Footnotes(Note("1", "<w:p><w:ins w:id=\"1\" w:author=\"a\"><w:r><w:t>new</w:t></w:r></w:ins></w:p>")));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithOnlyPlaceholderTextTakesARecord()
    {
        Assert.Single(Footnotes(Note("1", P(Sdt("<w:showingPlcHdr/>", R("Click here to enter text"))))));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithOnlyACheckBoxTakesARecord()
    {
        Assert.Single(Footnotes(Note("1", P(Sdt("<w14:checkbox><w14:checked w14:val=\"0\"/></w14:checkbox>", R("☐"))))));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithOnlyAFormFieldCheckBoxTakesARecord()
    {
        const string field = "<w:r><w:fldChar w:fldCharType=\"begin\"><w:ffData><w:checkBox><w:default w:val=\"0\"/></w:checkBox></w:ffData></w:fldChar></w:r>";

        Assert.Single(Footnotes(Note("1", P(field))));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithOnlyAFieldInstructionTakesNoRecord()
    {
        const string field = "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText>PAGE</w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";

        Assert.Empty(Footnotes(Note("1", P(field))));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithOnlyASymbolTakesARecord()
    {
        Assert.Single(Footnotes(Note("1", P("<w:r><w:sym w:font=\"Symbol\" w:char=\"F0B7\"/></w:r>"))));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithTextAfterAnEmptyFirstParagraphTakesARecord()
    {
        Assert.Single(Footnotes(Note("1", "<w:p/>" + PT("later"))));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithAParagraphWhoseMarkIsDeletedAndTextTakesARecord()
    {
        Assert.Single(Footnotes(Note("1", PWith("<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>", R("held text")))));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithAHyperlinkTakesARecord()
    {
        Assert.Single(Footnotes(Note("1", P(LinkWith("rId9", "", R("label"))))));
    }

    // ---- Tables in notes (review B4) ----

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsOnlyATableWithTextTakesARecord()
    {
        Assert.Single(Footnotes(Note("1", Table(Row("a", "b")))));
    }

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsOnlyATableWithEmptyCellsTakesNoRecord()
    {
        Assert.Empty(Footnotes(Note("1", Table(Row("", "")))));
    }

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsOnlyATableWithoutRowsTakesNoRecord()
    {
        Assert.Empty(Footnotes(Note("1", "<w:tbl><w:tblGrid><w:gridCol w:w=\"1000\"/></w:tblGrid></w:tbl>")));
    }

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsOnlyATableWhoseTextIsInADeletedRowTakesNoRecord()
    {
        Assert.Empty(Footnotes(Note("1", Table(TrWith(DeletedRow, Cell("gone"))))));
    }

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsATableWithTextInARowThatIsNotDeletedTakesARecord()
    {
        Assert.Single(Footnotes(Note("1", Table(TrWith(DeletedRow, Cell("gone")), Row("kept")))));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithATableInsideACellTakesARecordWhenTheInnerTableHasText()
    {
        Assert.Single(Footnotes(Note("1", Table(Tr(Tc("<w:p/>" + Table(Row("inner"))))))));
    }

    // ---- Text boxes in notes ----

    [Fact]
    public void MD_NOTE_02_NoteWhoseOnlyTextIsInAShownTextBoxTakesARecord()
    {
        Assert.Single(Footnotes(Note("1", P(StoryHarness.Box(PT("in the box"))))));
    }

    [Fact]
    public void MD_NOTE_02_NoteWhoseOnlyTextIsInATextBoxWithAHiddenAnchorTakesNoRecord()
    {
        string box = "<w:r><w:rPr><w:vanish/></w:rPr>" + StoryHarness.Drawing(PT("in the box")) + "</w:r>";

        Assert.Empty(Footnotes(Note("1", P(box))));
    }

    // ---- Types, ids and order ----

    [Fact]
    public void MD_NOTE_02_SeparatorAndContinuationNotesTakeNoRecordWhateverTheirIds()
    {
        Entry[] records = Footnotes(
            Note("5", PT("x"), type: "separator"),
            Note("6", PT("x"), type: "continuationSeparator"),
            Note("7", PT("x"), type: "continuationNotice"),
            Note("8", PT("real")));

        Assert.Equal([new Entry(false, 8, 3)], records);
    }

    [Fact]
    public void MD_NOTE_02_TheSeparatorsThatWordWritesAreNotNotes()
    {
        Entry[] records = Probe(DocxWithNotes(PT("body"), footnotes: NotesXml.Footnotes(Separators() + TextNote(1, "first")))).Records;

        Assert.Equal([new Entry(false, 1, 2)], records);
    }

    [Fact]
    public void MD_NOTE_02_NoteWithTypeNormalTakesARecord()
    {
        Assert.Single(Footnotes(Note("1", PT("x"), type: "normal")));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithoutAnIdTakesNoRecord()
    {
        Assert.Empty(Footnotes(Note(null, PT("x"))));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1.5")]
    [InlineData("99999999999")]
    [InlineData(" 1")]
    public void MD_NOTE_02_NoteWhoseIdIsNotA32BitIntegerTakesNoRecord(string id)
    {
        Assert.Empty(Footnotes(Note(id, PT("x"))));
    }

    [Theory]
    [InlineData("-3", -3)]
    [InlineData("0", 0)]
    [InlineData("2147483647", int.MaxValue)]
    [InlineData("-2147483648", int.MinValue)]
    public void MD_NOTE_02_NoteWhoseIdIsAnyInt32TakesARecord(string id, int expected)
    {
        Entry[] records = Footnotes(Note(id, PT("x")));

        Assert.Equal([new Entry(false, expected, 0)], records);
    }

    [Fact]
    public void MD_NOTE_02_FirstNonBlankDefinitionOfAnIdWins()
    {
        Entry[] records = Footnotes(Note("1", PT("first")), Note("1", PT("second")));

        Assert.Equal([new Entry(false, 1, 0)], records);
    }

    [Fact]
    public void MD_NOTE_02_BlankFirstDefinitionDoesNotHideALaterDefinitionOfTheSameId()
    {
        Entry[] records = Footnotes(Note("1", "<w:p/>"), Note("1", PT("real")));

        Assert.Equal([new Entry(false, 1, 1)], records);
    }

    [Fact]
    public void MD_NOTE_02_DuplicateDoesNotUseUpASlot()
    {
        using var stream = new MemoryStream(DocxWithNotes(PT("body"), footnotes: NotesXml.Footnotes(TextNote(1, "a"), TextNote(1, "b"), TextNote(1, "c"), TextNote(2, "d"))));
        using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream, new DocxLimits { MaxNotes = 2 }), new DocxMarkdownOptions());

        Assert.Equal(2, conversion.Notes.Count);
        Assert.False(conversion.Notes.Capped);
    }

    [Fact]
    public void MD_NOTE_02_FootnoteAndEndnoteWithTheSameIdAreTwoNotes()
    {
        (Entry[] records, _, _, _) = Probe(DocxWithNotes(PT("body"), NotesXml.Footnotes(TextNote(1, "f")), NotesXml.Endnotes(TextNote(1, "e", endnote: true))));

        Assert.Equal([new Entry(false, 1, 0), new Entry(true, 1, 0)], records);
    }

    [Fact]
    public void MD_NOTE_02_RecordsAreSortedByKindAndIdWhateverTheOrderInThePart()
    {
        (Entry[] records, _, _, _) = Probe(DocxWithNotes(
            PT("body"),
            NotesXml.Footnotes(TextNote(30, "c"), TextNote(10, "a"), TextNote(20, "b")),
            NotesXml.Endnotes(TextNote(2, "y", endnote: true), TextNote(1, "x", endnote: true))));

        Assert.Equal(
            [new Entry(false, 10, 1), new Entry(false, 20, 2), new Entry(false, 30, 0), new Entry(true, 1, 1), new Entry(true, 2, 0)],
            records);
    }

    [Fact]
    public void MD_NOTE_02_EndnotesInAFootnotesPartAreNotNotes()
    {
        string part = NotesXml.Footnotes(Note("1", PT("x"), endnote: true));

        Assert.Empty(Probe(DocxWithNotes(PT("body"), footnotes: part)).Records);
    }

    [Fact]
    public void MD_NOTE_02_NotesInsideAWrapperElementAreNotNotes()
    {
        string part = NotesXml.Footnotes("<w:customXml>" + TextNote(1, "x") + "</w:customXml>");

        Assert.Empty(Probe(DocxWithNotes(PT("body"), footnotes: part)).Records);
    }

    // ---- The cap (D5, MD-LIM-04) ----

    [Fact]
    public void MD_LIM_04_NotesAboveTheCapTakeNoRecord()
    {
        (Entry[] records, bool capped, _, _) = Probe(
            DocxWithNotes(PT("body"), NotesXml.Footnotes(TextNote(1, "a"), TextNote(2, "b"), TextNote(3, "c"), TextNote(4, "d"), TextNote(5, "e"))),
            new DocxLimits { MaxNotes = 3 });

        Assert.Equal([new Entry(false, 1, 0), new Entry(false, 2, 1), new Entry(false, 3, 2)], records);
        Assert.True(capped);
    }

    [Fact]
    public void MD_LIM_04_TheDefaultCapIs16384Notes()
    {
        Assert.Equal(16_384, new DocxLimits().MaxNotes);
        Assert.Equal(12, Unsafe.SizeOf<NoteRecord>());
    }

    [Fact]
    public void MD_LIM_04_TheNoteAfterTheLastSlotOfTheDefaultCapTakesNoRecord()
    {
        var part = new StringBuilder();
        for (int id = 1; id <= 16_385; id++)
        {
            part.Append(string.Create(CultureInfo.InvariantCulture, $"<w:footnote w:id=\"{id}\"><w:p><w:r><w:t>n</w:t></w:r></w:p></w:footnote>"));
        }

        (Entry[] records, bool capped, _, _) = Probe(DocxWithNotes(PT("body"), NotesXml.Footnotes(part.ToString())));

        Assert.Equal(16_384, records.Length);
        Assert.Equal(16_384, records[^1].Id);
        Assert.True(capped);
    }

    [Fact]
    public void MD_LIM_04_BlankNotesCannotUseUpTheCap()
    {
        var part = new StringBuilder();
        for (int id = 1; id <= 100_000; id++)
        {
            part.Append(string.Create(CultureInfo.InvariantCulture, $"<w:footnote w:id=\"{id}\"><w:p/></w:footnote>"));
        }

        part.Append("<w:footnote w:id=\"100001\"><w:p><w:r><w:t>real</w:t></w:r></w:p></w:footnote>");

        (Entry[] records, bool capped, _, _) = Probe(DocxWithNotes(PT("body"), NotesXml.Footnotes(part.ToString())));

        Assert.Equal([new Entry(false, 100_001, 100_000)], records);
        Assert.False(capped);
    }

    [Fact]
    public void MD_LIM_04_NotesInReverseOrderOfIdAreAllRecorded()
    {
        var part = new StringBuilder();
        for (int id = 3000; id >= 1; id--)
        {
            part.Append(string.Create(CultureInfo.InvariantCulture, $"<w:footnote w:id=\"{id}\"><w:p><w:r><w:t>n</w:t></w:r></w:p></w:footnote>"));
        }

        (Entry[] records, _, _, _) = Probe(DocxWithNotes(PT("body"), NotesXml.Footnotes(part.ToString())));

        Assert.Equal(3000, records.Length);
        Assert.Equal(Enumerable.Range(1, 3000), records.Select(static r => r.Id));
    }

    // ---- Parts that are missing or damaged ----

    [Fact]
    public void MD_NOTE_02_DocumentWithoutANotesPartHasAnEmptyTable()
    {
        (Entry[] records, bool capped, bool footnotesStopped, bool endnotesStopped) = Probe(DocxWithNotes(PT("body")));

        Assert.Empty(records);
        Assert.False(capped || footnotesStopped || endnotesStopped);
    }

    [Fact]
    public void MD_NOTE_02_RelationshipToAMissingPartGivesAnEmptyTableAndAConvertibleDocument()
    {
        byte[] docx = DocxWithNotes(PT("body"), footnotesTarget: "missing.xml");

        Assert.Empty(Probe(docx).Records);
        Assert.Equal("body\n", Convert(docx));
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

        Assert.Empty(Probe(docx).Records);
    }

    [Fact]
    public void MD_NOTE_02_NotesRelationshipThatPointsAtTheMainPartGivesAnEmptyTable()
    {
        byte[] docx = DocxWithNotes(PT("body"), footnotes: NotesXml.Footnotes(TextNote(1, "x")), footnotesTarget: "document.xml");

        Assert.Empty(Probe(docx).Records);
        Assert.Equal("body\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_PartWhoseRootIsNotTheRootOfItsKindHasNoNotes()
    {
        string wrongRoot = NotesXml.Endnotes(TextNote(1, "x", endnote: true));

        Assert.Empty(Probe(DocxWithNotes(PT("body"), footnotes: wrongRoot)).Records);
    }

    [Fact]
    public void MD_LIM_06_NotesPartWithAnUnsupportedEncodingCountsAsAbsent()
    {
        string latin = NotesXml.Footnotes(TextNote(1, "x")).Replace("encoding=\"UTF-8\"", "encoding=\"ISO-8859-1\"", StringComparison.Ordinal);
        byte[] docx = DocxWithNotes(PT("body"), footnotes: latin, endnotes: NotesXml.Endnotes(TextNote(1, "e", endnote: true)));

        (Entry[] records, _, bool footnotesStopped, _) = Probe(docx);

        Assert.Equal([new Entry(true, 1, 0)], records);
        Assert.False(footnotesStopped);
        Assert.Equal("body\n\n[^1]: e\n", Convert(docx));
    }

    [Fact]
    public void MD_LIM_06_NotesPartThatEndsInsideAnElementKeepsTheNotesBeforeTheDamage()
    {
        string cut = NotesXml.Footnotes(TextNote(1, "a"), TextNote(2, "b"));
        cut = cut[..cut.LastIndexOf("</w:t>", StringComparison.Ordinal)];

        Assert.Equal([new Entry(false, 1, 0), new Entry(false, 2, 1)], Probe(DocxWithNotes(PT("body"), footnotes: cut)).Records);
    }

    [Fact]
    public void MD_NOTE_02_StrictNotesPartIsRead()
    {
        string strict = NotesXml.Footnotes(TextNote(1, "x")).Replace(DocxBuilder.TransitionalWordNamespace, DocxBuilder.StrictWordNamespace, StringComparison.Ordinal);

        Assert.Single(Probe(DocxWithNotes(PT("body"), footnotes: strict)).Records);
    }

    [Fact]
    public void MD_NOTE_02_NotesPartsWithNamespacePrefixesOtherThanWAreRead()
    {
        string part = $"<?xml version=\"1.0\"?><x:footnotes xmlns:x=\"{DocxBuilder.TransitionalWordNamespace}\"><x:footnote x:id=\"4\"><x:p><x:r><x:t>x</x:t></x:r></x:p></x:footnote></x:footnotes>";

        Assert.Equal([new Entry(false, 4, 0)], Probe(DocxWithNotes(PT("body"), footnotes: part)).Records);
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

    [Fact]
    public void MD_DOC_08_ProbeReportsNothingToTheRecorder()
    {
        string body = PT("visible") + P(R("secret", "<w:vanish/>"), R(" shown"));
        string hiddenNote = Note("1", Hidden("secret note") + P(Sdt("<w:showingPlcHdr/>", R("placeholder"))) + Table(TrWith(DeletedRow, Cell("gone"))));
        string notes = NotesXml.Footnotes(hiddenNote + TextNote(2, "note text") + Note("3", PWith(NumberingXml.NumPr(1, 0), R("item"))));

        string expected = Sidecar(DocxWithoutNotes(body, numbering: s_numbering));
        string actual = Sidecar(DocxWithNotes(body, notes, NotesXml.Endnotes(TextNote(1, "end", endnote: true)), numbering: s_numbering));

        // The body reports the same entries. The entries of the notes come after them, from the second pass, and not from the probe.
        Assert.NotEmpty(expected);
        Assert.StartsWith(expected, actual, StringComparison.Ordinal);
    }

    private static string Sidecar(byte[] docx)
    {
        using var sidecar = new MemoryStream();
        using (var recorder = new DeviationRecorder(sidecar))
        {
            _ = Convert(docx, Options(deviations: recorder));
        }

        return Encoding.UTF8.GetString(sidecar.ToArray());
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
        Assert.True(table.Capped);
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
