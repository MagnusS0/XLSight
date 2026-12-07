using System.Globalization;
using System.Text;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

public sealed class AllocationTests
{
    // One block of every shape that the converter handles: heading, escaped text, emphasis, breaks, hidden text and symbols.
    private static string Paragraphs(int count)
    {
        var body = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            string n = i.ToString(CultureInfo.InvariantCulture);
            if (i % 7 == 3)
            {
                // Links, anchors, fields, a check box, a placeholder, and a chain of paragraphs with deleted marks. The bookmark names repeat every
                // 200 paragraphs, so that a long document holds as many distinct names as a short one: the table of link targets grows with the number
                // of names (at most 8,192), which is a cost of its own and not a cost of each paragraph.
                string name = "bm" + (i % 200).ToString(CultureInfo.InvariantCulture);
                body.Append(P(
                    "<w:bookmarkStart w:id=\"" + n + "\" w:name=\"" + name + "\"/>",
                    R("Link: "),
                    Link("rId1", R("label " + n + " [x]", "<w:b/>")),
                    BookmarkLink(name, R(" internal")),
                    Field("HYPERLINK \"https://example.com/" + n + "\"", R(" field")),
                    Field("PAGE", R(" 7")),
                    Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", R("☒")),
                    Sdt("<w:showingPlcHdr/>", R("placeholder"))));
                body.Append(PWith("<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>", R("merged ")) + PT("chain " + n));
                continue;
            }

            body.Append(i % 5 == 0
                ? PWith("<w:pStyle w:val=\"Heading1\"/>", R("Heading " + n))
                : P(
                    R("Plain text " + n + " with * star and café &amp; more. "),
                    R("bold", "<w:b/>"),
                    "<w:r><w:br/></w:r>",
                    R("# line after break", "<w:i/>"),
                    R("hidden", "<w:vanish/>"),
                    "<w:r><w:tab/><w:sym w:font=\"Symbol\" w:char=\"F0B7\"/><w:noBreakHyphen/></w:r>"));
        }

        return body.ToString();
    }

    private static byte[] Document(int paragraphs) =>
        Docx(Paragraphs(paragraphs), StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")), relationships: HyperlinkRelationships(("rId1", "https://example.com/a")));

    private static long Allocated(byte[] docx)
    {
        using var stream = new MemoryStream(docx);
        var sink = new DiscardingWriter();
        long before = GC.GetAllocatedBytesForCurrentThread();
        DocxMarkdown.Convert(stream, sink);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    // The smallest of a few runs. A collection that trims the shared array pool makes the next conversion allocate its buffers again, which adds
    // the size of those buffers to one run (the "long paragraph" test saw 168,320 against 37,224 bytes under load). That is GC timing, not a
    // per-conversion cost, and the minimum leaves it out without widening the bound.
    private static long Measured(byte[] docx)
    {
        long smallest = long.MaxValue;
        for (int run = 0; run < 5; run++)
        {
            smallest = Math.Min(smallest, Allocated(docx));
        }

        return smallest;
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfParagraphsAfterWarmUp()
    {
        byte[] small = Document(200);
        byte[] large = Document(20_000);
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        long smallBytes = Measured(small);
        long largeBytes = Measured(large);

        // The two documents differ by 19,800 paragraphs. A fixed per-conversion cost is allowed (JIT and pool warm-up can add a few KiB to either run); a per-paragraph cost would add at least 19,800 bytes.
        Assert.True(Math.Abs(largeBytes - smallBytes) < 16 * 1024, $"small: {smallBytes} bytes, large: {largeBytes} bytes");
    }

    [Fact]
    public void MD_LIM_01_ConversionOfALongParagraphDoesNotAllocateMoreThanAShortOneAfterWarmUp()
    {
        byte[] shortParagraph = Docx(PT(new string('x', 1000)));
        byte[] longParagraph = Docx(PT(string.Join(' ', Enumerable.Repeat("word", 200_000))));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(shortParagraph);
            _ = Allocated(longParagraph);
        }

        long shortBytes = Measured(shortParagraph);
        long longBytes = Measured(longParagraph);

        Assert.True(Math.Abs(longBytes - shortBytes) < 16 * 1024, $"short: {shortBytes} bytes, long: {longBytes} bytes");
    }

    // Tables of every kind: buffered, with spans and merges, nested, a layout container, and a header row.
    private static string Tables(int count)
    {
        var body = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            string n = i.ToString(CultureInfo.InvariantCulture);
            body.Append(Table(
                Row("Item " + n, "Qty"),
                Row("bolt | " + n, "4"),
                Tr(Cell("wide " + n, Span(2))),
                Tr(Cell("top", VMergeRestart), Tc(PT("nested") + Table(Row("a", "b"), Row("c", n)))),
                Tr(Cell("", VMergeContinue), Tc(PWith("<w:numPr><w:numId w:val=\"1\"/></w:numPr>", R("item " + n)) + P(R("x"), "<w:r><w:br/></w:r>", R("y"))))));
            body.Append(Table(Tr(Tc(PT("layout " + n) + PT("second")))));
            body.Append(PT("between " + n));
        }

        return body.ToString();
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfTablesAfterWarmUp()
    {
        byte[] small = Docx(Tables(50), numbering: NumberingXml.BulletAndDecimal());
        byte[] large = Docx(Tables(5_000), numbering: NumberingXml.BulletAndDecimal());
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        long smallBytes = Measured(small);
        long largeBytes = Measured(large);

        Assert.True(Math.Abs(largeBytes - smallBytes) < 16 * 1024, $"small: {smallBytes} bytes, large: {largeBytes} bytes");
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheSizeOfOneTableAfterWarmUp()
    {
        byte[] small = Docx(Numbered(40, 6));
        byte[] large = Docx(Numbered(60_000, 6));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        long smallBytes = Measured(small);
        long largeBytes = Measured(large);

        Assert.True(Math.Abs(largeBytes - smallBytes) < 16 * 1024, $"small: {smallBytes} bytes, large: {largeBytes} bytes");
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheSizeOfOneRowOrCellAfterWarmUp()
    {
        byte[] small = Docx(Table(2, Tr(Tc(PT("x")), Cell("y"))));
        byte[] wideRow = Docx(Table(0, Tr(string.Concat(Enumerable.Repeat(Cell("x"), 20_000))), Tr(string.Concat(Enumerable.Repeat(Cell("y"), 20_000)))));
        byte[] bigCell = Docx(Table(2, Tr(Tc(string.Concat(Enumerable.Repeat(PT("paragraph of a very large cell"), 20_000))), Cell("y"))));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(wideRow);
            _ = Allocated(bigCell);
        }

        long smallBytes = Measured(small);

        Assert.True(Math.Abs(Allocated(wideRow) - smallBytes) < 16 * 1024);
        Assert.True(Math.Abs(Allocated(bigCell) - smallBytes) < 16 * 1024);
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfEmptyRowsAfterWarmUp()
    {
        byte[] small = Docx(Table(1, string.Concat(Enumerable.Repeat("<w:tr><w:tc><w:p/></w:tc></w:tr>", 100))));
        byte[] large = Docx(Table(1, string.Concat(Enumerable.Repeat("<w:tr><w:tc><w:p/></w:tc></w:tr>", 300_000))));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        long smallBytes = Measured(small);
        long largeBytes = Measured(large);

        Assert.True(Math.Abs(largeBytes - smallBytes) < 16 * 1024, $"small: {smallBytes} bytes, large: {largeBytes} bytes");
    }

    private static readonly string s_listNumbering = NumberingXml.Part(
        NumberingXml.Abstract(0, NumberingXml.Levels("bullet"))
        + NumberingXml.Abstract(1, NumberingXml.Level(0) + NumberingXml.Level(1, "lowerRoman", "%2)") + NumberingXml.Level(2, text: "%1.%2.%3") + NumberingXml.Level(3, pStyle: "Heading1"))
        + NumberingXml.Num(1, 0)
        + NumberingXml.Num(2, 1)
        + NumberingXml.Num(3, 1, NumberingXml.Override(0, 5)));

    // Items of every marker kind and depth, adjacent lists, hard breaks, empty items, numbered headings, and items in table cells.
    private static string ListItems(int count)
    {
        var body = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            string n = i.ToString(CultureInfo.InvariantCulture);
            body.Append(PWith(NumberingXml.NumPr(2, 0), R("Item " + n + " * star")));
            body.Append(PWith(NumberingXml.NumPr(2, 1), R("Roman child"), "<w:r><w:br/></w:r>", R("second line", "<w:b/>")));
            body.Append(PWith(NumberingXml.NumPr(2, 2), R("Composite " + n)));
            body.Append(PWith(NumberingXml.NumPr(1, 0), R("bullet")));
            body.Append(PWith(NumberingXml.NumPr(3, 0), R("other num")));
            body.Append(PWith(NumberingXml.NumPr(1, 1)));
            body.Append(PWith("<w:pStyle w:val=\"Heading1\"/>" + NumberingXml.NumPr(2, 3), R("Numbered heading " + n)));
            body.Append(Table(Tr(Tc(PWith(NumberingXml.NumPr(2, 0), R("cell item " + n))), Cell("x"))));
            body.Append(PT("between " + n));
        }

        return body.ToString();
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfListItemsAfterWarmUp()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));
        byte[] small = Docx(ListItems(50), styles, numbering: s_listNumbering);
        byte[] large = Docx(ListItems(5_000), styles, numbering: s_listNumbering);
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        long smallBytes = Measured(small);
        long largeBytes = Measured(large);

        Assert.True(Math.Abs(largeBytes - smallBytes) < 16 * 1024, $"small: {smallBytes} bytes, large: {largeBytes} bytes");
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheLengthOfOneListItemAfterWarmUp()
    {
        byte[] small = Docx(PWith(NumberingXml.NumPr(2, 0), R("short")), numbering: s_listNumbering);
        byte[] large = Docx(PWith(NumberingXml.NumPr(2, 0), R(string.Join(' ', Enumerable.Repeat("word", 200_000)))), numbering: s_listNumbering);
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        Assert.True(Math.Abs(Allocated(large) - Allocated(small)) < 16 * 1024);
    }

    // Anchor text, a box with a paragraph and a table, an empty box, a nested box and a box in a cell.
    private static string TextBoxes(int count)
    {
        var body = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            string n = i.ToString(CultureInfo.InvariantCulture);
            body.Append(P(R("anchor " + n + " "), StoryHarness.Box(PT("inside " + n) + Table(Row("a", n))), R(" after " + n)));
            body.Append(P(R("empty "), StoryHarness.Box("<w:p/>"), R(" box " + n)));
            body.Append(P(R("outer "), StoryHarness.Box(P(R("mid "), StoryHarness.Box(PT("inner " + n)), R(" tail")))));
            body.Append(Table(Tr(Tc(P(R("cell "), StoryHarness.Box(PT("in cell " + n))), Cell("x")))));
        }

        return body.ToString();
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfTextBoxesAfterWarmUp()
    {
        byte[] small = Docx(TextBoxes(50));
        byte[] large = Docx(TextBoxes(5_000));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        long smallBytes = Measured(small);
        long largeBytes = Measured(large);

        Assert.True(Math.Abs(largeBytes - smallBytes) < 16 * 1024, $"small: {smallBytes} bytes, large: {largeBytes} bytes");
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfTextBoxesInOneParagraphAfterWarmUp()
    {
        byte[] small = Docx(P(R("anchor "), string.Concat(Enumerable.Repeat(StoryHarness.Box(PT("x")), 20))));
        byte[] large = Docx(P(R("anchor "), string.Concat(Enumerable.Repeat(StoryHarness.Box(PT("x")), 10_000))));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        Assert.True(Math.Abs(Allocated(large) - Allocated(small)) < 16 * 1024);
    }

    [Fact]
    public void MD_LIM_01_DrawingsWithoutATextBoxAddNoAllocation()
    {
        string drawing = "<w:r><w:drawing><wp:inline><a:graphic><a:graphicData><wps:wsp><wps:bodyPr/></wps:wsp></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";
        byte[] plain = Docx(Paragraphs(200));
        byte[] drawings = Docx(Paragraphs(200) + string.Concat(Enumerable.Repeat(P(R("x"), drawing), 5_000)));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(plain);
            _ = Allocated(drawings);
        }

        // The extra paragraphs are plain text, so the difference is what the drawings alone cost: nothing per drawing.
        Assert.True(Math.Abs(Allocated(drawings) - Allocated(plain)) < 16 * 1024);
    }

    private static string NoteItems(int count, bool endnote) =>
        string.Concat(Enumerable.Range(1, count).Select(i => NotesXml.TextNote(i, "note text " + i.ToString(CultureInfo.InvariantCulture), endnote)));

    private static byte[] NotesDocument(int notes)
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));
        string numbering = NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Levels()) + NumberingXml.Num(1, 0));
        string body = PT("body one") + PWith(NumberingXml.NumPr(1, 0), R("item")) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Head")) + PT("last");
        return NotesXml.DocxWithNotes(
            body,
            NotesXml.Footnotes(NotesXml.Separators() + NoteItems(notes, endnote: false)),
            NotesXml.Endnotes(NotesXml.Separators(endnote: true) + NoteItems(notes, endnote: true)),
            styles,
            numbering);
    }

    [Fact]
    public void MD_LIM_01_NotesPartsAddLessThan32KiBToAWarmConversion()
    {
        byte[] withNotes = NotesDocument(20);
        byte[] without = NotesXml.DocxWithoutNotes(
            PT("body one") + PWith(NumberingXml.NumPr(1, 0), R("item")) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Head")) + PT("last"),
            StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")),
            NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Levels()) + NumberingXml.Num(1, 0)));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(withNotes);
            _ = Allocated(without);
        }

        long notesBytes = Measured(withNotes);
        long plainBytes = Measured(without);

        Assert.True(notesBytes - plainBytes < 32 * 1024, $"with notes parts: {notesBytes} bytes, without: {plainBytes} bytes");
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfNotesAfterWarmUp()
    {
        byte[] small = NotesDocument(20);
        byte[] large = NotesDocument(5_000);
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        long smallBytes = Measured(small);
        long largeBytes = Measured(large);

        Assert.True(Math.Abs(largeBytes - smallBytes) < 16 * 1024, $"small: {smallBytes} bytes, large: {largeBytes} bytes");
    }

    private static byte[] ReferencedNotesDocument(int notes)
    {
        // One reference for each note, in text, and notes that hold two paragraphs and a link: references and definitions are both written.
        string body = string.Concat(Enumerable.Range(1, notes).Select(static i => P(R("text " + i.ToString(CultureInfo.InvariantCulture)), NotesXml.FootnoteRef(i), R("(end)"))));
        string footnotes = NotesXml.Footnotes(NotesXml.Separators() + string.Concat(Enumerable.Range(1, notes).Select(static i => NotesXml.Note(i.ToString(CultureInfo.InvariantCulture), PT("note text " + i.ToString(CultureInfo.InvariantCulture)) + PT("second paragraph")))));
        return NotesXml.DocxWithNotes(body, footnotes);
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfReferencedNotesAfterWarmUp()
    {
        byte[] small = ReferencedNotesDocument(20);
        byte[] large = ReferencedNotesDocument(5_000);
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        long smallBytes = Measured(small);
        long largeBytes = Measured(large);

        Assert.True(Math.Abs(largeBytes - smallBytes) < 16 * 1024, $"small: {smallBytes} bytes, large: {largeBytes} bytes");
    }

    [Fact]
    public void MD_LIM_01_StylesAndNumberingPartsAddNoReaderOfTheirOwn()
    {
        // An OOXML reader is about 14 KiB. The styles, the numbering and the body share one, so the two small parts add much less than one reader each.
        string body = PT("body");
        byte[] plain = NotesXml.DocxWithoutNotes(body);
        byte[] parts = NotesXml.DocxWithoutNotes(
            body,
            StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")),
            NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Levels()) + NumberingXml.Num(1, 0)));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(plain);
            _ = Allocated(parts);
        }

        long difference = Measured(parts) - Measured(plain);

        Assert.True(difference < 14 * 1024, $"the two parts add {difference} bytes");
    }
}
