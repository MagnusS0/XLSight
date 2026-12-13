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

    // ---- A nested row cut at the buffer edge (MD-LIM-03) ----

    [Fact]
    public void MD_LIM_03_NestedRowCutAtTheBufferEdgeKeepsLinkDestinationsWhole()
    {
        string url = "https://example.org/" + new string('z', 300);
        var broken = new List<int>();
        for (int filler = 0; filler <= 1600; filler += 37)
        {
            string nested = Table(Tr(Tc(PT(new string('a', filler)) + P(Link("rId1", R("click"))))));
            string body = Table(Tr(Cell("A"), Tc(nested + "<w:p/>")));
            byte[] docx = Docx(body, relationships: HyperlinkRelationships(("rId1", url)));

            string markdown = ConvertStrict(docx, new DocxLimits { TableBufferBytes = 1024 });

            if (!markdown.Contains("(" + url + ")", StringComparison.Ordinal))
            {
                broken.Add(filler);
            }
        }

        Assert.Empty(broken);
    }

    public static TheoryData<string> OversizedLineConstructs => ["link", "bold", "entity", "anchor"];

    // A nested paragraph larger than the whole table buffer has to be cut. The cut must not split a link destination, a delimiter run,
    // an entity or an anchor at any cut position.
    [Theory]
    [MemberData(nameof(OversizedLineConstructs))]
    public void MD_LIM_03_NestedTextLargerThanTheBufferIsNotCutInsideInlineSyntax(string construct)
    {
        string url = "https://example.org/" + new string('z', 40);
        (string runs, string whole, string split) = construct switch
        {
            "link" => (Link("rId1", R("click")), "(" + url + ")", "](<br>"),
            "bold" => (R("bold", "<w:b/>"), "**", "*<br>*"),
            "entity" => (R("&copy;"), "&amp;", "&<br>"),
            _ => (BookmarkStart("x") + R("t"), "<a id=\"x\"></a>", "<a<br>"),
        };

        var broken = new List<int>();
        for (int filler = 0; filler <= 700; filler++)
        {
            string paragraph = P(R(new string('a', filler) + " "), runs, R(" " + new string('b', 700)));
            string body = RefTo("x") + Table(Tr(Cell("A"), Tc(Table(Tr(Tc(paragraph))) + "<w:p/>")));
            byte[] docx = Docx(body, relationships: HyperlinkRelationships(("rId1", url)));

            string markdown = ConvertStrict(docx, new DocxLimits { TableBufferBytes = 512 });

            if (!markdown.Contains(whole, StringComparison.Ordinal) || markdown.Contains(split, StringComparison.Ordinal))
            {
                broken.Add(filler);
            }
        }

        Assert.Empty(broken);
    }

    // A '<' that no letter, '/', '!' or '?' follows opens no tag, so a cut does not move back to it. A cut moves back at most a short way.
    [Fact]
    public void MD_LIM_03_NestedTextWithLessThanSignsIsCutNearTheBufferEdge()
    {
        string text = "start " + string.Concat(Enumerable.Repeat("a < b ", 200));
        string body = Table(Tr(Cell("A"), Tc(Table(Tr(Tc(PT(text)))) + "<w:p/>")));

        string markdown = ConvertStrict(Docx(body), new DocxLimits { TableBufferBytes = 512 });

        string[] pieces = markdown.Split("<br>");
        Assert.True(pieces.Length > 1);
        Assert.All(pieces[..^1], piece => Assert.True(piece.Length > 200, piece));
    }

    // ---- A nested row written as a paragraph of a layout container (MD-TBL-08, MD-ESC-04) ----

    [Theory]
    [InlineData("# Title", "value")]
    [InlineData("## Title", "value")]
    [InlineData("- item", "value")]
    [InlineData("> quote", "value")]
    [InlineData("1. first", "value")]
    [InlineData("12) twelfth", "value")]
    [InlineData("+ plus", "value")]
    [InlineData("* star", "value")]
    [InlineData("---", "")]
    [InlineData("===", "")]
    [InlineData("___", "")]
    [InlineData("~~~ fence", "")]
    [InlineData("``` fence", "")]
    [InlineData("#hashtag", "value")]
    [InlineData("2024.", "value")]
    public void MD_TBL_08_NestedRowInALayoutContainerEscapesLineStartSyntax(string first, string second)
    {
        string row = second.Length > 0 ? Row(first, second) : Row(first);
        string markdown = Convert(Wrap(Table(row)));

        // The row is a paragraph of the body, so it starts a line and gets the escapes of any paragraph with the same text.
        string expected = Convert(PT(second.Length > 0 ? first + " / " + second : first));
        Assert.Equal(expected, markdown);
    }

    [Fact]
    public void MD_TBL_08_NestedRowInALayoutContainerKeepsTheCellFormOfBoldText()
    {
        string markdown = Convert(Wrap(Table(Tr(Tc(P(R("bold", "<w:b/>"))), Tc(PT("text"))))));

        Assert.Equal("**bold** / text\n", markdown);
    }

    [Fact]
    public void MD_TBL_08_NestedRowInALayoutContainerThatStartsWithAPlaceholderPutsTheMarkerOnItsOwnLine()
    {
        string placeholder = Sdt("<w:showingPlcHdr/>", R("1. Click ") + R("here", "<w:i/>"));
        string markdown = Convert(Wrap(Table(Tr(Tc(P(placeholder)), Tc(PT("value"))))));

        // A line that starts with a comment is an HTML block in CommonMark, so the row gets the form of a body paragraph (MD-SPC-02).
        string expected = Convert(P(placeholder + R(" / value")));
        Assert.Equal(expected, markdown);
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

    // ---- Merge markers in a one-column table (MD-TBL-08) ----

    [Theory]
    [InlineData(0, VMergeRestart)]
    [InlineData(1, VMergeRestart)]
    [InlineData(0, HMergeRestart)]
    [InlineData(0, VMergeContinue)]
    [InlineData(1, VMergeContinue)]
    [InlineData(1, HMergeRestart)]
    [InlineData(1, HMergeContinue)]
    public void MD_TBL_08_OneCellTableWithMergeMarkersIsALayoutContainer(int grid, string merge)
    {
        string markdown = Convert(Table(grid, Tr(Cell("X", merge))));

        Assert.Equal("X\n", markdown);
    }
}
