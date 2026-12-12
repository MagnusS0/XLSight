using System.Buffers;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Markdown;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.Markdown.TruncationTests;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// The line prefix of a definition in the output gate, the definitions of a truncated document, the safety net for a definition without output
// (MD-NOTE-03), and the notes and references that DocSight drops.
public sealed class NoteDefinitionTests
{
    private const string Pad = " lorem ipsum dolor sit amet consectetur";


    // ---- The line prefix in the gate ----

    private static (string Output, OutputGate Gate) Gated(long maxBytes, Action<OutputGate> script)
    {
        var sink = new ArrayBufferWriter<byte>();
        using var gate = new OutputGate(maxBytes);
        gate.Attach(sink);
        script(gate);
        gate.Finish();
        return (Encoding.UTF8.GetString(sink.WrittenSpan), gate);
    }

    private static void Submit(OutputGate gate, string unit, bool endsLine = true) => gate.Submit(Encoding.UTF8.GetBytes(unit), endsLine, startsBlock: false);

    [Fact]
    public void MD_NOTE_03_GateWritesThePrefixBeforeTheFirstNonEmptyLineAndIndentsLaterNonEmptyLines()
    {
        (string output, _) = Gated(long.MaxValue, gate =>
        {
            Submit(gate, "before\n");
            gate.BeginLinePrefix("[^12]: "u8, indent: 4);
            Submit(gate, "\nfirst\nsecond\n\nthird\n");
            Assert.False(gate.EndLinePrefix());
            Submit(gate, "\nafter\n");
        });

        Assert.Equal("before\n\n[^12]: first\n    second\n\n    third\n\nafter\n", output);
    }

    [Fact]
    public void MD_NOTE_03_GateDoesNotIndentTheRestOfALineThatAPieceStarted()
    {
        (string output, _) = Gated(long.MaxValue, gate =>
        {
            gate.BeginLinePrefix("[^1]: "u8, indent: 4);
            Submit(gate, "abc", endsLine: false);
            Submit(gate, " def\nline two", endsLine: false);
            Submit(gate, " more\n");
        });

        Assert.Equal("[^1]: abc def\n    line two more\n", output);
    }

    [Fact]
    public void MD_NOTE_03_GateReportsAPrefixThatNoUnitUsed()
    {
        (_, OutputGate gate) = Gated(long.MaxValue, static gate =>
        {
            gate.BeginLinePrefix("[^1]: "u8, indent: 4);
            Submit(gate, "\n");

            Assert.True(gate.EndLinePrefix());
            Assert.False(gate.EndLinePrefix());
        });

        Assert.Equal(0, gate.NotesWithoutOutput);
    }

    [Fact]
    public void MD_DOC_06_GatePositionAndTheLimitCountThePrefix()
    {
        var sink = new ArrayBufferWriter<byte>();
        using var gate = new OutputGate(10_000);
        gate.Attach(sink);
        gate.BeginLinePrefix("[^1]: "u8, indent: 4);

        Submit(gate, "abc\n");

        Assert.Equal("[^1]: abc\n".Length, gate.Position);
    }

    [Fact]
    public void MD_DOC_06_UnitWhosePrefixDoesNotFitIsNotWrittenInPart()
    {
        // The unit "abcdefgh\n" has 9 bytes, which fit the limit of 12. With "[^1]: " it has 15 bytes and does not fit, so the gate cuts before it.
        (string output, OutputGate gate) = Gated(12, gate =>
        {
            gate.BeginLinePrefix("[^1]: "u8, indent: 4);
            Submit(gate, "abcdefgh\n");
        });

        Assert.True(gate.Truncated);
        Assert.Empty(output);
    }

    // ---- The writer: the bare definition ----

    [Fact]
    public void MD_NOTE_03_DefinitionThatWroteNothingGetsTheBareLineAndIsCounted()
    {
        var sink = new ArrayBufferWriter<byte>();
        using var gate = new OutputGate(long.MaxValue);
        using var writer = new MarkdownBlockWriter(gate);
        gate.Attach(sink);
        Assert.True(writer.WriteRawParagraph("body"u8));

        writer.BeginNote(7);
        Assert.True(writer.EndNote());
        gate.Finish();

        Assert.Equal("body\n\n[^7]:\n", Encoding.UTF8.GetString(sink.WrittenSpan));
        Assert.Equal(1, gate.NotesWithoutOutput);
        Assert.Equal(2, gate.CommittedBlocks);
    }

    [Fact]
    public void MD_NOTE_03_NoteWhoseOnlyTextIsInACellThatAVerticalMergeCoversStillGetsADefinition()
    {
        // The probe reads the covered cell and finds text. The writer skips it, so the definition has no output of its own.
        string covered = Table(Tr(Cell("", VMergeRestart), Cell("")), Tr(Cell("covered text", VMergeContinue), Cell("")));
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), SeparatedFootnotes(Note("1", covered)));
        using var stream = new MemoryStream(docx);
        using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream), new DocxMarkdownOptions());
        var sink = new ArrayBufferWriter<byte>();
        while (conversion.Pump(sink) == ConversionStatus.MoreOutput)
        {
        }

        string markdown = Encoding.UTF8.GetString(sink.WrittenSpan);

        Assert.StartsWith("a[^1]\n\n[^1]:", markdown, StringComparison.Ordinal);
        Assert.Equal(1, conversion.NotesWithoutOutput);
    }

    [Fact]
    public void MD_NOTE_03_NoteThatWritesTextIsNotCountedAsWithoutOutput()
    {
        using var stream = new MemoryStream(DocxWithNotes(P(R("a"), FootnoteRef(1)), SeparatedFootnotes(TextNote(1, "text"))));
        using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream), new DocxMarkdownOptions());
        var sink = new ArrayBufferWriter<byte>();
        while (conversion.Pump(sink) == ConversionStatus.MoreOutput)
        {
        }

        Assert.Equal(0, conversion.NotesWithoutOutput);
    }

    // ---- Truncation (MD-DOC-06, D3) ----

    private static byte[] FiveNotes()
    {
        string body = P(R("ONE" + Pad), FootnoteRef(2)) + P(R("TWO" + Pad), FootnoteRef(1), EndnoteRef(1)) + PT("THREE" + Pad);
        return DocxWithNotes(
            body,
            SeparatedFootnotes(TextNote(1, "FIRST" + Pad), Note("2", PT("SECOND" + Pad) + PT("SECONDB" + Pad) + P(R("SECONDC"), "<w:r><w:br/></w:r>", R("SECONDD" + Pad))), TextNote(3, "UNREFERENCED" + Pad)),
            NotesXml.Endnotes(Separators(endnote: true) + TextNote(1, "ENDNOTE" + Pad, endnote: true)));
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsAtAFlushUnitInsideAndBetweenDefinitions()
    {
        byte[] docx = FiveNotes();
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);
        var cuts = new HashSet<string>(StringComparer.Ordinal);

        for (long limit = 0; limit <= Encoding.UTF8.GetByteCount(full) + 80; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);
            AssertCutAtFlushUnit(full, limit, bytes, result);
            string text = Encoding.UTF8.GetString(bytes);
            Assert.DoesNotMatch(@"\[\^\d+\]: ?(\n|$)", text.Replace(Notice(limit), string.Empty, StringComparison.Ordinal));
            if (result.IsTruncated)
            {
                cuts.Add(text.Replace(Notice(limit), string.Empty, StringComparison.Ordinal));
            }
        }

        // A cut can fall in the body, between two definitions and between two blocks of one definition.
        Assert.Contains(cuts, static c => c.Contains("TWO", StringComparison.Ordinal) && !c.Contains("]: ", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("]: FIRST", StringComparison.Ordinal) && !c.Contains("SECOND", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("]: SECOND", StringComparison.Ordinal) && !c.Contains("SECONDB", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("    SECONDB", StringComparison.Ordinal) && !c.Contains("SECONDC", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("SECONDD", StringComparison.Ordinal) && !c.Contains("UNREFERENCED", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_DOC_06_BodyThatIsCutHasNoDefinitions()
    {
        string body = string.Concat(Enumerable.Range(0, 30).Select(static i => P(R("paragraph " + i + Pad), FootnoteRef(1))));
        byte[] docx = DocxWithNotes(body, SeparatedFootnotes(TextNote(1, "the note")));
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);

        (byte[] bytes, DocxMarkdownResult result) = Run(docx, full.Length - 20);

        Assert.True(result.IsTruncated);
        Assert.DoesNotContain("]: the note", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_DOC_06_DocumentThatFitsExactlyWithItsNotesIsNotCut()
    {
        byte[] docx = FiveNotes();
        int size = Run(docx, long.MaxValue).Bytes.Length;

        Assert.False(Run(docx, size).Result.IsTruncated);
        Assert.True(Run(docx, size - 1).Result.IsTruncated);
    }

    [Fact]
    public void MD_DOC_06_PumpSizeDoesNotChangeTheDefinitions()
    {
        byte[] docx = FiveNotes();
        string reference = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);

        foreach (int flushBytes in new[] { 1, 7, 64, 1000 })
        {
            using var stream = new MemoryStream(docx);
            using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream, new DocxLimits { OutputFlushBytes = flushBytes }), new DocxMarkdownOptions());
            var sink = new ArrayBufferWriter<byte>();
            while (conversion.Pump(sink) == ConversionStatus.MoreOutput)
            {
            }

            Assert.Equal(reference, Encoding.UTF8.GetString(sink.WrittenSpan));
        }
    }

    // ---- References and notes that are dropped ----

    [Fact]
    public void MD_DOC_05_ReferenceThatIsNotShownIsDropped()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1, "<w:vanish/>"), R(" b"), FootnoteRef(1)), SeparatedFootnotes(TextNote(1, "kept")));

        Assert.Equal("a b[^1]\n\n[^1]: kept\n", Convert(docx));
    }

    [Fact]
    public void MD_DOC_05_NoteWhoseEveryReferenceIsDroppedIsDropped()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1, "<w:vanish/>")), SeparatedFootnotes(TextNote(1, "gone note text")));

        Assert.Equal("a\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_NoteWithOnlyHiddenTextAndItsReferencesAreDropped()
    {
        string hidden = Note("1", P(R("hidden note words", "<w:vanish/>")));
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1), R(" b"), FootnoteRef(1)), SeparatedFootnotes(hidden));

        Assert.Equal("a b\n", Convert(docx));
    }

    public static TheoryData<string, string> NoteLinkContentCases => new()
    {
        // An empty external link writes its destination, so the note is not blank.
        { P(Link("rIdL", R(" "))), "a[^1]\n\n[^1]: [https://e.com](https://e.com)\n" },
        // The same before a text box in the note.
        { P(Link("rIdL", R(" ")), StoryHarness.Box(PT("box"))), "a[^1]\n\n[^1]: [https://e.com](https://e.com)\n\n    box\n" },
        // A link whose text is hidden writes nothing, so the note is blank and its reference is dropped.
        { P(Link("rIdL", R("secret", "<w:vanish/>"))), "a\n" },
        // An empty internal link writes nothing.
        { P(BookmarkLink("x", R(" "))), "a\n" },
    };

    [Theory]
    [MemberData(nameof(NoteLinkContentCases))]
    public void MD_NOTE_02_NoteIsVisibleWhenItsLinksWriteSomething(string content, string expected)
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), SeparatedFootnotes(Note("1", content)), footnoteRelationships: NoteLinks(("rIdL", "https://e.com")));

        Assert.Equal(expected, Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_NoteWhoseOnlyContentIsAnEquationIsWritten()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), SeparatedFootnotes(Note("1", P("<m:oMath><m:r><m:t>x</m:t></m:r></m:oMath>"))));

        Assert.Equal("a[^1]\n\n[^1]: $x$\n", Convert(docx));
    }

    [Fact]
    public void MD_NOTE_02_BlankNoteAndMissingNoteAndDuplicateWriteNothingAndTheFirstDefinitionWins()
    {
        byte[] docx = DocxWithNotes(
            P(R("a"), FootnoteRef(1), FootnoteRef(2), FootnoteRef(9), FootnoteRef(3)),
            SeparatedFootnotes(BlankNote(1), Note("2", "<w:p/><w:p/>"), TextNote(3, "first"), TextNote(3, "duplicate")));

        Assert.Equal("a[^1]\n\n[^1]: first\n", Convert(docx));
    }
}
