using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Hostile tables: the conversion finishes with bounded memory or throws a typed error (MD-LIM-03, MD-LIM-05).
public sealed class TableLimitTests
{
    private static DocxMarkdownResult ConvertDiscarding(byte[] docx, out long bytes)
    {
        var sink = new DiscardingWriter();
        using var stream = new MemoryStream(docx);
        DocxMarkdownResult result = DocxMarkdown.Convert(stream, sink);
        bytes = sink.BytesWritten;
        return result;
    }

    [Fact]
    public void MD_LIM_03_RowOfTenThousandCellsGivesATableOfAtMost1000Columns()
    {
        string row = Tr(string.Concat(Enumerable.Repeat(Cell("x"), 10_000)));

        string markdown = Convert(Table(row, row));

        string[] lines = markdown.TrimEnd('\n').Split('\n');
        Assert.All(lines, static line => Assert.True(line.Count(static c => c == '|') <= 1001, "more than 1000 columns"));
        Assert.Equal(20_000, markdown.Count(static c => c == 'x'));
    }

    [Fact]
    public void MD_TBL_03_GridBeforeAndGridAfterOfTwoToThe31AreBounded()
    {
        string row = TrWith("<w:gridBefore w:val=\"2147483648\"/><w:gridAfter w:val=\"99999999999\"/>", Cell("x"));

        string markdown = Convert(Table(Row("a", "b"), row));

        Assert.All(markdown.TrimEnd('\n').Split('\n'), static line => Assert.True(line.Count(static c => c == '|') <= 1001));
        Assert.Contains("x", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_03_GridSpanThatIsNotANumberIsOne()
    {
        Assert.Equal("|  |  |\n| --- | --- |\n| a | b |\n", Convert(Table(Tr(Cell("a", "<w:gridSpan w:val=\"x\"/>"), Cell("b")))));
    }

    private static string Nested(int levels)
    {
        string table = Table(Row("deep"));
        for (int i = 1; i < levels; i++)
        {
            table = Table(Tr(Tc(table)));
        }

        return table;
    }

    [Fact]
    public void MD_LIM_05_TablesNestedAsDeepAsTheReaderAllowsAreFlattened()
    {
        string markdown = Convert(Nested(60));

        Assert.Equal("deep\n", markdown);
    }

    [Fact]
    public void MD_LIM_05_TablesNestedBeyondTheElementDepthCapThrowALimitError()
    {
        byte[] docx = Docx(Nested(90));

        DocSightException exception = Assert.Throws<DocSightException>(() => Convert(docx));

        Assert.Equal(DocSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void MD_LIM_05_DeeplyNestedDataTablesKeepTheirTextAndBoundTheirLines()
    {
        string table = Table(Row("a", "b"), Row("c", "d"));
        for (int i = 0; i < 40; i++)
        {
            table = Table(Tr(Tc(PT("level " + i) + table), Cell("side")));
        }

        string markdown = Convert(table);

        Assert.Contains("level 39", markdown, StringComparison.Ordinal);
        Assert.Contains("level 0", markdown, StringComparison.Ordinal);
        Assert.Contains("c / d", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_03_TableOfOneMillionEmptyRowsIsWrittenRowByRow()
    {
        string rows = string.Concat(Enumerable.Repeat("<w:tr><w:tc><w:p/></w:tc></w:tr>", 1_000_000));

        DocxMarkdownResult result = ConvertDiscarding(Docx(Table(1, rows)), out long bytes);

        Assert.False(result.IsTruncated);
        Assert.Equal(1, result.BlockCount);
        Assert.True(bytes > 4_000_000, $"wrote {bytes} bytes");
    }

    [Fact]
    public void MD_LIM_03_TableOfOneMillionRowsCanBeCutByMaxOutputBytes()
    {
        string rows = string.Concat(Enumerable.Repeat("<w:tr><w:tc><w:p/></w:tc></w:tr>", 1_000_000));
        byte[] docx = Docx(Table(1, rows));
        var sink = new DiscardingWriter();
        using var stream = new MemoryStream(docx);

        DocxMarkdownResult result = DocxMarkdown.Convert(stream, sink, Options(maxOutputBytes: 100_000));

        Assert.True(result.IsTruncated);
        Assert.True(sink.BytesWritten <= 100_000);
    }

    [Fact]
    public void MD_LIM_03_NestedTableWithManyColumnsAndRowsKeepsAllItsText()
    {
        string inner = Table(Tr(string.Concat(Enumerable.Repeat(Cell("n"), 3000))));
        string rows = string.Concat(Enumerable.Repeat(Tr(Tc(inner), Cell("side")), 5));

        string markdown = Convert(Table(2, rows));

        Assert.Equal(5 * 3000, markdown.Count(static c => c == 'n'));
    }

    [Fact]
    public void OversizedNestedParagraphKeepsLongDestinationWhole()
    {
        string url = "https://example.org/" + new string('z', 350);
        string paragraph = P(R(new string('a', 200) + " "), Link("rId1", R("click")), R(new string('b', 700)));
        string body = Table(Tr(Cell("A"), Tc(Table(Tr(Tc(paragraph))) + "<w:p/>")));
        byte[] docx = Docx(body, relationships: HyperlinkRelationships(("rId1", url)));

        string markdown = ConvertStrict(docx, new DocxLimits { TableBufferBytes = 512 });

        Assert.Contains("[click](" + url + ")", markdown, StringComparison.Ordinal);
    }

    // Each cut reads back at most the room of one piece, and each piece fills about the room, so the work grows with the text.
    [Theory]
    [InlineData("x < y < z ")]
    [InlineData("&a")]
    [InlineData("<a")]
    [InlineData("a **b ")]
    public void OversizedNestedTextIsCutIntoFullPiecesInLinearTime(string unit)
    {
        const int room = 512;
        string text = string.Concat(Enumerable.Repeat(unit, (1024 * 1024 / unit.Length) + 1));
        string body = Table(Tr(Cell("A"), Tc(Table(Tr(Tc(PT(text)))) + "<w:p/>")));
        byte[] docx = Docx(body);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        string markdown = ConvertStrict(docx, new DocxLimits { TableBufferBytes = room });
        watch.Stop();

        int pieces = markdown.Split("<br>").Length;
        Assert.InRange(pieces, markdown.Length / (room + 16), 2 * markdown.Length / room);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{watch.Elapsed} for {pieces} pieces");
    }
}
