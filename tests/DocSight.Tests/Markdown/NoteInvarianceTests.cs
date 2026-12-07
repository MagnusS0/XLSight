using System.Buffers;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;

namespace DocSight.Tests.Markdown;

// Documents with notes give the same Markdown, block ordinals and sidecar at every input chunk size, with a tiny paragraph buffer and at every
// pump size (MD-ORD-03, MD-DOC-06). References sit in text, in links, in cells and in notes, and the notes hold several blocks and links.
public sealed class NoteInvarianceTests
{
    private static readonly (string Id, string Target)[] s_links = [("rId1", "https://example.com/a")];

    private static string Footnotes(params string[] notes) => NotesXml.Footnotes(Separators() + string.Concat(notes));

    private static string Endnotes(params string[] notes) => NotesXml.Endnotes(Separators(endnote: true) + string.Concat(notes));

    private static readonly string s_numbering = NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Levels()) + NumberingXml.Num(1, 0));

    private static readonly string s_noteLinks = NoteLinks(("rId7", "https://example.com/note"));

    private static byte[] Document(string body, string footnotes, string endnotes) =>
        DocxWithNotes(body, footnotes, endnotes, numbering: s_numbering, links: s_links, footnoteRelationships: s_noteLinks);

    public static TheoryData<string, string, string> Fixtures() => new()
    {
        {
            P(R("plain "), FootnoteRef(2), R("(text) and "), EndnoteRef(1), R(" more ", "<w:b/>"), FootnoteRef(1)),
            Footnotes(TextNote(1, "one"), Note("2", PT("two") + PT("two b") + P(R("c"), "<w:r><w:br/></w:r>", R("d")))),
            Endnotes(TextNote(1, "end", endnote: true))
        },
        {
            P(Link("rId1", R("link "), FootnoteRef(1), R(" text")), FootnoteRef(2), R(": colon")) + Tbl.Table(Tbl.Row("h", "i"), Tbl.Tr(Tbl.Tc(P(R("cell"), FootnoteRef(3))), Tbl.Cell("x"))),
            Footnotes(TextNote(1, "one"), TextNote(2, "two"), TextNote(3, "three")),
            Endnotes()
        },
        {
            PWith(NumberingXml.NumPr(1, 0), R("item"), FootnoteRef(1)) + PWith(NumberingXml.NumPr(1, 0), R("item two")),
            Footnotes(Note("1", PWith(NumberingXml.NumPr(1, 0), R("note item")) + PWith(NumberingXml.NumPr(1, 0), R("note item two")) + PT("tail"))),
            Endnotes(Note("1", PWith(NumberingXml.NumPr(1, 0), R("end item")), endnote: true))
        },
        {
            P(R("a "), FootnoteRef(1, "<w:vanish/>"), R("b "), FootnoteRef(2), FootnoteRef(9)),
            Footnotes(TextNote(1, "suppressed only"), Note("2", P(R("see "), Link("rId7", R("link")), FootnoteRef(1))), BlankNote(3), Note("4", Hidden("hidden note"))),
            Endnotes(TextNote(5, "unreferenced end", endnote: true))
        },
        {
            P(R("a"), FootnoteRef(1), FootnoteRef(2)) + Tbl.Table(Tbl.Row("h", "i"), Tbl.Tr(Tbl.Tc(P(R("cell"), FootnoteRef(3))), Tbl.Cell("x"))),
            Footnotes(
                Note("1", PT("intro") + Tbl.Table(Tbl.Row("h1", "h2"), Tbl.Row("a", "b"), Tbl.Row("c", "d")) + PWith(NumberingXml.NumPr(1, 0), R("item")) + PT("tail")),
                Note("2", P(R("outer "), StoryHarness.Box(PT("in box") + Tbl.Table(Tbl.Row("p", "q")) + P(R("deep"), FootnoteRef(3))), R(" after"))),
                TextNote(3, "inner")),
            Endnotes(Note("1", Tbl.Table(Tbl.Tr(Tbl.Tc(PT("outer") + Tbl.Table(Tbl.Row("a", "b"))), Tbl.Cell("x"))), endnote: true))
        },
        {
            P(R(string.Join(' ', Enumerable.Repeat("long text", 150))), FootnoteRef(1), R(string.Join(' ', Enumerable.Repeat("(more) text", 100))), FootnoteRef(2)),
            Footnotes(Note("1", PT(string.Join(' ', Enumerable.Repeat("note words", 200)))), TextNote(2, "short")),
            Endnotes()
        },
    };

    private static string Hidden(string text) => P(R(text, "<w:vanish/>"));

    private static (string Markdown, string Ordinals, string Sidecar) Run(byte[] docx, DocxLimits limits)
    {
        var log = new BlockLog();
        using var sidecar = new MemoryStream();
        var output = new ArrayBufferWriter<byte>();
        using (var recorder = new DeviationRecorder(sidecar, writeStats: true))
        using (var input = new MemoryStream(docx))
        {
            DocxMarkdown.Convert(input, output, Options(limits, long.MaxValue, log, recorder));
        }

        string ordinals = string.Join(';', log.Blocks.Select(static b => $"{b.Ordinal}:{b.Kind}:{b.Offset}"));
        return (Encoding.UTF8.GetString(output.WrittenSpan), ordinals, Encoding.UTF8.GetString(sidecar.ToArray()));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void MD_ORD_03_InputChunkSizeChangesNeitherTheMarkdownNorTheOrdinalsNorTheSidecarWithNotes(string body, string footnotes, string endnotes)
    {
        byte[] docx = Document(body, footnotes, endnotes);
        var reference = Run(docx, new DocxLimits());

        foreach (int readSize in new[] { 1, 16, 64, 257 })
        {
            Assert.Equal(reference, Run(docx, new DocxLimits { LexerReadSize = readSize }));
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void MD_ORD_03_TinyParagraphBufferGivesTheSameWordsAndOrdinalsWithNotes(string body, string footnotes, string endnotes)
    {
        byte[] docx = Document(body, footnotes, endnotes);
        var small = new DocxLimits { ParagraphBufferBytes = 48 };
        var reference = Run(docx, small);

        foreach (int readSize in new[] { 1, 64 })
        {
            Assert.Equal(reference, Run(docx, small with { LexerReadSize = readSize }));
        }

        // The pieces change where the text breaks, never the references, the definitions or their order.
        string normal = Run(docx, new DocxLimits()).Markdown;
        Assert.Equal(Definitions(normal), Definitions(reference.Markdown));
        Assert.Equal(References(normal), References(reference.Markdown));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void MD_DOC_06_OutputPumpSizeDoesNotChangeTheOutputWithNotes(string body, string footnotes, string endnotes)
    {
        byte[] docx = Document(body, footnotes, endnotes);
        string reference = Run(docx, new DocxLimits()).Markdown;

        foreach (int flushBytes in new[] { 1, 7, 64, 1000 })
        {
            using var stream = new MemoryStream(docx);
            using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream, new DocxLimits { OutputFlushBytes = flushBytes }), new DocxMarkdownOptions());
            var writer = new ArrayBufferWriter<byte>();
            while (conversion.Pump(writer) == ConversionStatus.MoreOutput)
            {
            }

            Assert.Equal(reference, Encoding.UTF8.GetString(writer.WrittenSpan));
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void MD_DOC_08_RecorderChangesNothingInTheMarkdownWithNotes(string body, string footnotes, string endnotes)
    {
        byte[] docx = Document(body, footnotes, endnotes);

        Assert.Equal(Convert(docx), Run(docx, new DocxLimits()).Markdown);
    }

    private static string[] Definitions(string markdown) =>
        [.. markdown.Split('\n').Where(static l => l.StartsWith("[^", StringComparison.Ordinal) && l.Contains("]: ", StringComparison.Ordinal)).Select(static l => l[..(l.IndexOf("]: ", StringComparison.Ordinal) + 3)])];

    private static string[] References(string markdown)
    {
        var found = new List<string>();
        foreach (string line in markdown.Split('\n').Where(static l => !l.StartsWith("[^", StringComparison.Ordinal)))
        {
            for (int i = line.IndexOf("[^", StringComparison.Ordinal); i >= 0; i = line.IndexOf("[^", i + 2, StringComparison.Ordinal))
            {
                if (i == 0 || line[i - 1] != '\\')
                {
                    found.Add(line[i..(line.IndexOf(']', i) + 1)]);
                }
            }
        }

        return [.. found];
    }
}
