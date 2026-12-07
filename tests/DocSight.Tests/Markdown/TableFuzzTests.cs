using System.Buffers;
using System.Globalization;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Random tables with every kind of structure, converted with tiny table buffers so that all overflow paths run.
public sealed class TableFuzzTests
{
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly string s_styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

    private static readonly string[] s_words = ["alpha", "beta", "a|b", "1.", "# not", "x_y", "**", "[l]", "2024-01-02", "42", "yes", "·é", "<br>", "&amp;"];

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 250)];

    private static string Words(Random random)
    {
        int count = random.Next(1, 5);
        return string.Join(' ', Enumerable.Range(0, count).Select(_ => s_words[random.Next(s_words.Length)]));
    }

    private static string Paragraph(Random random)
    {
        string text = Words(random);
        return random.Next(8) switch
        {
            0 => PWith("<w:pStyle w:val=\"Heading1\"/>", R(text)),
            1 => PWith("<w:numPr><w:numId w:val=\"1\"/></w:numPr>", R(text)),
            2 => "<w:p/>",
            3 => P(R(text), "<w:r><w:br/></w:r>", R(Words(random), "<w:b/>")),
            4 => PT(string.Join(' ', Enumerable.Repeat(text, random.Next(1, 40)))),
            _ => PT(text),
        };
    }

    private static string Cell(Random random, int depth)
    {
        var content = new StringBuilder();
        int blocks = random.Next(0, 4);
        for (int i = 0; i < blocks; i++)
        {
            content.Append(depth < 2 && random.Next(10) == 0 ? RandomTable(random, depth + 1) : Paragraph(random));
        }

        string properties = random.Next(6) switch
        {
            0 => Span(random.Next(1, 4)),
            1 => VMergeRestart,
            2 => VMergeContinue,
            3 => HMergeContinue,
            _ => string.Empty,
        };
        string cell = Tc(content.ToString(), properties);
        return random.Next(12) switch
        {
            0 => Sdt(string.Empty, cell),
            1 => "<w:customXml w:element=\"c\">" + cell + "</w:customXml>",
            _ => cell,
        };
    }

    private static string RandomTable(Random random, int depth)
    {
        int grid = random.Next(0, 4);
        var rows = new StringBuilder();
        int rowCount = random.Next(1, 14);
        for (int r = 0; r < rowCount; r++)
        {
            string properties = random.Next(10) switch
            {
                0 => DeletedRow,
                1 => HeaderRow,
                2 => "<w:gridBefore w:val=\"" + random.Next(0, 3).ToString(CultureInfo.InvariantCulture) + "\"/>",
                3 => "<w:gridAfter w:val=\"" + random.Next(0, 3).ToString(CultureInfo.InvariantCulture) + "\"/>",
                _ => string.Empty,
            };
            string row = TrWith(properties, [.. Enumerable.Range(0, random.Next(0, 6)).Select(_ => Cell(random, depth))]);
            rows.Append(random.Next(15) == 0 ? Sdt(string.Empty, row) : row);
        }

        return Table(grid, rows.ToString());
    }

    private static string Body(int seed)
    {
        var random = new Random(seed);
        var body = new StringBuilder(PT("start"));
        for (int i = 0; i < random.Next(1, 4); i++)
        {
            body.Append(RandomTable(random, 0));
            body.Append(PT("between"));
        }

        return body.ToString();
    }

    private static void AssertWellFormed(string markdown)
    {
        string[] lines = markdown.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith('|'))
            {
                continue;
            }

            Assert.True(lines[i].EndsWith('|'), "unclosed row at line " + i + ": " + lines[i][..Math.Min(lines[i].Length, 400)] + " ... " + lines[i][^Math.Min(lines[i].Length, 300)..] + "\nPREV: " + lines[i - 1][..Math.Min(lines[i - 1].Length, 200)]);
            if (i == 0 || !lines[i - 1].StartsWith('|'))
            {
                Assert.True(i + 1 < lines.Length && lines[i + 1].StartsWith("| ---", StringComparison.Ordinal), "a table starts without its delimiter row:\n" + markdown);
            }
        }
    }

    private static string Convert(string body, DocxLimits limits, long maxBytes = long.MaxValue)
    {
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(Docx(body, s_styles, numbering: NumberingXml.BulletAndDecimal()));
        DocxMarkdown.Convert(stream, writer, Options(limits, maxBytes));
        return s_strictUtf8.GetString(writer.WrittenSpan);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void MD_LIM_03_RandomTablesConvertToWellFormedMarkdownWithEveryBufferSize(int seed)
    {
        string body = Body(seed);
        var random = new Random(seed + 1000);
        var tiny = new DocxLimits { TableBufferRows = random.Next(2, 8), TableBufferBytes = random.Next(256, 3000) };

        AssertWellFormed(Convert(body, new DocxLimits()));
        string small = Convert(body, tiny);
        AssertWellFormed(small);
        Assert.Equal(small, Convert(body, tiny with { LexerReadSize = 1 }));
        Assert.Equal(small, Convert(body, tiny with { LexerReadSize = 37 }));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void MD_DOC_06_RandomTablesCutAtAnyLimitGiveValidUtf8WithinTheLimitAndWellFormedRows(int seed)
    {
        string body = Body(seed);
        var tiny = new DocxLimits { TableBufferRows = 3, TableBufferBytes = 512 };
        string full = Convert(body, tiny);
        var random = new Random(seed);

        for (int i = 0; i < 12; i++)
        {
            long limit = random.NextInt64(0, full.Length + 60);
            string cut = Convert(body, tiny, limit);

            Assert.True(Encoding.UTF8.GetByteCount(cut) <= limit);
            AssertWellFormed(cut);
        }
    }
}
