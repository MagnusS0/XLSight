using System.Buffers;
using System.Globalization;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;

namespace DocSight.Tests.Markdown;

// The phases of a conversion, and the limit errors of a notes part (MD-LIM-06): the probe in Open does not fail the document. The
// error comes after the body, when the phase of the part reads the part again.
public sealed class NotePhaseTests
{
    private static string Deep(int levels) => string.Concat(Enumerable.Repeat("<w:customXml>", levels)) + string.Concat(Enumerable.Repeat("</w:customXml>", levels));

    private static string ManyNotes(int count, bool endnote = false)
    {
        var part = new StringBuilder();
        for (int id = 1; id <= count; id++)
        {
            part.Append(string.Create(CultureInfo.InvariantCulture, $"<w:{(endnote ? "endnote" : "footnote")} w:id=\"{id}\"><w:p><w:r><w:t>note text number {id}</w:t></w:r></w:p></w:{(endnote ? "endnote" : "footnote")}>"));
        }

        return part.ToString();
    }

    // ---- The order of the phases ----

    [Fact]
    public void MD_DOC_06_FootnoteDefinitionsComeBeforeEndnoteDefinitions()
    {
        byte[] docx = DocxWithNotes(PT("body"), NotesXml.Footnotes(TextNote(1, "f")), NotesXml.Endnotes(TextNote(1, "e", endnote: true)));

        Assert.Equal("body\n\n[^1]: f\n\n[^2]: e\n", Convert(docx));
    }

    [Fact]
    public void MD_DOC_06_NotesPartWithoutANoteThatShowsSomethingWritesNoDefinition()
    {
        byte[] onlyEndnotes = DocxWithNotes(PT("body"), NotesXml.Footnotes(BlankNote(1)), NotesXml.Endnotes(TextNote(1, "e", endnote: true)));
        byte[] none = DocxWithNotes(PT("body"), NotesXml.Footnotes(Separators() + BlankNote(1)));

        Assert.Equal("body\n\n[^1]: e\n", Convert(onlyEndnotes));
        Assert.Equal("body\n", Convert(none));
        Assert.Equal("body\n", Convert(DocxWithNotes(PT("body"))));
    }

    [Fact]
    public void MD_DOC_06_DefinitionsAfterTheBodyAreNotWrittenWhenTheOutputIsTruncated()
    {
        byte[] docx = DocxWithNotes(string.Concat(Enumerable.Repeat(PT("a paragraph that is long enough"), 20)), NotesXml.Footnotes(TextNote(1, "f")));

        Assert.DoesNotContain("[^1]:", Convert(docx, Options(maxOutputBytes: 200)), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_DOC_06_NotesFollowTheBodyAndTheConversionCompletes()
    {
        using var stream = new MemoryStream(DocxWithNotes(PT("body"), NotesXml.Footnotes(TextNote(1, "f"))));
        using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream), new DocxMarkdownOptions());
        var writer = new ArrayBufferWriter<byte>();

        Assert.Equal(ConversionStatus.Completed, conversion.Pump(writer));
        Assert.Equal("body\n\n[^1]: f\n", StrictUtf8.GetString(writer.WrittenSpan));
    }

    [Fact]
    public void MD_DOC_06_DocumentWithNoteReferencesAndNoteDefinitionsWritesTheReferenceAndTheDefinition()
    {
        string body = P(R("text"), "<w:r><w:footnoteReference w:id=\"1\"/></w:r>", R(" more"));
        byte[] docx = DocxWithNotes(body, NotesXml.Footnotes(Separators() + TextNote(1, "the note")));

        Assert.Equal("text[^1] more\n\n[^1]: the note\n", Convert(docx));
    }

    // ---- Limit errors of the probe are deferred (MD-LIM-06) ----

    private static string ThirdNoteTooDeep() => NotesXml.Footnotes(TextNote(1, "one"), TextNote(2, "two"), Note("3", "<w:p><w:r><w:t>three</w:t></w:r></w:p>" + Deep(300)), TextNote(4, "four"));

    [Fact]
    public void MD_LIM_06_NoteNestedTooDeepDoesNotFailOpenAndKeepsTheNotesBeforeIt()
    {
        using var stream = new MemoryStream(DocxWithNotes(PT("body"), ThirdNoteTooDeep()));
        using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream), new DocxMarkdownOptions());

        // Notes 1 and 2, and note 3 where the limit was met, which counts as content. Note 4 was never read.
        Assert.Equal(3, conversion.Notes.Count);
        Assert.True(conversion.Notes.TryFind(endnote: false, 3, out _));
        Assert.False(conversion.Notes.TryFind(endnote: false, 4, out _));
        Assert.True(conversion.ProbeStopped(endnotes: false));
        Assert.False(conversion.ProbeStopped(endnotes: true));
    }

    [Fact]
    public void MD_LIM_06_NoteNestedTooDeepGivesTheBodyAndThenTheLimitError()
    {
        (string markdown, DocSightException? error) = TryConvert(DocxWithNotes(PT("body") + PT("second"), ThirdNoteTooDeep()));

        Assert.Equal("body\n\nsecond\n\n[^1]: one\n\n[^2]: two\n\n[^3]: three\n", markdown);
        Assert.NotNull(error);
        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    [Fact]
    public void MD_LIM_06_NotesPartOverThePartLimitGivesTheBodyAndThenTheLimitError()
    {
        byte[] docx = DocxWithNotes(PT("body"), NotesXml.Footnotes(ManyNotes(400)));
        var limits = new DocxLimits { MaxMainPartBytes = 8 * 1024 };

        using var stream = new MemoryStream(docx);
        using (DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream, limits), new DocxMarkdownOptions()))
        {
            Assert.True(conversion.ProbeStopped(endnotes: false));
        }

        (string markdown, DocSightException? error) = TryConvert(docx, Options(limits));

        Assert.Equal("body\n", markdown);
        Assert.NotNull(error);
        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    [Fact]
    public void MD_LIM_06_NotesPartOverTheInflateRatioGivesTheBodyAndThenTheLimitError()
    {
        byte[] docx = DocxWithNotes(PT("body"), NotesXml.Footnotes(string.Concat(Enumerable.Repeat(TextNote(1, "the same note again and again"), 4000))));
        var limits = new DocxLimits { RatioCheckThresholdBytes = 16 * 1024, MaxInflateRatio = 2 };

        (string markdown, DocSightException? error) = TryConvert(docx, Options(limits));

        Assert.Equal("body\n", markdown);
        Assert.NotNull(error);
        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    [Fact]
    public void MD_LIM_06_NotesPartThatIsReadAfterAFullBodyStillGivesAllTheBodyOutput()
    {
        // The error comes after the last body unit, even when the body is longer than one flush.
        string body = string.Concat(Enumerable.Repeat(PT(new string('x', 200)), 300));
        (string markdown, DocSightException? error) = TryConvert(DocxWithNotes(body, ThirdNoteTooDeep()), Options(new DocxLimits { OutputFlushBytes = 256 }));

        Assert.Equal(string.Join("\n\n", Enumerable.Repeat(new string('x', 200), 300)) + "\n\n[^1]: one\n\n[^2]: two\n\n[^3]: three\n", markdown);
        Assert.Equal(DocSightErrorKind.LimitExceeded, error?.Kind);
    }

    [Fact]
    public void MD_LIM_06_FootnotesErrorComesBeforeAnEndnotesError()
    {
        byte[] docx = DocxWithNotes(PT("body"), ThirdNoteTooDeep(), NotesXml.Endnotes(Note("1", "<w:p><w:r><w:t>e</w:t></w:r></w:p>" + Deep(300), endnote: true)));
        using var stream = new MemoryStream(docx);
        using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream), new DocxMarkdownOptions());

        Assert.True(conversion.ProbeStopped(endnotes: false));
        Assert.True(conversion.ProbeStopped(endnotes: true));

        DocSightException? error = TryConvert(docx).Error;

        Assert.Equal(DocSightErrorKind.LimitExceeded, error?.Kind);
        Assert.Contains("footnotes.xml", error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_06_ErrorInTheEndnotesPartComesAfterTheFootnoteDefinitions()
    {
        byte[] docx = DocxWithNotes(PT("body"), NotesXml.Footnotes(TextNote(1, "f")), NotesXml.Endnotes(Note("1", "<w:p><w:r><w:t>e</w:t></w:r></w:p>" + Deep(300), endnote: true)));

        (string markdown, DocSightException? error) = TryConvert(docx);

        Assert.StartsWith("body\n\n[^1]: f\n", markdown, StringComparison.Ordinal);
        Assert.Equal(DocSightErrorKind.LimitExceeded, error?.Kind);
        Assert.Contains("endnotes.xml", error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_06_TruncatedOutputEndsBeforeTheDeferredError()
    {
        // The output is cut inside the body, so the notes phases never run and the limit error is never reached.
        string body = string.Concat(Enumerable.Repeat(PT("a paragraph that is long enough"), 20));
        (string markdown, DocSightException? error) = TryConvert(DocxWithNotes(body, ThirdNoteTooDeep()), Options(maxOutputBytes: 200));

        Assert.Null(error);
        Assert.StartsWith("a paragraph", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_06_DocumentWithAnErrorInTheBodyReportsTheBodyErrorFirst()
    {
        string tooDeep = DocumentXml(PT("body") + Deep(300));
        byte[] docx = DocxWithNotes(string.Empty, ThirdNoteTooDeep());
        docx = new DocxBuilder()
            .Add("_rels/.rels", DocxBuilder.PackageRelationshipsXml())
            .Add("word/document.xml", tooDeep)
            .Add("word/_rels/document.xml.rels", "<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"" + RelationshipNamespace + "/footnotes\" Target=\"footnotes.xml\"/></Relationships>")
            .Add("word/footnotes.xml", ThirdNoteTooDeep())
            .ToBytes();

        (string markdown, DocSightException? error) = TryConvert(docx);

        Assert.Equal("body\n", markdown);
        Assert.Equal(DocSightErrorKind.LimitExceeded, error?.Kind);
        Assert.Contains("document.xml", error!.Message, StringComparison.Ordinal);
    }
}
