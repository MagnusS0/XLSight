using System.Buffers;
using System.Globalization;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.StoryHarness;

namespace DocSight.Tests.Markdown;

// Hostile footnotes and endnotes (MD-LIM-04, MD-LIM-06, MD-NOTE-01, MD-NOTE-02): very many references, very many notes, one very large note,
// notes that refer to notes, and relationships that point at the wrong part. Each test goes through the whole converter. A conversion stays
// bounded, ends with Markdown or with a typed error, never throws any other exception, and every reference it writes has a definition.
public sealed class NoteAbuseTests
{
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static (string Markdown, DocSightException? Error) Run(byte[] docx, DocxLimits? limits = null)
    {
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(docx);
        try
        {
            DocxMarkdown.Convert(stream, writer, new DocxMarkdownOptions { Limits = limits });
            return (s_strictUtf8.GetString(writer.WrittenSpan), null);
        }
        catch (DocSightException error)
        {
            return (s_strictUtf8.GetString(writer.WrittenSpan), error);
        }
    }

    // Every number that a reference writes is the number of a definition, and no number has two definitions.
    private static void AssertEveryReferenceHasOneDefinition(string markdown)
    {
        HashSet<string> references = [.. NoteMarks.References(markdown)];
        string[] definitions = [.. NoteMarks.Definitions(markdown)];

        Assert.Equal(definitions.Length, definitions.Distinct(StringComparer.Ordinal).Count());
        Assert.Empty(references.Except(definitions, StringComparer.Ordinal));
    }

    private static string Numbered(int count, Func<int, string> text, bool endnote = false)
    {
        var part = new StringBuilder(count * 70);
        for (int id = 1; id <= count; id++)
        {
            part.Append(Note(id.ToString(CultureInfo.InvariantCulture), PT(text(id)), endnote));
        }

        return part.ToString();
    }

    // Paragraphs of up to 100 references each.
    private static string References(int from, int count, Func<int, string> reference)
    {
        var body = new StringBuilder();
        for (int i = from; i < from + count; i += 100)
        {
            body.Append("<w:p>");
            for (int j = i; j < Math.Min(i + 100, from + count); j++)
            {
                body.Append(reference(j));
            }

            body.Append("</w:p>");
        }

        return body.ToString();
    }

    private static int Count(string text, string find)
    {
        int count = 0;
        for (int at = text.IndexOf(find, StringComparison.Ordinal); at >= 0; at = text.IndexOf(find, at + find.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string Text(int id) => "note " + id.ToString(CultureInfo.InvariantCulture);

    // ---- Many references ----

    [Fact]
    public void MD_LIM_04_HundredThousandReferencesToOneNoteWriteOneDefinition()
    {
        byte[] docx = DocxWithNotes(P([.. Enumerable.Range(0, 100_000).Select(static _ => FootnoteRef(1))]), Footnotes(TextNote(1, "the one note")));

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);
        Assert.Equal(100_000, NoteMarks.References(markdown).Length);
        Assert.Equal(1, Count(markdown, "[^1]: the one note\n"));
        Assert.EndsWith("\n\n[^1]: the one note\n", markdown, StringComparison.Ordinal);
        AssertEveryReferenceHasOneDefinition(markdown);
    }

    [Fact]
    public void MD_LIM_04_HundredThousandReferencesToDistinctNotesWriteTheFirstSixteenThousandThreeHundredEightyFourDefinitions()
    {
        byte[] docx = DocxWithNotes(References(1, 100_000, static i => FootnoteRef(i)), Footnotes(Numbered(100_000, Text)));

        (string markdown, DocSightException? error) = Run(docx);

        // The notes above the cap have no record, so their references are dropped. The notes below it are written with the numbers 1 to 16384.
        Assert.Null(error);
        Assert.Equal(16_384, NoteMarks.Definitions(markdown).Length);
        Assert.Equal(16_384, NoteMarks.References(markdown).Length);
        Assert.Contains("\n\n[^16384]: note 16384\n", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("note 16385", markdown, StringComparison.Ordinal);
        AssertEveryReferenceHasOneDefinition(markdown);
    }

    [Fact]
    public void MD_LIM_04_TheCapOfNotesIsSharedByFootnotesAndEndnotes()
    {
        string body = References(1, 40_000, static i => i % 2 == 0 ? FootnoteRef(i) : EndnoteRef(i));
        byte[] docx = DocxWithNotes(
            body,
            Footnotes(Numbered(40_000, static i => "f" + i.ToString(CultureInfo.InvariantCulture))),
            NotesXml.Endnotes(Numbered(40_000, static i => "e" + i.ToString(CultureInfo.InvariantCulture), endnote: true)));

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);
        Assert.Equal(16_384, NoteMarks.Definitions(markdown).Length);
        AssertEveryReferenceHasOneDefinition(markdown);
    }

    [Fact]
    public void MD_LIM_04_HundredThousandReferencesToBlankOrMissingNotesWriteNoReferenceAndNoDefinition()
    {
        string blank = Footnotes(Note("1", "<w:p/>"), Note("2", PT("   ")));
        string body = P(R("text")) + References(0, 100_000, static i => FootnoteRef(i % 4));

        foreach (string? part in new[] { blank, null })
        {
            (string markdown, DocSightException? error) = Run(DocxWithNotes(body, part));

            Assert.Null(error);
            Assert.Equal("text\n", markdown);
        }
    }

    [Fact]
    public void MD_LIM_04_HundredThousandBlankNotesAreFollowedByTheOneNoteThatIsWritten()
    {
        var part = new StringBuilder();
        for (int id = 1; id <= 100_000; id++)
        {
            part.Append("<w:footnote w:id=\"").Append(id).Append("\"><w:p/></w:footnote>");
        }

        part.Append(TextNote(100_001, "the real note"));
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(100_001)) + References(1, 100_000, static i => FootnoteRef(i)), Footnotes(part.ToString()));

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);
        Assert.Equal("a[^1]\n\n[^1]: the real note\n", markdown);
    }

    // ---- One very large note ----

    private static string[] WordPool()
    {
        var random = new Random(3);
        return [.. Enumerable.Range(0, 4096).Select(_ => string.Create(3 + random.Next(7), random, static (span, r) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                span[i] = (char)('a' + r.Next(26));
            }
        }))];
    }

    private static string BigText(int bytes)
    {
        string[] pool = WordPool();
        var random = new Random(5);
        var text = new StringBuilder(bytes + 16);
        while (text.Length < bytes)
        {
            text.Append(pool[random.Next(pool.Length)]).Append(' ');
        }

        return text.ToString();
    }

    private static long Allocated(byte[] docx)
    {
        using var stream = new MemoryStream(docx);
        var sink = new DiscardingWriter();
        long before = GC.GetAllocatedBytesForCurrentThread();
        DocxMarkdown.Convert(stream, sink);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MD_LIM_01_NoteOfTenMebibytesIsWrittenInPiecesAndAllocatesLikeASmallNote(bool oneParagraph)
    {
        string text = BigText(10 * 1024 * 1024);
        string content = oneParagraph
            ? PT(text)
            : string.Concat(Enumerable.Range(0, text.Length / 600).Select(i => PT(text.Substring(i * 600, 600))));
        byte[] big = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", content)));
        byte[] small = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", PT(text[..2000]))));

        (string markdown, DocSightException? error) = Run(big);

        Assert.Null(error);
        Assert.True(markdown.Length > 10 * 1024 * 1024);
        Assert.StartsWith("a[^1]\n\n[^1]: ", markdown, StringComparison.Ordinal);
        Assert.EndsWith("\n", markdown, StringComparison.Ordinal);
        AssertEveryReferenceHasOneDefinition(markdown);

        _ = Allocated(small);
        _ = Allocated(small);
        long smallBytes = Allocated(small);
        _ = Allocated(big);
        long bigBytes = Allocated(big);
        Assert.True(Math.Abs(bigBytes - smallBytes) < 512 * 1024, $"small note: {smallBytes} bytes, 10 MiB note: {bigBytes} bytes");
    }

    [Fact]
    public void MD_NOTE_02_NoteOfTenMebibytesOfHiddenTextWritesNothing()
    {
        string text = BigText(10 * 1024 * 1024);
        string hidden = string.Concat(Enumerable.Range(0, 1000).Select(i => P(R(text.Substring(i * 10 * 1024, 10 * 1024), "<w:vanish/>"))));
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", hidden)));

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);
        Assert.Equal("a\n", markdown);
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfNotesAfterWarmUp()
    {
        static byte[] Document(int count) => DocxWithNotes(References(1, count, static i => FootnoteRef(i)), Footnotes(Numbered(count, Text)));
        byte[] few = Document(100);
        byte[] many = Document(16_384);
        byte[] capped = Document(40_000);
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(few);
            _ = Allocated(many);
            _ = Allocated(capped);
        }

        long fewBytes = Allocated(few);

        // The table of notes is rented from the pool, and nothing else grows with the notes.
        Assert.True(Math.Abs(Allocated(many) - fewBytes) < 64 * 1024, "16384 notes");
        Assert.True(Math.Abs(Allocated(capped) - fewBytes) < 64 * 1024, "40000 notes, above the cap");
    }

    // ---- Notes over a limit ----

    [Fact]
    public void MD_LIM_06_NotesPartOverThePartLimitAfterReferencesWritesTheBodyThenTheLimitError()
    {
        byte[] docx = DocxWithNotes(P(R("body"), FootnoteRef(1), FootnoteRef(2)), Footnotes(Numbered(2000, Text)));

        (string markdown, DocSightException? error) = Run(docx, new DocxLimits { MaxMainPartBytes = 16 * 1024 });

        Assert.Equal(DocSightErrorKind.LimitExceeded, error?.Kind);

        // The part is refused by its size before any note is read, so no reference is written and the body comes out whole.
        Assert.Equal("body\n", markdown);
        Assert.DoesNotContain("\n\n\n", markdown, StringComparison.Ordinal);
    }

    // ---- Notes in notes ----

    [Fact]
    public void MD_NOTE_01_NoteThatReferencesItselfIsWrittenOnceAndTerminates()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(R("self "), FootnoteRef(1)))));

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);
        Assert.Equal("a[^1]\n\n[^1]: self [^1]\n", markdown);
    }

    [Fact]
    public void MD_NOTE_01_TwoNotesThatReferenceEachOtherAreWrittenOnceEachAndTerminate()
    {
        byte[] docx = DocxWithNotes(
            P(R("a"), FootnoteRef(1)),
            Footnotes(Note("1", P(R("one "), FootnoteRef(2))), Note("2", P(R("two "), FootnoteRef(1)))));

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);
        Assert.Equal("a[^1]\n\n[^1]: one [^2]\n\n[^2]: two [^1]\n", markdown);
    }

    [Fact]
    public void MD_NOTE_01_ChainOfThousandNotesEachReferencingTheNextWritesAllOfThem()
    {
        var part = new StringBuilder();
        for (int id = 1; id <= 1000; id++)
        {
            part.Append(Note(id.ToString(CultureInfo.InvariantCulture), P(R("n" + id + " "), FootnoteRef(id + 1))));
        }

        part.Append(TextNote(1001, "end"));
        (string markdown, DocSightException? error) = Run(DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(part.ToString())));

        Assert.Null(error);
        Assert.Equal(1001, NoteMarks.Definitions(markdown).Length);
        AssertEveryReferenceHasOneDefinition(markdown);
    }

    [Fact]
    public void MD_NOTE_01_ReferenceInANoteToAnEarlierNoteThatWasDroppedLeavesNoReferenceWithoutADefinition()
    {
        // Note 1 is referenced only by a hidden reference, so it is dropped when its turn comes (D4). Note 2 then shows a reference to it.
        byte[] docx = DocxWithNotes(
            P(R("a"), FootnoteRef(1, "<w:vanish/>"), FootnoteRef(2)),
            Footnotes(TextNote(1, "one"), Note("2", P(R("two "), FootnoteRef(1)))));

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);

        // Note 1 is not written, and the reference to it in note 2 is dropped. Note 2 takes the number 1.
        Assert.Equal("a[^1]\n\n[^1]: two\n", markdown);
    }

    [Fact]
    public void MD_NOTE_01_NoteWithATextBoxThatHoldsAReferenceKeepsEveryReferenceBound()
    {
        string box = Box(P(R("in box "), FootnoteRef(1)));
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1)), Footnotes(Note("1", P(R("note "), box))));

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);
        AssertEveryReferenceHasOneDefinition(markdown);
    }

    [Fact]
    public void MD_NOTE_02_NotesInsideNotesAreNotNotes()
    {
        string inner = "<w:footnote w:id=\"2\">" + PT("inner") + "</w:footnote>";
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1), FootnoteRef(2)), Footnotes(Note("1", PT("outer") + inner)));

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);
        AssertEveryReferenceHasOneDefinition(markdown);
        Assert.DoesNotContain("inner", markdown, StringComparison.Ordinal);
    }

    // ---- Relationships to the wrong part ----

    [Theory]
    [InlineData("styles.xml")]
    [InlineData("numbering.xml")]
    [InlineData("document.xml")]
    [InlineData("missing.xml")]
    [InlineData("_rels/document.xml.rels")]
    public void MD_NOTE_02_NotesRelationshipThatPointsAtAnotherPartGivesNoNotesAndTheBodyIsWritten(string target)
    {
        byte[] docx = DocxWithNotes(
            P(R("a"), FootnoteRef(1)),
            footnotesTarget: target,
            styles: StyleXml.StylesPart(string.Empty),
            numbering: NumberingXml.Part(string.Empty));

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);
        Assert.Equal("a\n", markdown);
    }

    [Fact]
    public void MD_NOTE_02_EndnotesRelationshipThatPointsAtTheFootnotesPartGivesNoEndnotes()
    {
        byte[] docx = DocxWithNotes(P(R("a"), FootnoteRef(1), EndnoteRef(1)), Footnotes(TextNote(1, "f")), endnotesTarget: "footnotes.xml");

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);
        Assert.Equal("a[^1]\n\n[^1]: f\n", markdown);
    }

    // ---- Duplicate parts ----

    private static string Relationships(params (string Id, string Target)[] footnotes) =>
        "<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + string.Concat(footnotes.Select(static f => $"<Relationship Id=\"{f.Id}\" Type=\"{RelationshipNamespace}/footnotes\" Target=\"{f.Target}\"/>"))
        + "</Relationships>";

    [Fact]
    public void MD_NOTE_02_TwoFootnoteRelationshipsUseTheFirstPart()
    {
        byte[] docx = DocxBuilder.Standard(DocumentXml(P(R("a"), FootnoteRef(1))))
            .Add("word/_rels/document.xml.rels", Relationships(("r1", "first.xml"), ("r2", "second.xml")))
            .Add("word/first.xml", Footnotes(TextNote(1, "first")))
            .Add("word/second.xml", Footnotes(TextNote(1, "second")))
            .ToBytes();

        (string markdown, DocSightException? error) = Run(docx);

        Assert.Null(error);
        Assert.Equal("a[^1]\n\n[^1]: first\n", markdown);
    }

    [Fact]
    public void MD_NOTE_02_TwoZipEntriesWithTheNameOfTheNotesPartGiveATypedErrorOrWholeMarkdown()
    {
        byte[] docx = DocxBuilder.Standard(DocumentXml(P(R("a"), FootnoteRef(1))))
            .Add("word/_rels/document.xml.rels", Relationships(("r1", "footnotes.xml")))
            .Add("word/footnotes.xml", Footnotes(TextNote(1, "first")))
            .Add("word/footnotes.xml", Footnotes(TextNote(1, "second")))
            .ToBytes();

        (string markdown, DocSightException? error) = Run(docx);

        if (error is null)
        {
            AssertEveryReferenceHasOneDefinition(markdown);
        }
        else
        {
            Assert.Equal(DocSightErrorKind.InvalidPackage, error.Kind);
        }
    }
}
