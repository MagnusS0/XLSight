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

    public static TheoryData<string, string, string> ChartCases => new()
    {
        // A chart writes a bold title and a table with the axis title and the series names in the header.
        { ChartXml.Para(), s_sales, SalesTable },
        // A chart with a title and no series writes the title only.
        { ChartXml.Para(), Part(Title("Only"), ""), "**Only**\n" },
        // A series without categories writes the title only.
        { ChartXml.Para(), Part(Title("T"), "", Ser("S", "", Points("1"))), "**T**\n" },
        // A scatter chart writes its title and the table of its points (MD-SPC-13).
        {
            ChartXml.Para(),
            Part(Title("T"), "").Replace("</c:barChart>", "<c:ser><c:xVal><c:numRef><c:numCache><c:pt idx=\"0\"><c:v>1</c:v></c:pt></c:numCache></c:numRef></c:xVal></c:ser></c:barChart>", StringComparison.Ordinal),
            "**T**\n\n| Series | x | y |\n| --- | --- | --- |\n|  | 1 |  |\n"
        },
        // A chart with neither title nor table writes nothing, and no alt text.
        { PT("a") + ChartXml.Para() + PT("b"), Part("", ""), "a\n\nb\n" },
        // A value stays under its category when a point is missing: the 12 is the point with index 2, so it sits in the row of Q3.
        { ChartXml.Para(), Part("", "", Ser("S", Points("Q1", "Q2", "Q3"), Points((0, "10"), (2, "12")))), "|  | S |\n| --- | --- |\n| Q1 | 10 |\n| Q2 |  |\n| Q3 | 12 |\n" },
        // A point index written with a character reference is the same index.
        {
            ChartXml.Para(),
            Part("", "", Ser("S", Points("Q1", "Q2", "Q3"), Points((0, "10"), (2, "12")))).Replace("idx=\"2\"", "idx=\"&#50;\"", StringComparison.Ordinal),
            "|  | S |\n| --- | --- |\n| Q1 | 10 |\n| Q2 |  |\n| Q3 | 12 |\n"
        },
        // A row without any text is not written.
        { ChartXml.Para(), Part("", "", Ser("S", Points((0, "Q1"), (3, "Q4")), Points((0, "10"), (3, "13")))), "|  | S |\n| --- | --- |\n| Q1 | 10 |\n| Q4 | 13 |\n" },
        // The axis title is the title when the chart has none.
        { ChartXml.Para(), Part("", Title("Axis"), Ser("S", Points("a"), Points("1"))), "**Axis**\n\n| Axis | S |\n| --- | --- |\n| a | 1 |\n" },
        // The first series with categories gives the rows, and later series fill their columns.
        {
            ChartXml.Para(),
            Part("", "", Ser("A", "", Points("1")), Ser("B", Points("x", "y"), Points("2", "3")), Ser("C", Points("z"), Points("4", "5"))),
            "|  | A | B | C |\n| --- | --- | --- | --- |\n| x | 1 | 2 | 4 |\n| y |  | 3 | 5 |\n"
        },
        // A point index with the chart prefix is read.
        { ChartXml.Para(), s_sales.Replace("idx=", "c:idx=", StringComparison.Ordinal), SalesTable },
        // A chart splits the paragraph that holds it.
        { P(R("before"), Run(), R("after")), s_sales, "before\n\n" + SalesTable + "\nafter\n" },
        // A chart in a cell is one flat line.
        {
            Table(Tr(Tc(P(R("before"), Run(), R("after"))), Cell("other"))),
            s_sales,
            "|  |  |\n| --- | --- |\n| before<br>**Sales**<br>Quarter / Widgets<br>Q1 / 10<br>Q2 / 14<br>after | other |\n"
        },
    };

    [Theory]
    [MemberData(nameof(ChartCases))]
    public void MD_SPC_08_ChartWritesABoldTitleAndATableOfItsCachedValues(string body, string chartPart, string expected)
    {
        Assert.Equal(expected, Out(body, chartPart));
    }

    [Fact]
    public void MD_SPC_08_ParagraphsOfATitleAreJoinedByASpaceAndATitleWithoutParagraphTextKeepsAllText()
    {
        Assert.StartsWith("**One Two**\n", Out(ChartXml.Para(), Part(Title("One", "", "Two"), "")), StringComparison.Ordinal);

        string loose = Part("<c:title><c:tx><c:rich><a:p/>text<a:p><a:r><a:t> </a:t></a:r></a:p></c:rich></c:tx></c:title>", "");
        Assert.StartsWith("**text", Out(ChartXml.Para(), loose), StringComparison.Ordinal);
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

    // ---- Caps (MD-SPC-08) ----

    [Fact]
    public void MD_SPC_08_ChartWritesAtMost128RowsAnd32SeriesAndACellOf256Bytes()
    {
        string markdown = Out(ChartXml.Para(), Grid(rows: 200, series: 40));

        string[] lines = markdown.TrimEnd('\n').Split('\n');
        Assert.Equal(2 + 128 + 2, lines.Length);
        Assert.Equal(1 + 32 + 1, lines[0].Count(static c => c == '|'));
        Assert.EndsWith("| 31.127 |", lines[^3], StringComparison.Ordinal);
        Assert.Equal("**\\[DocSight: 72 more chart rows not written]**", lines[^1]);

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
    public void MD_SPC_08_ChartIsNotNestedInTheItemOfItsParagraph()
    {
        string body = PWith(NumberingXml.NumPr(1, 0), R("a"), Run());
        byte[] docx = DiagramXml.Pack(body, [(ChartPath, Encoding.UTF8.GetBytes(s_sales)), ("word/numbering.xml", Encoding.UTF8.GetBytes(NumberingXml.BulletAndDecimal()))], Rels());

        Assert.StartsWith("- a\n\n**Sales**\n\n| Quarter", Convert(docx), StringComparison.Ordinal);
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

    [Fact]
    public void MD_SPC_08_TitleThatFillsItsCapKeepsTheCapWhenAnotherParagraphAndLooseTextFollow()
    {
        string full = new('x', 1024);
        string title = $"<c:title><c:tx><c:rich><a:p><a:r><a:t>{full}</a:t></a:r></a:p><a:p><a:r><a:t>y</a:t></a:r></a:p>Z</c:rich></c:tx></c:title>";

        Assert.StartsWith("**" + full + "**\n", Out(ChartXml.Para(), Part(title, "")), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_NOTE_02_NoteWhoseChartRelationshipNamesNoPartIsBlank()
    {
        byte[] docx = DocxBuilder.Standard(DocumentXml(P(R("a"), FootnoteRef(1))))
            .Add("word/_rels/document.xml.rels", MainRels)
            .Add("word/footnotes.xml", Footnotes(Note("1", ChartXml.Para())))
            .Add("word/_rels/footnotes.xml.rels", Rels())
            .ToBytes();

        Assert.Equal("a\n", Convert(docx));
    }

    [Fact]
    public void MD_SPC_08_ChartPartCutAtTheEndOfTheInputWritesNothingAndKeepsTheParagraphWhole()
    {
        string part = s_sales[..s_sales.IndexOf("</c:val>", StringComparison.Ordinal)];

        Assert.Equal("ab\n", Convert(Doc(P(R("a"), Run(), R("b")), part)));
    }

    [Fact]
    public void MD_SPC_08_LinkedTitleWritesTheCachedTextWithoutTheFormula()
    {
        string title = "<c:title><c:tx><c:strRef><c:f>Sheet1!$A$1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>Sales</c:v></c:pt></c:strCache></c:strRef></c:tx></c:title>";

        Assert.StartsWith("**Sales**\n", Out(ChartXml.Para(), Part(title, "")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MD_SPC_11_ChartWinsOverSmartArtWhicheverComesFirstInTheDrawing(bool diagramFirst)
    {
        string diagram = $"<dgm:relIds xmlns:dgm=\"{DiagramXml.DiagramNamespace}\" r:dm=\"rIdD\" r:lo=\"rIdL\"/>";
        string chart = $"<c:chart xmlns:c=\"{ChartNamespace}\" r:id=\"rIdC\"/>";
        string drawing = "<w:r><w:drawing><wp:inline><wp:docPr id=\"1\" name=\"Group\"/><a:graphic><a:graphicData>"
            + (diagramFirst ? diagram + chart : chart + diagram)
            + "</a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";
        string rels = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + $"<Relationship Id=\"rIdC\" Type=\"{ChartType}\" Target=\"charts/chart1.xml\"/>"
            + $"<Relationship Id=\"rIdD\" Type=\"{DiagramXml.DiagramDataType}\" Target=\"diagrams/data1.xml\"/></Relationships>";
        byte[] docx = DiagramXml.Pack(
            P(drawing),
            [(ChartPath, Encoding.UTF8.GetBytes(s_sales)), (DiagramXml.DataPath, Encoding.UTF8.GetBytes(DiagramXml.Data(DiagramXml.Pt("One"))))],
            rels);

        Assert.Equal(SalesTable, Convert(docx));
    }

    [Fact]
    public void MD_LIM_08_NotesWithMissingChartPartsDoNotScanThePackageDirectoryForEachDrawing()
    {
        const int Notes = 200;
        string refs = string.Concat(Enumerable.Range(1, Notes).Select(id => FootnoteRef(id)));
        string notes = string.Concat(Enumerable.Range(1, Notes).Select(id => Note(id.ToString(System.Globalization.CultureInfo.InvariantCulture), ChartXml.Para() + ChartXml.Para() + ChartXml.Para())));
        DocxBuilder builder = DocxBuilder.Standard(DocumentXml(P(R("a") + refs)))
            .Add("word/_rels/document.xml.rels", MainRels)
            .Add("word/footnotes.xml", Footnotes(notes))
            .Add("word/_rels/footnotes.xml.rels", Rels());
        for (int i = 0; i < 3000; i++)
        {
            builder.Add($"customXml\\item{i}.xml", "<a/>");
        }

        byte[] docx = builder.ToBytes();
        _ = Convert(docx);

        long before = GC.GetAllocatedBytesForCurrentThread();
        string output = Convert(docx);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal("a\n", output);
        Assert.True(allocated < 16_000_000, $"{allocated} bytes allocated");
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

    [Fact]
    public void CharacterReferenceInChartRelationshipIdResolvesToSameChart()
    {
        string chart = ChartXml.Part(ChartXml.Title("Only"), "");

        Assert.Equal("**Only**\n", Md.Convert(ChartXml.Doc(P(ChartXml.Run("rId&#67;")), chart)));
    }
}
