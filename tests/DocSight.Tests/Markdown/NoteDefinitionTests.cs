using System.Buffers;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Diagnostics;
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
// (MD-NOTE-03), and what the sidecar reports for notes and references that DocSight drops.
public sealed class NoteDefinitionTests
{
    private const string Pad = " lorem ipsum dolor sit amet consectetur";

    private static string Footnotes(params string[] notes) => NotesXml.Footnotes(Separators() + string.Concat(notes));

    // ---- The line prefix in the gate ----

    private static (string Output, OutputGate Gate) Gated(long maxBytes, Action<OutputGate> script)
    {
        var sink = new ArrayBufferWriter<byte>();
        using var gate = new OutputGate(maxBytes, observer: null);
        gate.Attach(sink);
        script(gate);
        gate.Finish();
        return (Encoding.UTF8.GetString(sink.WrittenSpan), gate);
    }

    private static void Submit(OutputGate gate, string unit, bool endsLine = true) => gate.Submit(Encoding.UTF8.GetBytes(unit), endsLine, block: null);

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
        using var gate = new OutputGate(10_000, observer: null);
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
        var log = new BlockLog();
        using var gate = new OutputGate(long.MaxValue, log);
        using var writer = new MarkdownBlockWriter(gate);
        gate.Attach(sink);
        Assert.True(writer.WriteRawParagraph("body"u8));

        writer.BeginNote(7);
        Assert.True(writer.EndNote());
        gate.Finish();

        Assert.Equal("body\n\n[^7]:\n", Encoding.UTF8.GetString(sink.WrittenSpan));
        Assert.Equal(1, gate.NotesWithoutOutput);
        Assert.Equal(BlockKind.NoteDefinition, log.Blocks[^1].Kind);
        Assert.Equal(1, log.Blocks[^1].Ordinal);
    }

    [Fact]
    public void MD_NOTE_03_NoteWhoseOnlyTextIsInACellThatAVerticalMergeCoversStillGetsADefinition()
    {
        // The probe reads the covered cell and finds text. The writer skips it, so the definition has no output of its own.
        string covered = Table(Tr(Cell("", VMergeRestart), Cell("")), Tr(Cell("covered text", VMergeContinue), Cell("")));
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", covered)));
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
        using var stream = new MemoryStream(DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(TextNote(1, "text"))));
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
            Footnotes(TextNote(1, "FIRST" + Pad), Note("2", PT("SECOND" + Pad) + PT("SECONDB" + Pad) + P(R("SECONDC"), "<w:r><w:br/></w:r>", R("SECONDD" + Pad))), TextNote(3, "UNREFERENCED" + Pad)),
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
        byte[] docx = DocxWithNotes(body, Footnotes(TextNote(1, "the note")));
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

    // ---- The sidecar ----

    private static (string Markdown, string[] Lines) WithSidecar(byte[] docx)
    {
        using var sidecar = new MemoryStream();
        string markdown;
        using (var recorder = new DeviationRecorder(sidecar))
        {
            markdown = Convert(docx, Options(deviations: recorder));
        }

        return (markdown, Encoding.UTF8.GetString(sidecar.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void MD_DOC_05_ReferenceThatIsNotShownIsReportedAsOneLessReference()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1, "<w:vanish/>"), R(" b"), FootnoteRef(1)), Footnotes(TextNote(1, "kept")));

        (_, string[] lines) = WithSidecar(docx);

        Assert.Contains("{\"rule\":\"MD-DOC-05\",\"kind\":\"structure\",\"feature\":\"footnote_refs\",\"delta\":-1}", lines);
    }

    [Fact]
    public void MD_DOC_05_NoteWhoseEveryReferenceIsDroppedIsReportedWithItsTextAndOneLessDefinition()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1, "<w:vanish/>")), Footnotes(TextNote(1, "gone note text")));

        (string markdown, string[] lines) = WithSidecar(docx);

        Assert.Equal("a\n", markdown);
        Assert.Contains("{\"rule\":\"MD-DOC-05\",\"kind\":\"structure\",\"feature\":\"footnote_refs\",\"delta\":-1}", lines);
        Assert.Contains("{\"rule\":\"MD-DOC-05\",\"kind\":\"dropped-text\",\"text\":\"gone note text\",\"feature\":\"footnote_defs\",\"delta\":-1}", lines);
    }

    [Fact]
    public void MD_NOTE_02_NoteWithOnlyHiddenTextIsReportedWithItsTextItsReferencesAndItsDefinition()
    {
        string hidden = Note("1", P(R("hidden note words", "<w:vanish/>")));
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1), R(" b"), FootnoteRef(1)), Footnotes(hidden));

        (string markdown, string[] lines) = WithSidecar(docx);

        Assert.Equal("a b\n", markdown);
        Assert.Contains("{\"rule\":\"MD-DOC-05\",\"kind\":\"dropped-text\",\"text\":\"hidden note words\",\"feature\":\"footnote_defs\",\"delta\":-1}", lines);
        Assert.Contains("{\"rule\":\"MD-NOTE-02\",\"kind\":\"structure\",\"feature\":\"footnote_refs\",\"delta\":-2}", lines);
    }

    [Fact]
    public void MD_NOTE_02_BlankNoteAndMissingNoteAndDuplicateAreNotReported()
    {
        byte[] docx = DocxWithNotes(
            P(R("a"), FootnoteRef(1), FootnoteRef(2), FootnoteRef(9), FootnoteRef(3)),
            Footnotes(BlankNote(1), Note("2", "<w:p/><w:p/>"), TextNote(3, "first"), TextNote(3, "duplicate")));

        (string markdown, string[] lines) = WithSidecar(docx);

        Assert.Equal("a[^1]\n\n[^1]: first\n", markdown);
        Assert.DoesNotContain(lines, static l => l.Contains("footnote_", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_NOTE_02_MarkdownIsTheSameWithAndWithoutARecorderWhenNotesAreBlankSuppressedAndHidden()
    {
        string notes = Footnotes(
            TextNote(1, "kept"),
            Note("2", P(R("hidden", "<w:vanish/>"))),
            TextNote(3, "only suppressed refs"),
            BlankNote(4),
            Note("5", Table(Tr(Cell("", VMergeRestart), Cell("")), Tr(Cell("covered", VMergeContinue), Cell("")))),
            TextNote(6, "unreferenced"));
        string body = P(R("a"), FootnoteRef(1), FootnoteRef(2), FootnoteRef(3, "<w:vanish/>"), FootnoteRef(4), FootnoteRef(5), FootnoteRef(9)) + PT("b");
        byte[] docx = DocxWithNotes(body, notes, NotesXml.Endnotes(Separators(endnote: true) + Note("1", P(R("gone", "<w:vanish/>")), endnote: true) + TextNote(2, "end", endnote: true)));

        string withoutRecorder = Convert(docx);
        (string withRecorder, string[] lines) = WithSidecar(docx);

        Assert.Equal(withoutRecorder, withRecorder);
        Assert.NotEmpty(lines);
    }
}
