using System.Text;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.Markdown.TruncationTests;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// MaxOutputBytes cuts across a document with footnotes and endnotes (MD-DOC-06, D3). The notes come last. A cut in the body leaves no definition.
// A cut among the definitions leaves the references of the body without the definitions that were not written. This is the contract: the
// output is a prefix of the whole output, valid UTF-8, ends with the notice, and holds only whole units.
public sealed class NoteTruncationTests
{
    private const string Pad = " lorem ipsum dolor sit amet consectetur adipiscing elit sed do café ☃ \U0001F600";


    private static readonly string s_numbering = NumberingXml.Part(NumberingXml.Abstract(1, NumberingXml.Levels("bullet")) + NumberingXml.Num(2, 1));

    private static string Bullet(int level, string text) => PWith(NumberingXml.NumPr(2, level), R(text));

    // A body with references to a footnote with a list and a table, a footnote with a text box, an endnote, and a note that nothing refers to.
    private static byte[] Document() => DocxWithNotes(
        P(R("ONE" + Pad), FootnoteRef(1)) + P(R("TWO" + Pad), FootnoteRef(2), EndnoteRef(1)) + PT("THREE" + Pad) + P(R("FOUR" + Pad), FootnoteRef(1)),
        Footnotes(
            Note("1", PT("INTRO" + Pad) + Table(Row("h1" + Pad, "h2"), Row("a", "b")) + Bullet(0, "ITEM" + Pad) + Bullet(0, "ITEM2" + Pad) + PT("TAIL" + Pad)),
            Note("2", P(R("BOXNOTE" + Pad), Box(PT("INBOX" + Pad)))),
            TextNote(3, "UNREFERENCED" + Pad)),
        NotesXml.Endnotes(TextNote(1, "ENDNOTE" + Pad, endnote: true)),
        numbering: s_numbering);

    private sealed class Coverage
    {
        public bool InBody;
        public bool AtTheBoundary;
        public bool InADefinition;
        public bool ReferenceWithoutDefinition;
    }

    private static readonly UTF8Encoding s_strict = new(false, throwOnInvalidBytes: true);

    [Fact]
    public void MD_DOC_06_EveryLimitGivesAPrefixOfTheFullOutputInEveryPhase()
    {
        byte[] docx = Document();
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);
        var coverage = new Coverage();

        for (long limit = 0; limit <= Encoding.UTF8.GetByteCount(full) + 80; limit++)
        {
            CheckLimit(docx, full, limit, coverage);
        }

        Assert.True(coverage.InBody, "a cut inside the body");
        Assert.True(coverage.AtTheBoundary, "a cut between the body and the definitions");
        Assert.True(coverage.InADefinition, "a cut inside the definitions");

        // The contract: after a cut among the definitions the body still holds references whose definitions were not written.
        Assert.True(coverage.ReferenceWithoutDefinition, "a cut among the definitions leaves references without definitions");
    }

    private static void CheckLimit(byte[] docx, string full, long limit, Coverage coverage)
    {
        (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);

        Assert.True(bytes.Length <= limit, $"limit {limit}: wrote {bytes.Length} bytes");
        string text = s_strict.GetString(bytes);
        Assert.Equal(bytes.Length, result.BytesWritten);
        if (!result.IsTruncated)
        {
            Assert.Equal(full, text);
            return;
        }

        string notice = Notice(limit);
        if (!text.EndsWith(notice, StringComparison.Ordinal))
        {
            // The limit is smaller than the notice and one unit: nothing is written.
            Assert.True(bytes.Length == 0, $"limit {limit}: output without the notice");
            return;
        }

        string content = text[..^notice.Length];
        if (content.Length > 0)
        {
            Assert.EndsWith("\n\n", content, StringComparison.Ordinal);
            content = content[..^2];
            Assert.True(full.StartsWith(content, StringComparison.Ordinal), $"limit {limit}: not a prefix:\n{content}");

            // A table that fits its buffer is one unit: it is written whole or not at all.
            Assert.True(!content.Contains("| h1", StringComparison.Ordinal) || content.Contains("| a | b |", StringComparison.Ordinal), $"limit {limit}: table cut inside");
        }

        CheckPhase(full, content, limit, coverage);
    }

    private static void CheckPhase(string full, string content, long limit, Coverage coverage)
    {
        string body = full[..NoteMarks.FirstDefinition(full)].TrimEnd('\n');
        string[] definitions = NoteMarks.Definitions(content);
        Assert.Equal(NoteMarks.Definitions(full)[..definitions.Length], definitions);
        if (definitions.Length == 0)
        {
            // MD-DOC-06: a cut in the body writes no definition. The body may be whole.
            Assert.True(content.Length <= body.Length + 2, $"limit {limit}: more than the body without a definition");
            coverage.InBody |= content.Length < body.Length;
            coverage.AtTheBoundary |= string.Equals(content, body, StringComparison.Ordinal);
        }
        else
        {
            coverage.InADefinition = true;
        }

        // The references the output holds are those of the full body. A cut among the definitions can leave some without a definition.
        string[] references = NoteMarks.References(content);
        Assert.All(references, r => Assert.Contains(r, NoteMarks.References(full)));
        coverage.ReferenceWithoutDefinition |= references.Except(definitions, StringComparer.Ordinal).Any();
    }

    [Fact]
    public void MD_DOC_06_DocumentThatIsNotCutHasADefinitionForEveryReference()
    {
        string full = Encoding.UTF8.GetString(Run(Document(), long.MaxValue).Bytes);

        Assert.Empty(NoteMarks.References(full).Except(NoteMarks.Definitions(full), StringComparer.Ordinal));
    }

    [Fact]
    public void MD_DOC_06_LimitThatFitsTheBodyAndNoDefinitionWritesTheBodyThenTheNotice()
    {
        byte[] docx = Document();
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);
        string body = full[..NoteMarks.FirstDefinition(full)].TrimEnd('\n');
        long limit = Encoding.UTF8.GetByteCount(body) + 2 + Encoding.UTF8.GetByteCount(Notice(0)) + 4;

        (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);

        Assert.True(result.IsTruncated);
        string text = Encoding.UTF8.GetString(bytes);
        Assert.StartsWith(body + "\n\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("]:", text, StringComparison.Ordinal);
    }
}
