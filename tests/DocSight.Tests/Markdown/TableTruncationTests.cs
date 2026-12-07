using System.Buffers;
using System.Globalization;
using System.Text;
using DocSight.Internal.Package;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

public sealed class TableTruncationTests
{
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static string Notice(long limit) => string.Create(CultureInfo.InvariantCulture, $"> **[DocSight: output truncated at {limit} bytes]**\n");

    private static string BigCell(string label, int paragraphs) =>
        Tc(string.Concat(Enumerable.Range(0, paragraphs).Select(i => PT(label + " " + i.ToString(CultureInfo.InvariantCulture) + " " + new string('x', 40)))));

    // A table that fits the buffer, then one that goes out row by row, then one with a row that goes out cell block by cell block.
    private static string Body() =>
        PT("before")
        + Table(Row("Item", "Name"), Row("1", "a"), Row("2", "b"))
        + Table(2, Row("h1", "h2"), Row("1", "a"), Row("2", "b"), Row("3", "c"), Row("4", "d"), Row("5", "e"))
        + Table(2, Tr(BigCell("big", 12), Cell("side")), Row("tail", "end"))
        + Table(1, Tr(BigCell("layout", 12)))
        + PT("after");

    private static readonly DocxLimits s_small = new() { TableBufferRows = 3, TableBufferBytes = 400 };

    private static (byte[] Bytes, DocxMarkdownResult Result) Run(byte[] docx, long limit, DocxLimits limits)
    {
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(docx);
        DocxMarkdownResult result = DocxMarkdown.Convert(stream, writer, Options(limits, limit));
        return (writer.WrittenSpan.ToArray(), result);
    }

    private static void AssertTableLinesAreWhole(string content)
    {
        string[] lines = content.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.StartsWith('|'))
            {
                Assert.EndsWith("|", line, StringComparison.Ordinal);
                bool startsTable = i == 0 || !lines[i - 1].StartsWith('|');
                if (startsTable)
                {
                    // A table that is cut still has its delimiter row after the header, so GFM reads a table and not a paragraph.
                    Assert.True(i + 1 < lines.Length && lines[i + 1].StartsWith("| ---", StringComparison.Ordinal), $"table without delimiter row at line {i}: {line}");
                }
            }
        }
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsTablesAtAFlushUnitAndKeepsEveryRowClosed()
    {
        byte[] docx = Docx(Body());
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue, s_small).Bytes);
        Assert.Contains("| big 0 ", full, StringComparison.Ordinal);

        for (long limit = 0; limit <= full.Length + 80; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit, s_small);
            Assert.True(bytes.Length <= limit, $"limit {limit}: wrote {bytes.Length} bytes");
            string text = s_strictUtf8.GetString(bytes);
            if (!result.IsTruncated)
            {
                Assert.Equal(full, text);
                continue;
            }

            string notice = Notice(limit);
            if (bytes.Length == 0 || string.Equals(text, notice, StringComparison.Ordinal))
            {
                continue;
            }

            Assert.EndsWith(notice, text, StringComparison.Ordinal);
            string content = text[..^notice.Length];
            Assert.EndsWith("\n\n", content, StringComparison.Ordinal);
            content = content[..^2];

            // Cutting inside a row leaves the row open, and the closing bytes ` |` end it.
            Assert.True(
                full.StartsWith(content, StringComparison.Ordinal) || (content.EndsWith(" |", StringComparison.Ordinal) && full.StartsWith(content[..^2], StringComparison.Ordinal)),
                $"limit {limit}: the output is not a prefix of the full output:\n{content}");
            AssertTableLinesAreWhole(content);
        }
    }

    [Fact]
    public void MD_DOC_06_TableThatFitsTheBufferIsNeverCutInside()
    {
        byte[] docx = Docx(PT("before") + Table(Row("Item", "Name"), Row("1", "a"), Row("2", "b")) + PT("after"));
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue, new DocxLimits()).Bytes);

        for (long limit = 0; limit <= full.Length + 80; limit++)
        {
            string text = Encoding.UTF8.GetString(Run(docx, limit, new DocxLimits()).Bytes);
            Assert.False(text.Contains("| Item", StringComparison.Ordinal) && !text.Contains("| 2 | b |", StringComparison.Ordinal), $"limit {limit}: the table was cut inside:\n{text}");
        }
    }

    [Fact]
    public void MD_DOC_06_CutInsideARowThatGoesOutCellBlockByCellBlockWritesTheClosingBytes()
    {
        byte[] docx = Docx(Table(2, Tr(BigCell("big", 12), Cell("side")), Row("tail", "end")));
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue, s_small).Bytes);
        var cutsInsideTheRow = new List<string>();

        for (long limit = 0; limit <= full.Length + 80; limit++)
        {
            string text = Encoding.UTF8.GetString(Run(docx, limit, s_small).Bytes);
            if (text.Contains(" |\n\n> **[DocSight", StringComparison.Ordinal) && text.Contains("big 1 ", StringComparison.Ordinal) && !text.Contains("side", StringComparison.Ordinal))
            {
                cutsInsideTheRow.Add(text);
            }
        }

        Assert.NotEmpty(cutsInsideTheRow);
        Assert.All(cutsInsideTheRow, static text => Assert.Contains(" |\n\n> **[DocSight", text, StringComparison.Ordinal));
    }

    [Fact]
    public void MD_LIM_05_ReadingLimitInTheMiddleOfARowThatGoesOutCellBlockByCellBlockClosesTheRow()
    {
        string tooDeep = string.Concat(Enumerable.Repeat("<w:customXml w:element=\"x\">", 300));
        byte[] docx = Docx(PT("before") + Table(2, Row("a", "b"), Tr(BigCell("big", 12), Tc(tooDeep + PT("never")))));
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(docx);

        DocSightException exception = Assert.Throws<DocSightException>(() => DocxMarkdown.Convert(stream, writer, Options(s_small)));

        Assert.Equal(DocSightErrorKind.LimitExceeded, exception.Kind);
        string text = s_strictUtf8.GetString(writer.WrittenSpan);
        Assert.StartsWith("before\n\n|", text, StringComparison.Ordinal);
        Assert.Contains("big 0 ", text, StringComparison.Ordinal);
        Assert.EndsWith(" |\n", text, StringComparison.Ordinal);
        AssertTableLinesAreWhole(text);
        Assert.DoesNotContain("output truncated", text, StringComparison.Ordinal);
        Assert.DoesNotContain("never", text, StringComparison.Ordinal);
    }
}
