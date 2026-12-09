using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.Markdown.TruncationTests;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Lists, tables, headings and text boxes inside the definition of a note (MD-NOTE-03), and the references that the predicate of
// MD-DOC-05 drops. Both markdown-it and cmark-gfm read each expected output as a block inside its definition.
public sealed class NoteStructureTests
{
    private static readonly string s_numbering = NumberingXml.Part(
        NumberingXml.Abstract(0, NumberingXml.Levels()) + NumberingXml.Abstract(1, NumberingXml.Levels("bullet")) + NumberingXml.Num(1, 0) + NumberingXml.Num(2, 1));

    private static readonly string s_styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

    private static string Item(int numId, int level, string text) => PWith(NumberingXml.NumPr(numId, level), R(text));

    private static string Ordered(int level, string text) => Item(1, level, text);

    private static string Bullet(int level, string text) => Item(2, level, text);

    // The body is one paragraph that references the note with the given content.
    private static byte[] OneNote(string noteContent, string bodyBefore = "") =>
        DocxWithNotes(bodyBefore + P(R("a"), FootnoteRef(1)), SeparatedFootnotes(Note("1", noteContent)), numbering: s_numbering, styles: s_styles);

    private static string Convert(string noteContent, string bodyBefore = "", DocxLimits? limits = null) =>
        Md.Convert(OneNote(noteContent, bodyBefore), limits is null ? null : Options(limits));

    private static (string Markdown, string[] Lines) WithSidecar(byte[] docx)
    {
        using var sidecar = new MemoryStream();
        string markdown;
        using (var recorder = new DeviationRecorder(sidecar))
        {
            markdown = Md.Convert(docx, Options(deviations: recorder));
        }

        return (markdown, Encoding.UTF8.GetString(sidecar.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    // ---- Lists, tables and headings ----

    // The content of the note that the body references, and the Markdown.
    public static TheoryData<string, string> BlockCases => new()
    {
        // A bullet list after a paragraph is indented under the definition.
        { PT("intro") + Bullet(0, "x") + Bullet(1, "y") + Bullet(0, "z") + PT("tail"), "a[^1]\n\n[^1]: intro\n\n    - x\n      - y\n    - z\n\n    tail\n" },
        // An ordered list as the first block starts on the line of the prefix.
        { Ordered(0, "x") + Ordered(0, "y") + Ordered(1, "nested"), "a[^1]\n\n[^1]: 1. x\n    2. y\n       1. nested\n" },
        // A list item with two lines keeps its continuation under the definition.
        { PWith(NumberingXml.NumPr(2, 0), R("first"), "<w:r><w:br/></w:r>", R("second")) + Bullet(0, "next"), "a[^1]\n\n[^1]: - first\\\n      second\n    - next\n" },
        // A table after a paragraph is indented under the definition.
        {
            PT("intro") + Table(Row("h1", "h2"), Row("a", "b")) + PT("tail"),
            "a[^1]\n\n[^1]: intro\n\n    | h1 | h2 |\n    | --- | --- |\n    | a | b |\n\n    tail\n"
        },
        // A table as the first block starts on the line of the prefix. Both renderers read it as a table inside the definition, so no
        // deviation is needed.
        { Table(Row("h1", "h2"), Row("a", "b")), "a[^1]\n\n[^1]: | h1 | h2 |\n    | --- | --- |\n    | a | b |\n" },
        // A table cell with two paragraphs joins them with a break inside the definition.
        { Table(Tr(Tc(PT("one") + PT("two")), Cell("c")), Row("a", "b")), "a[^1]\n\n[^1]: |  |  |\n    | --- | --- |\n    | one<br>two | c |\n    | a | b |\n" },
        // A nested table in a cell of a table in a note stays inside the definition.
        {
            Table(Tr(Tc(PT("outer") + Table(Row("a", "b"), Row("c", "d"))), Cell("x")), Row("p", "q")),
            "a[^1]\n\n[^1]: | outer<br>a / b<br>c / d | x |\n    | --- | --- |\n    | p | q |\n"
        },
        // A heading as the first block starts on the line of the prefix. anydoc renders the blocks of a note as it renders the body and puts
        // the prefix before the first line, so a heading keeps its level.
        { PWith("<w:pStyle w:val=\"Heading1\"/>", R("Head")) + PT("text"), "a[^1]\n\n[^1]: # Head\n\n    text\n" },
        // A heading after a paragraph is indented.
        { PT("text") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Head")) + PT("more"), "a[^1]\n\n[^1]: text\n\n    # Head\n\n    more\n" },
    };

    [Theory]
    [MemberData(nameof(BlockCases))]
    public void MD_NOTE_03_BlockInADefinitionIsIndentedUnlessItStartsOnThePrefixLine(string noteContent, string expected)
    {
        Assert.Equal(expected, Convert(noteContent));
    }

    // ---- Lists ----

    public static TheoryData<string, string, string> ListEndCases => new()
    {
        // A list at the end of the body does not continue into the definition.
        { Bullet(0, "body item") + P(R("a"), FootnoteRef(1)), SeparatedFootnotes(Note("1", Bullet(0, "note item"))), "- body item\n\na[^1]\n\n[^1]: - note item\n" },
        // The list of one note does not continue into the next definition.
        { P(R("a"), FootnoteRef(1), FootnoteRef(2)), SeparatedFootnotes(Note("1", Bullet(0, "one")), Note("2", Bullet(0, "two"))), "a[^1][^2]\n\n[^1]: - one\n\n[^2]: - two\n" },
    };

    [Theory]
    [MemberData(nameof(ListEndCases))]
    public void MD_LST_08_ListDoesNotContinueAcrossADefinitionBoundary(string body, string footnotes, string expected)
    {
        Assert.Equal(expected, Md.Convert(DocxWithNotes(body, footnotes, numbering: s_numbering)));
    }

    [Fact]
    public void MD_LST_02_CountersOfAListInANoteContinueTheCountersOfTheBody()
    {
        // One numbering instance is one counter for the body, the footnotes and the endnotes, in the order in which DocSight writes them.
        byte[] docx = DocxWithNotes(
            Ordered(0, "body one") + Ordered(0, "body two") + P(R("a"), FootnoteRef(1), EndnoteRef(1)),
            SeparatedFootnotes(Note("1", Ordered(0, "foot one") + Ordered(0, "foot two"))),
            SeparatedEndnotes(Note("1", Ordered(0, "end one"), endnote: true)),
            numbering: s_numbering);

        string markdown = Md.Convert(docx);

        Assert.Equal("1. body one\n2. body two\n\na[^1][^2]\n\n[^1]: 3. foot one\n    4. foot two\n\n[^2]: 5. end one\n", markdown);
    }

    // ---- Tables ----

    [Fact]
    public void MD_NOTE_03_TableWithAnEmptyHeaderRowAsTheFirstBlockKeepsItsDelimiterRow()
    {
        string markdown = Convert(Table(Tr(Cell(""), Cell("")), Row("a", "b")));

        Assert.StartsWith("a[^1]\n\n[^1]: |  |  |\n    | --- | --- |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_NOTE_03_TableThatDoesNotFitTheTableBufferIsWrittenRowByRowWithTheIndent()
    {
        DocxLimits small = new() { TableBufferRows = 3, TableBufferBytes = 400 };
        string table = Table(2, Row("h1", "h2"), Row("1", "a"), Row("2", "b"), Row("3", "c"), Row("4", "d"), Row("5", "e"));
        string reference = Convert(PT("intro") + table);

        string markdown = Convert(PT("intro") + table, limits: small);

        Assert.Equal(reference, markdown);
        Assert.Equal(
            "a[^1]\n\n[^1]: intro\n\n    | h1 | h2 |\n    | --- | --- |\n    | 1 | a |\n    | 2 | b |\n    | 3 | c |\n    | 4 | d |\n    | 5 | e |\n",
            markdown);
    }

    [Fact]
    public void MD_NOTE_03_RowLargerThanTheTableBufferIsWrittenCellByCellWithTheIndentOnEveryLine()
    {
        DocxLimits small = new() { TableBufferRows = 3, TableBufferBytes = 400 };
        string big = Tc(string.Concat(Enumerable.Range(0, 12).Select(static i => PT("big " + i + " " + new string('x', 40)))));
        string table = Table(2, Tr(big, Cell("side")), Row("tail", "end"));

        string markdown = Convert(table, limits: small);

        string[] lines = markdown.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("[^1]: |", lines[1], StringComparison.Ordinal);
        Assert.All(lines.Skip(2), static l => Assert.StartsWith("    | ", l, StringComparison.Ordinal));
    }

    [Fact]
    public void MD_NOTE_03_TableInANoteWritesNoBareDefinitionAndNoNoteWithoutOutput()
    {
        using var stream = new MemoryStream(OneNote(Table(Row("a", "b"))));
        using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream), new DocxMarkdownOptions());
        var sink = new System.Buffers.ArrayBufferWriter<byte>();
        while (conversion.Pump(sink) == ConversionStatus.MoreOutput)
        {
        }

        Assert.Equal(0, conversion.NotesWithoutOutput);
    }

    [Fact]
    public void MD_ORD_02_TableInANoteIsPartOfTheOneBlockOfTheDefinition()
    {
        var log = new BlockLog();
        string table = Table(Row("a", "b"), Row("c", "d"));
        byte[] docx = OneNote(PT("intro") + table + PT("tail"));
        using var stream = new MemoryStream(docx);
        var sink = new System.Buffers.ArrayBufferWriter<byte>();
        DocxMarkdown.Convert(stream, sink, Options(observer: log));

        Assert.Equal([BlockKind.Paragraph, BlockKind.NoteDefinition], log.Blocks.Select(static b => b.Kind).ToArray());
        Assert.Equal([0, 1], log.Blocks.Select(static b => b.Ordinal).ToArray());
    }

    // ---- Headings ----

    // ---- Text boxes ----

    public static TheoryData<string, string> TextBoxCases => new()
    {
        // A text box in a note writes its blocks inside the definition in source order.
        { PT("pre") + P(R("anchor "), Box(PT("in box") + PT("box two")), R(" after")), "a[^1]\n\n[^1]: pre\n\n    anchor\n\n    in box\n\n    box two\n\n    after\n" },
        // A text box in a note with a table and a list keeps every block inside the definition.
        { P(R("anchor "), Box(Bullet(0, "x") + Table(Row("h"), Row("c")) + PT("last"))), "a[^1]\n\n[^1]: anchor\n\n    - x\n\n    | h |\n    | --- |\n    | c |\n\n    last\n" },
        // A text box inside a text box in a note stays inside the definition.
        { P(R("outer "), Box(P(R("inner "), Box(PT("deep"))))), "a[^1]\n\n[^1]: outer\n\n    inner\n\n    deep\n" },
    };

    [Theory]
    [MemberData(nameof(TextBoxCases))]
    public void MD_SPC_01_TextBoxInANoteWritesItsBlocksInsideTheDefinition(string noteContent, string expected)
    {
        Assert.Equal(expected, Convert(noteContent));
    }

    [Fact]
    public void MD_SPC_01_BoxThatStaysOpenAtTheEndOfANoteDoesNotCarryIntoTheNextNote()
    {
        byte[] docx = DocxWithNotes(
            P(R("a"), FootnoteRef(1), FootnoteRef(2)),
            SeparatedFootnotes(Note("1", P(R("one "), Box(PT("box one")))), Note("2", PT("two"))));

        string markdown = Md.Convert(docx);

        Assert.Equal("a[^1][^2]\n\n[^1]: one\n\n    box one\n\n[^2]: two\n", markdown);
    }

    // ---- References in notes, table cells and boxes ----

    // The body, the footnotes part, and the Markdown.
    public static TheoryData<string, string, string> ReferenceCases => new()
    {
        // A reference to another note in a note gives its number when the host is written.
        { P(R("a"), FootnoteRef(1)), SeparatedFootnotes(Note("1", P(R("see"), FootnoteRef(2))), TextNote(2, "inner")), "a[^1]\n\n[^1]: see[^2]\n\n[^2]: inner\n" },
        // A reference in a text box in a note is written inside the definition. The corpus has no such note, so this case is synthetic.
        {
            P(R("a"), FootnoteRef(1)),
            SeparatedFootnotes(Note("1", P(R("outer "), Box(P(R("boxed"), FootnoteRef(2))))), TextNote(2, "inner")),
            "a[^1]\n\n[^1]: outer\n\n    boxed[^2]\n\n[^2]: inner\n"
        },
        // A note earlier in the file than its host is numbered when it is written. Note 2 comes first in the file but only note 1 refers to
        // it, so note 2 has no number when DocSight reaches it and takes the next one.
        { P(R("a"), FootnoteRef(1)), SeparatedFootnotes(TextNote(2, "inner"), Note("1", P(R("see"), FootnoteRef(2)))), "a[^1]\n\n[^2]: inner\n\n[^1]: see[^2]\n" },
        // A reference in a table cell is written in the cell, and the definition follows the table. The note that the cell names is the
        // second one in the file and has number 1. The first one has no reference: it is written at its file position and takes the next
        // free number (MD-NOTE-03).
        {
            Table(Tr(Tc(P(R("cell"), FootnoteRef(2))), Cell("x")), Row("p", "q")) + PT("after"),
            SeparatedFootnotes(TextNote(1, "first in file"), TextNote(2, "second in file")),
            "| cell[^1] | x |\n| --- | --- |\n| p | q |\n\nafter\n\n[^2]: first in file\n\n[^1]: second in file\n"
        },
        // A reference in a text box in a table cell is written in the cell.
        {
            Table(Tr(Tc(P(R("anchor "), Box(P(R("boxed"), FootnoteRef(1))))), Cell("x")), Row("p", "q")),
            SeparatedFootnotes(TextNote(1, "one")),
            "|  |  |\n| --- | --- |\n| anchor<br>boxed[^1] | x |\n| p | q |\n\n[^1]: one\n"
        },
    };

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MD_NOTE_01_ReferenceIsWrittenWhereItStandsAndNumberedWhenWritten(string body, string footnotes, string expected)
    {
        Assert.Equal(expected, Md.Convert(DocxWithNotes(body, footnotes)));
    }

    [Fact]
    public void MD_NOTE_01_ReferenceInANestedTableAndInAFlattenedLayoutCellCounts()
    {
        byte[] docx = DocxWithNotes(
            Table(Tr(Tc(PT("outer") + Table(Row("a", "b"), Tr(Tc(P(R("deep"), FootnoteRef(1))), Cell("d")))), Cell("x")), Row("p", "q"))
            + Table(Tr(Tc(P(R("layout"), FootnoteRef(2)) + PT("second")))),
            SeparatedFootnotes(TextNote(1, "one"), TextNote(2, "two")));

        string markdown = Md.Convert(docx);

        Assert.Contains("deep[^1]", markdown, StringComparison.Ordinal);
        Assert.Contains("layout[^2]", markdown, StringComparison.Ordinal);
        Assert.EndsWith("\n\n[^1]: one\n\n[^2]: two\n", markdown, StringComparison.Ordinal);
    }

    // ---- References that are not shown (MD-DOC-05, predicate rows) ----

    public static TheoryData<string, string, string> HiddenBoxReferenceCases => new()
    {
        // A reference in a suppressed text box and a shown reference keep the note.
        { P(R("a"), HiddenBox(P(R("boxed"), FootnoteRef(1))), R(" b"), FootnoteRef(1)), SeparatedFootnotes(TextNote(1, "kept")), "a b[^1]\n\n[^1]: kept\n" },
        // A reference in a suppressed text box inside a note is dropped. The only reference to note 2 is in a hidden box in note 1. Note 1 is
        // shown, note 2 never had a shown reference, so DocSight drops it.
        {
            P(R("a"), FootnoteRef(1)),
            SeparatedFootnotes(Note("1", P(R("host "), HiddenBox(P(R("boxed"), FootnoteRef(2))))), TextNote(2, "hidden target")),
            "a[^1]\n\n[^1]: host\n"
        },
    };

    [Theory]
    [MemberData(nameof(HiddenBoxReferenceCases))]
    public void MD_DOC_05_NoteIsWrittenOnlyWhenAReferenceOutsideASuppressedBoxNamesIt(string body, string footnotes, string expected)
    {
        Assert.Equal(expected, Md.Convert(DocxWithNotes(body, footnotes)));
    }

    [Fact]
    public void MD_DOC_05_ReferenceInASuppressedTextBoxIsDroppedAndSoIsItsNote()
    {
        byte[] docx = DocxWithNotes(P(R("a"), HiddenBox(P(R("boxed"), FootnoteRef(1)))), SeparatedFootnotes(TextNote(1, "only in the hidden box")));

        (string markdown, string[] lines) = WithSidecar(docx);

        Assert.Equal("a\n", markdown);
        Assert.Contains(lines, static l => l.Contains("\"feature\":\"footnote_refs\",\"delta\":-1", StringComparison.Ordinal));
        Assert.Contains(lines, static l => l.Contains("\"text\":\"only in the hidden box\"", StringComparison.Ordinal) && l.Contains("\"feature\":\"footnote_defs\",\"delta\":-1", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_SPC_02_ReferenceInAPlaceholderIsKeptWithItsNoteAndIsNotReported()
    {
        string placeholder = Sdt("<w:showingPlcHdr/>", P(R("Click here"), FootnoteRef(1)));
        byte[] docx = DocxWithNotes(P(R("a")) + placeholder, SeparatedFootnotes(TextNote(1, "placeholder note")));

        (string markdown, string[] lines) = WithSidecar(docx);

        Assert.Contains("[^1]: placeholder note", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain(lines, static l => l.Contains("\"rule\":\"MD-SPC-02\"", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_SPC_04_ReferenceInADeletedRowIsReportedUnderTheRuleOfTheRow()
    {
        byte[] docx = DocxWithNotes(
            Table(Row("keep", "x"), TrWith(DeletedRow, Tc(P(R("gone"), FootnoteRef(1))), Cell("y"))),
            SeparatedFootnotes(TextNote(1, "deleted row note")));

        (string markdown, string[] lines) = WithSidecar(docx);

        Assert.DoesNotContain("[^", markdown, StringComparison.Ordinal);
        Assert.Contains(lines, static l => l.Contains("\"rule\":\"MD-SPC-04\"", StringComparison.Ordinal) && l.Contains("\"feature\":\"footnote_refs\",\"delta\":-1", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_SPC_05_ReferenceInTheInstructionOfAFieldIsDroppedAndItsNoteStaysAnUnreferencedNote()
    {
        // anydoc keeps only the result of a field. The note has no shown reference, but none was hidden either, so it is written as a note
        // that nothing refers to, as anydoc writes it.
        byte[] docx = DocxWithNotes(
            P(R("a "), FldBegin, FldInstr("QUOTE x"), FootnoteRef(1), FldSeparate, R("result"), FldEnd),
            SeparatedFootnotes(TextNote(1, "note")));

        (string markdown, string[] lines) = WithSidecar(docx);

        Assert.Equal("a result\n\n[^1]: note\n", markdown);
        Assert.DoesNotContain(lines, static l => l.Contains("footnote_", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_SPC_05_ReferenceInTheResultOfAFieldIsWritten()
    {
        byte[] docx = DocxWithNotes(P(R("a "), FldBegin, FldInstr("QUOTE x"), FldSeparate, R("result"), FootnoteRef(1), FldEnd), SeparatedFootnotes(TextNote(1, "note")));

        Assert.Equal("a result[^1]\n\n[^1]: note\n", Md.Convert(docx));
    }

    // ---- Notes that show only a picture ----

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsOnlyAPictureWithoutAltTextOrSourceIsBlank()
    {
        // The picture has no description and no image source, so it writes nothing: the note shows nothing and is dropped with its references.
        string picture = "<w:r><w:drawing><wp:inline><a:graphic><a:graphicData><pic:pic xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"/></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), SeparatedFootnotes(Note("1", P(picture))));

        Assert.Equal("a\n", Md.Convert(docx));
    }

    // ---- Truncation inside a note's table ----

    // Each part is longer than the truncation notice, so that a limit can fall after every unit and still leave room for the notice.
    private const string Pad = " lorem ipsum dolor sit amet consectetur adipiscing elit sed do";

    private static byte[] NoteWithTables() => DocxWithNotes(
        P(R("body text"), FootnoteRef(1)),
        SeparatedFootnotes(Note("1", PT("intro text" + Pad) + Table(Row("h1" + Pad, "h2"), Row("a", "b"), Row("c", "d")) + Bullet(0, "item" + Pad) + PT("tail text" + Pad))),
        numbering: s_numbering);

    // The output at a limit is a prefix of the full output that ends at a flush unit, then a blank line and the notice. A row that is cut inside is
    // closed by the closing bytes ` |`. Every table line is whole. Returns the content before the notice, or null when the output is complete.
    private static string? AssertTableCut(string full, long limit, byte[] bytes, DocxMarkdownResult result)
    {
        Assert.True(bytes.Length <= limit, $"limit {limit}: wrote {bytes.Length} bytes");
        string text = Encoding.UTF8.GetString(bytes);
        if (!result.IsTruncated)
        {
            Assert.Equal(full, text);
            return null;
        }

        string notice = Notice(limit);
        if (bytes.Length == 0 || string.Equals(text, notice, StringComparison.Ordinal))
        {
            return string.Empty;
        }

        Assert.EndsWith(notice, text, StringComparison.Ordinal);
        string content = text[..^notice.Length];
        Assert.EndsWith("\n\n", content, StringComparison.Ordinal);
        content = content[..^2];
        Assert.True(
            full.StartsWith(content, StringComparison.Ordinal) || (content.EndsWith(" |", StringComparison.Ordinal) && full.StartsWith(content[..^2], StringComparison.Ordinal)),
            $"limit {limit}: the output is not a prefix of the full output:\n{content}");
        foreach (string line in content.Split('\n').Where(static l => l.TrimStart().StartsWith('|') || l.StartsWith("[^1]: |", StringComparison.Ordinal)))
        {
            Assert.EndsWith("|", line, StringComparison.Ordinal);
        }

        return content;
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsATableInANoteAtAFlushUnit()
    {
        byte[] docx = NoteWithTables();
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);
        var cuts = new HashSet<string>(StringComparer.Ordinal);

        for (long limit = 0; limit <= Encoding.UTF8.GetByteCount(full) + 80; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);
            string? content = AssertTableCut(full, limit, bytes, result);
            if (content is not null)
            {
                cuts.Add(content);
            }
        }

        // A table that fits the buffer is one unit: a cut falls before it or after it, and the table is never cut inside.
        Assert.Contains(cuts, static c => c.Contains("[^1]: intro text", StringComparison.Ordinal) && !c.Contains("| h1", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("| c | d |", StringComparison.Ordinal) && !c.Contains("- item", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("- item", StringComparison.Ordinal) && !c.Contains("tail text", StringComparison.Ordinal));
        Assert.DoesNotContain(cuts, static c => c.Contains("| h1", StringComparison.Ordinal) && !c.Contains("| c | d |", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsARowStreamedTableInANoteAtAFlushUnit()
    {
        DocxLimits small = new() { TableBufferRows = 2, TableBufferBytes = 300 };
        byte[] docx = DocxWithNotes(
            P(R("body"), FootnoteRef(1)),
            SeparatedFootnotes(Note("1", PT("intro" + Pad) + Table(2, Row("h1", "h2"), Row("1" + Pad, "a"), Row("2" + Pad, "b"), Row("3" + Pad, "c"), Row("4" + Pad, "d")) + PT("tail" + Pad))));
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue, small).Bytes);
        var cuts = new HashSet<string>(StringComparer.Ordinal);

        for (long limit = 0; limit <= Encoding.UTF8.GetByteCount(full) + 80; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit, small);
            string? content = AssertTableCut(full, limit, bytes, result);
            if (content is not null)
            {
                cuts.Add(content);
            }
        }

        // A table that goes out row by row can be cut between its rows.
        Assert.Contains(cuts, static c => c.Contains("    | 2 lorem", StringComparison.Ordinal) && !c.Contains("| 3 lorem", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("    | 4 lorem", StringComparison.Ordinal) && !c.Contains("tail", StringComparison.Ordinal));
    }

    // ---- The Markdown is the same with and without a recorder ----

    [Fact]
    public void MD_DOC_08_RecorderChangesNothingForNotesWithStructure()
    {
        string notes = SeparatedFootnotes(
            Note("1", PT("intro") + Table(Row("h1", "h2"), Row("a", "b")) + Bullet(0, "x") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Head"))),
            Note("2", P(R("outer "), Box(PT("in box") + Ordered(0, "n")))),
            Note("3", Table(Tr(Tc(P(R("hidden"), "<w:r><w:rPr><w:vanish/></w:rPr><w:t>v</w:t></w:r>")), Cell("")))),
            TextNote(4, "only suppressed refs"));
        string body = P(R("a"), FootnoteRef(1), FootnoteRef(2), FootnoteRef(3), FootnoteRef(4, "<w:vanish/>")) + HiddenBoxParagraph();
        byte[] docx = DocxWithNotes(body, notes, numbering: s_numbering, styles: s_styles);

        string withoutRecorder = Md.Convert(docx);
        (string withRecorder, string[] lines) = WithSidecar(docx);

        Assert.Equal(withoutRecorder, withRecorder);
        Assert.NotEmpty(lines);
    }

    private static string HiddenBoxParagraph() => P(R("b"), HiddenBox(P(R("x"), FootnoteRef(2))));
}
