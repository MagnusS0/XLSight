using DocSight.Internal.Package;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Column placement, cut points and block form of tables at the buffer edges and in nested tables (MD-TBL-02, -03, -05, -08, MD-LIM-03).
public sealed class TableRowStateTests
{
    private const string HMergeRestart = "<w:hMerge w:val=\"restart\"/>";

    private static readonly string s_codeStyles = TestSupport.StyleXml.StylesPart(TestSupport.StyleXml.Style("Code", name: "Source Code"));

    // A one-cell layout table that holds the given cell content. Word ends a cell with a paragraph, so one follows a nested table.
    private static string Wrap(string content) => Table(Tr(Tc(content + "<w:p/>")));

    // ---- Code in a cell cut at the part size (MD-TBL-05, MD-DOC-03) ----

    public static TheoryData<string, int> WideCharacters => new()
    {
        { "é", 1 },
        { "é", 0 },
        { "€", 2 },
        { "€", 1 },
        { "€", 0 },
        { "\U0001F600", 3 },
        { "\U0001F600", 2 },
        { "\U0001F600", 1 },
        { "\U0001F600", 0 },
    };

    [Theory]
    [MemberData(nameof(WideCharacters))]
    public void MD_TBL_05_CellCodeLongerThanThePartSplitsOnACharacterBoundary(string character, int bytesBeforeCut)
    {
        // The character starts this many bytes before the end of the first part, so the part boundary falls inside it when bytesBeforeCut > 0.
        const int part = 64 * 1024;
        int prefix = part - bytesBeforeCut;
        string code = PWith("<w:pStyle w:val=\"Code\"/>", R(new string('a', prefix) + character));
        byte[] docx = Docx(Table(Tr(Tc(code), Cell("B"))), s_codeStyles);

        string markdown = ConvertStrict(docx, limits: null);

        Assert.Contains(character, markdown, StringComparison.Ordinal);
        Assert.Equal(prefix, markdown.Count(static c => c == 'a'));
    }

    // ---- A horizontal merge continuation that passes the buffer (MD-TBL-03, MD-LIM-03) ----

    [Fact]
    public void MD_TBL_03_HMergeContinuationThatPassesTheBufferKeepsTheNextCellInItsColumn()
    {
        string continuation = Tc(string.Concat(Enumerable.Repeat(PT(new string('a', 100)), 30)), HMergeContinue);
        string body = Table(3, Tr(Cell("origin", HMergeRestart), continuation, Cell("End")), Row("1", "2", "3"));
        byte[] docx = Docx(body);

        string buffered = ConvertStrict(docx, limits: null);
        string streamed = ConvertStrict(docx, new DocxLimits { TableBufferBytes = 1024 });

        string firstRow = buffered.Split('\n')[2];
        Assert.EndsWith(" |  | End |", firstRow, StringComparison.Ordinal);
        Assert.Equal(buffered, streamed);
    }

    // ---- The 1000-column cap in a nested row (MD-TBL-03) ----

    [Fact]
    public void MD_TBL_03_NestedRowPastColumn1000FoldsIntoTheLastSlot()
    {
        string markdown = Convert(Wrap(Table(Tr(Tc(PT("A"), Span(1000)), Cell("B")))));

        string expected = "A" + string.Concat(Enumerable.Repeat(" / ", 999)) + "B\n";
        Assert.Equal(1000, markdown.TrimEnd('\n').Split(" / ").Length);
        Assert.Equal(expected, markdown);
    }

    // ---- A nested table in a label cell (MD-TBL-02) ----

    [Fact]
    public void MD_TBL_02_LabelCellWithANestedTableHasNoPlainTextSoTheFirstRowIsData()
    {
        string body = Table(Tr(Cell("City"), Tc(Table(Tr(Cell("Nested"))) + PT("Name"))), Row("Oslo", "Ann"), Row("Rome", "Bob"));

        string markdown = Convert(body);

        Assert.Equal("|  |  |\n| --- | --- |\n| City | Nested<br>Name |\n| Oslo | Ann |\n| Rome | Bob |\n", markdown);
    }

}
