using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.Markdown.TruncationTests;
using static DocSight.Tests.TestSupport.ChartXml;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Charts (MD-SPC-08, MD-NOTE-02): a bold title and a table of the cached categories and series, written when the drawing ends.
public sealed class ChartTests
{
    private static readonly string s_sales = Part(Title("Sales"), Title("Quarter"), Ser("Widgets", Points("Q1", "Q2"), Points("10", "14")));

    private static string Out(string body, string chart, DocxLimits? limits = null) => Convert(Doc(body, chart), Options(limits));

    private const string SalesTable = "**Sales**\n\n| Quarter | Widgets |\n| --- | --- |\n| Q1 | 10 |\n| Q2 | 14 |\n";

    // ---- What a chart writes ----

    [Fact]
    public void MD_SPC_08_ChartWritesABoldTitleAndATableWithTheAxisTitleAndTheSeriesNamesInTheHeader()
    {
        Assert.Equal(SalesTable, Out(ChartXml.Para(), s_sales));
    }

    [Fact]
    public void MD_SPC_08_ChartWithATitleAndNoSeriesWritesTheTitleOnly()
    {
        Assert.Equal("**Only**\n", Out(ChartXml.Para(), Part(Title("Only"), "")));
    }

    [Fact]
    public void MD_SPC_08_SeriesWithoutCategoriesAndScatterChartWriteTheTitleOnly()
    {
        string noCategories = Part(Title("T"), "", Ser("S", "", Points("1")));
        string scatter = Part(Title("T"), "").Replace("</c:barChart>", "<c:ser><c:xVal><c:numRef><c:numCache><c:pt idx=\"0\"><c:v>1</c:v></c:pt></c:numCache></c:numRef></c:xVal></c:ser></c:barChart>", StringComparison.Ordinal);

        Assert.Equal("**T**\n", Out(ChartXml.Para(), noCategories));
        Assert.Equal("**T**\n", Out(ChartXml.Para(), scatter));
    }

    [Fact]
    public void MD_SPC_08_ChartWithNeitherTitleNorTableWritesNothingAndNoAltText()
    {
        Assert.Equal("a\n\nb\n", Out(PT("a") + ChartXml.Para() + PT("b"), Part("", "")));
    }

    [Fact]
    public void MD_SPC_08_ValueStaysUnderItsCategoryWhenAPointIsMissing()
    {
        // anydoc appends the values in file order, so the 12 would sit in the row of Q2.
        string chart = Part("", "", Ser("S", Points("Q1", "Q2", "Q3"), Points((0, "10"), (2, "12"))));

        Assert.Equal("|  | S |\n| --- | --- |\n| Q1 | 10 |\n| Q2 |  |\n| Q3 | 12 |\n", Out(ChartXml.Para(), chart));
    }

    [Fact]
    public void MD_SPC_08_RowWithoutAnyTextIsNotWritten()
    {
        string chart = Part("", "", Ser("S", Points((0, "Q1"), (3, "Q4")), Points((0, "10"), (3, "13"))));

        Assert.Equal("|  | S |\n| --- | --- |\n| Q1 | 10 |\n| Q4 | 13 |\n", Out(ChartXml.Para(), chart));
    }

    [Fact]
    public void MD_SPC_08_AxisTitleIsTheTitleWhenTheChartHasNone()
    {
        string chart = Part("", Title("Axis"), Ser("S", Points("a"), Points("1")));

        Assert.Equal("**Axis**\n\n| Axis | S |\n| --- | --- |\n| a | 1 |\n", Out(ChartXml.Para(), chart));
    }

    [Fact]
    public void MD_SPC_08_ParagraphsOfATitleAreJoinedByASpaceAndATitleWithoutParagraphTextKeepsAllText()
    {
        Assert.StartsWith("**One Two**\n", Out(ChartXml.Para(), Part(Title("One", "", "Two"), "")), StringComparison.Ordinal);

        string loose = Part("<c:title><c:tx><c:rich><a:p/>text<a:p><a:r><a:t> </a:t></a:r></a:p></c:rich></c:tx></c:title>", "");
        Assert.StartsWith("**text", Out(ChartXml.Para(), loose), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_SPC_08_FirstSeriesWithCategoriesGivesTheRowsAndLaterSeriesFillTheirColumns()
    {
        string chart = Part("", "", Ser("A", "", Points("1")), Ser("B", Points("x", "y"), Points("2", "3")), Ser("C", Points("z"), Points("4", "5")));

        Assert.Equal("|  | A | B | C |\n| --- | --- | --- | --- |\n| x | 1 | 2 | 4 |\n| y |  | 3 | 5 |\n", Out(ChartXml.Para(), chart));
    }

    [Fact]
    public void MD_SPC_08_PointIndexWithTheChartPrefixIsRead()
    {
        string chart = s_sales.Replace("idx=", "c:idx=", StringComparison.Ordinal);

        Assert.Equal(SalesTable, Out(ChartXml.Para(), chart));
    }

    [Fact]
    public void MD_SPC_08_ChartTextIsTheSameAtEveryInputChunkSize()
    {
        string chart = Part(Title("A & B"), "", Ser("S", Points("x&y"), Points("1")));
        string expected = Out(ChartXml.Para(), chart);

        foreach (int size in new[] { 1, 16, 64, 257 })
        {
            Assert.Equal(expected, Out(ChartXml.Para(), chart, new DocxLimits { LexerReadSize = size }));
        }

        Assert.Contains("A & B", expected, StringComparison.Ordinal);
    }

    // ---- Caps (D12) ----

    [Fact]
    public void MD_SPC_08_ChartWritesAtMost128RowsAnd32SeriesAndACellOf256Bytes()
    {
        string markdown = Out(ChartXml.Para(), Grid(rows: 200, series: 40));

        string[] lines = markdown.TrimEnd('\n').Split('\n');
        Assert.Equal(2 + 128, lines.Length);
        Assert.Equal(1 + 32 + 1, lines[0].Count(static c => c == '|'));
        Assert.EndsWith("| 31.127 |", lines[^1], StringComparison.Ordinal);

        string wide = Out(ChartXml.Para(), Grid(rows: 1, series: 1, cell: new string('x', 1000)));
        Assert.Contains("| " + new string('x', 256) + " |", wide, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('x', 257), wide, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_SPC_08_ChartAtTheCapsWritesNoRowWithoutTextWhetherTheTableBufferHoldsItOrNot()
    {
        // Row 127 has no text, so neither the buffered path nor the overflow path of MD-LIM-03 writes it.
        string categories = Points([.. Enumerable.Range(0, 127).Select(static i => $"row-{i:D3}-xxxx"), ""]);
        string values = Points([.. Enumerable.Range(0, 127).Select(static i => $"{i:D3}-yyyyyyyy")]);
        string chart = Part("", "", [.. Enumerable.Range(0, 32).Select(s => Ser($"s{s}", s == 0 ? categories : "", values))]);

        string buffered = Out(ChartXml.Para(), chart);
        string overflowed = Out(ChartXml.Para(), chart, new DocxLimits { TableBufferBytes = 4 * 1024 });

        string[] lines = buffered.TrimEnd('\n').Split('\n');
        Assert.Equal(2 + 127, lines.Length);
        Assert.StartsWith("| row-126-xxxx | 126-yyyyyyyy |", lines[^1], StringComparison.Ordinal);
        Assert.Equal(buffered, overflowed);
    }

    [Fact]
    public void MD_SPC_08_TextBeyondTheChartTextCapIsDropped()
    {
        string markdown = Out(ChartXml.Para(), Grid(rows: 128, series: 8, cell: new string('x', 250)));

        int written = markdown.Count(static c => c == 'x');
        Assert.InRange(written, 60 * 1024, 64 * 1024);
    }

    // ---- Position ----

    [Fact]
    public void MD_SPC_08_ChartSplitsTheParagraphThatHoldsIt()
    {
        Assert.Equal("before\n\n" + SalesTable + "\nafter\n", Out(P(R("before"), Run(), R("after")), s_sales));
    }

    [Fact]
    public void MD_SPC_08_ChartIsNotNestedInTheItemOfItsParagraph()
    {
        string body = PWith(NumberingXml.NumPr(1, 0), R("a"), Run());
        byte[] docx = DiagramXml.Pack(body, [(ChartPath, Encoding.UTF8.GetBytes(s_sales)), ("word/numbering.xml", Encoding.UTF8.GetBytes(NumberingXml.BulletAndDecimal()))], Rels());

        Assert.StartsWith("- a\n\n**Sales**\n\n| Quarter", Convert(docx), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_SPC_08_ChartInACellIsOneFlatLine()
    {
        string body = Table(Tr(Tc(P(R("before"), Run(), R("after"))), Cell("other")));

        Assert.Equal("|  |  |\n| --- | --- |\n| before<br>**Sales**<br>Quarter / Widgets<br>Q1 / 10<br>Q2 / 14<br>after | other |\n", Out(body, s_sales));
    }

    [Fact]
    public void MD_SPC_08_ChartInAHiddenRunWritesNothingAndOpensNoPart()
    {
        var limits = new DocxLimits { MaxAuxiliaryPartBytes = 2048 };
        string big = Grid(rows: 128, series: 8);

        Assert.Equal("text\n", Convert(Doc(P(R("text"), Run(runProperties: "<w:vanish/>")), big), Options(limits)));
        Assert.Throws<DocSightException>(() => Convert(Doc(P(R("text"), Run()), big), Options(limits)));
    }

    // ---- The chart in a note (3.4) ----

    private const string MainRels = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rIdF\" Type=\"" + RelationshipNamespace + "/footnotes\" Target=\"footnotes.xml\"/></Relationships>";

    private static byte[] NotePackage(string noteContent, string chart) =>
        DocxBuilder.Standard(DocumentXml(P(R("a"), FootnoteRef(1))))
            .Add("word/_rels/document.xml.rels", MainRels)
            .Add("word/footnotes.xml", Footnotes(Note("1", noteContent)))
            .Add("word/_rels/footnotes.xml.rels", Rels())
            .Add(ChartPath, chart)
            .ToBytes();

    [Fact]
    public void MD_NOTE_02_NoteWithTextAndAChartIsWrittenWithTheChartIndentedInTheDefinition()
    {
        string markdown = Convert(NotePackage(PT("note") + ChartXml.Para(), s_sales));

        Assert.Equal("a[^1]\n\n[^1]: note\n\n    **Sales**\n\n    | Quarter | Widgets |\n    | --- | --- |\n    | Q1 | 10 |\n    | Q2 | 14 |\n", markdown);
    }

    [Fact]
    public void MD_NOTE_02_NoteThatHoldsOnlyAChartIsNotBlank()
    {
        Assert.StartsWith("a[^1]\n\n[^1]: **Sales**", Convert(NotePackage(ChartXml.Para(), s_sales)), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_NOTE_03_NoteWhoseChartPartWritesNothingHasABareDefinition()
    {
        Assert.Equal("a[^1]\n\n[^1]:\n", Convert(NotePackage(ChartXml.Para(), Part("", ""))));
    }

    // ---- Output cut and damage ----

    [Fact]
    public void MD_DOC_06_CutInsideTheChartTableEndsAtAFlushUnit()
    {
        byte[] docx = Doc(P(R("before"), Run(), R("after")), Grid(rows: 12, series: 3));
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);

        for (long limit = 0; limit < Encoding.UTF8.GetByteCount(full); limit += 3)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);
            AssertCutAtFlushUnit(full, limit, bytes, result);
        }
    }

    [Fact]
    public void MD_SPC_08_ChartPartThatIsDamagedWritesNothing()
    {
        string part = s_sales[..s_sales.IndexOf("<c:val>", StringComparison.Ordinal)];
        byte[] docx = RawZip.Write(
        [
            ("_rels/.rels", Encoding.UTF8.GetBytes(DocxBuilder.PackageRelationshipsXml()), false, 0),
            ("word/document.xml", Encoding.UTF8.GetBytes(DocumentXml(P(R("a"), Run(), R("b")))), false, 0),
            ("word/_rels/document.xml.rels", Encoding.UTF8.GetBytes(Rels()), false, 0),
            (ChartPath, RawZip.DeflateThenDamage(Encoding.UTF8.GetBytes(part)), true, part.Length * 2),
        ]);

        Assert.Equal("ab\n", Convert(docx, Options(new DocxLimits { LexerReadSize = 64 })));
    }
}
