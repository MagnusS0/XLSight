using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

public sealed class TableTests
{
    private const string NumberedListItem = "<w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"1\"/></w:numPr>";

    private static string Styles() => StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

    // ---- MD-TBL-01 ----

    [Fact]
    public void MD_TBL_01_TableIsAPipeTableWithOneSpaceAroundTheCellText()
    {
        string markdown = Convert(Table(Row("Name", "Qty"), Row("Bolt", "4"), Row("Nut", "12")));

        Assert.Equal("| Name | Qty |\n| --- | --- |\n| Bolt | 4 |\n| Nut | 12 |\n", markdown);
    }

    [Fact]
    public void MD_TBL_01_EmptyCellIsTwoSpacesBetweenPipes()
    {
        string markdown = Convert(Table(Row("a", "", "c"), Row("d", "e", "f")));

        Assert.Equal("|  |  |  |\n| --- | --- | --- |\n| a |  | c |\n| d | e | f |\n", markdown);
    }

    // ---- MD-TBL-02 ----

    public static TheoryData<string, string> HeaderCases => new()
    {
        // The row with the header marker is the header.
        { Table(TrWith(HeaderRow, Cell("1"), Cell("2")), Row("3", "4")), "| 1 | 2 |\n| --- | --- |\n| 3 | 4 |\n" },
        // A header marker that is switched off is not a header.
        { Table(TrWith("<w:tblHeader w:val=\"0\"/>", Cell("1"), Cell("2")), Row("3", "4")), "|  |  |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n" },
        // Only the first row can be the header.
        { Table(Row("1", "2"), TrWith(HeaderRow, Cell("3"), Cell("4"))), "|  |  |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n" },
        // Text over text with short labels is promoted to the header.
        { Table(Row("Name", "City"), Row("Ann", "Oslo"), Row("Bob", "Rome")), "| Name | City |\n| --- | --- |\n| Ann | Oslo |\n| Bob | Rome |\n" },
        // Numbers over numbers are not a header.
        { Table(Row("1", "2"), Row("3", "4"), Row("5", "6")), "|  |  |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n| 5 | 6 |\n" },
        // A first row with a merged cell is not promoted.
        { Table(Tr(Cell("Title", Span(2))), Row("a", "b"), Row("c", "d")), "|  |  |\n| --- | --- |\n| Title |  |\n| a | b |\n| c | d |\n" },
        // A merged cell in a later row does not prevent promotion.
        { Table(Row("Name", "City"), Tr(Cell("wide", Span(2))), Row("Ann", "Oslo")), "| Name | City |\n| --- | --- |\n| wide |  |\n| Ann | Oslo |\n" },
        // A table without a header gets an empty header row.
        { Table(Row("1"), Row("2")), "|  |\n| --- |\n| 1 |\n| 2 |\n" },
    };

    [Theory]
    [MemberData(nameof(HeaderCases))]
    public void MD_TBL_02_HeaderRowIsTheMarkedOrPromotedFirstRowOrAnEmptyRow(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    public static TheoryData<string, string> HeaderPromotionCases => new()
    {
        // Text over a number column is promoted to the header.
        { Table(Row("Item", "Count"), Row("a", "1"), Row("b", "2")), "| Item | Count |\n| --- | --- |\n" },
        // An empty paragraph after a label does not make the label more than one line.
        { Table(Tr(Tc(PT("Name") + "<w:p/>"), Cell("City")), Row("Ann", "Oslo")), "| Name | City |\n| --- | --- |\n" },
        // A paragraph of spaces after a label makes the label more than one line.
        { Table(Tr(Tc(PT("Name") + PT("   ")), Cell("City")), Row("Ann", "Oslo")), "|  |  |\n| --- | --- |\n" },
        // A first row with a different width from the rows below is not promoted.
        { Table(Row("a", "b"), Row("c"), Row("d")), "|  |  |\n| --- | --- |\n" },
        // A label of more than 64 characters is not promoted when nothing else decides.
        { Table(Row(new string('x', 65), "b"), Row("c", "d")), "|  |  |\n| --- | --- |\n" },
        // Repeated labels are not a header.
        { Table(Row("same", "same"), Row("a", "b")), "|  |  |\n| --- | --- |\n" },
        // A first-row value that recurs below is not a label.
        { Table(Row("red", "x"), Row("red", "y"), Row("blue", "z")), "|  |  |\n| --- | --- |\n" },
        // An unnamed first column does not prevent promotion.
        { Table(Row("", "Qty"), Row("x", "1"), Row("y", "2")), "|  | Qty |\n| --- | --- |\n| x | 1 |\n" },
        // Dates below a text label promote the row.
        { Table(Row("When", "Who"), Row("2024-01-02", "Ann"), Row("2024-02-03", "Bob")), "| When | Who |\n| --- | --- |\n" },
    };

    [Theory]
    [MemberData(nameof(HeaderPromotionCases))]
    public void MD_TBL_02_FirstRowIsPromotedOnlyWhenItReadsAsLabelsOverTheRowsBelow(string body, string expectedStart)
    {
        Assert.StartsWith(expectedStart, Convert(body), StringComparison.Ordinal);
    }

    // ---- MD-TBL-03 ----

    public static TheoryData<string, string> MergeCases => new()
    {
        // A grid span puts the content in the first column and leaves the covered columns empty.
        { Table(TrWith(HeaderRow, Cell("Wide", Span(2)), Cell("End")), Row("a", "b", "c")), "| Wide |  | End |\n| --- | --- | --- |\n| a | b | c |\n" },
        // A vertical merge continuation renders empty and its text is dropped.
        { Table(Tr(Cell("Group", VMergeRestart), Cell("a")), Tr(Cell("ignored", VMergeContinue), Cell("b"))), "|  |  |\n| --- | --- |\n| Group | a |\n|  | b |\n" },
        // A vMerge continue without a restart starts the merge.
        { Table(Tr(Cell("kept", VMergeContinue), Cell("x"))), "|  |  |\n| --- | --- |\n| kept | x |\n" },
        // A vertical merge continues below a cell that does not restart.
        { Table(Tr(Cell("a"), Cell("b")), Tr(Cell("c", VMergeContinue), Cell("d"))), "|  |  |\n| --- | --- |\n| a | b |\n|  | d |\n" },
        // A vertical merge is matched by grid column after gridBefore.
        {
            Table(
                TrWith("<w:gridBefore w:val=\"1\"/>", Cell("m", VMergeRestart), Cell("x")),
                TrWith("<w:gridBefore w:val=\"1\"/>", Cell("hidden", VMergeContinue), Cell("y"))),
            "|  |  |  |\n| --- | --- | --- |\n|  | m | x |\n|  |  | y |\n"
        },
        // gridBefore and gridAfter add empty cells.
        { Table(Row("a", "b", "c"), TrWith("<w:gridBefore w:val=\"1\"/><w:gridAfter w:val=\"1\"/>", Cell("mid"))), "| a | b | c |\n| --- | --- | --- |\n|  | mid |  |\n" },
        // A horizontal merge continuation folds into the cell that starts the merge.
        { Table(Tr(Cell("start"), Cell("cont", HMergeContinue), Cell("end")), Row("1", "2", "3")), "|  |  |  |\n| --- | --- | --- |\n| start<br>cont |  | end |\n| 1 | 2 | 3 |\n" },
    };

    [Theory]
    [MemberData(nameof(MergeCases))]
    public void MD_TBL_03_MergedAndSkippedGridColumnsKeepEveryCellInItsColumn(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_TBL_03_GridSpanOfTwoToThe31DoesNotGrowTheTableBeyondTheColumnLimit()
    {
        string markdown = Convert(Table(Tr(Cell("a", Span(2147483648)), Cell("b")), Row("c", "d")));

        string firstRow = markdown.Split('\n')[0];
        Assert.Equal(1001, firstRow.Count(static c => c == '|'));
    }

    // ---- MD-TBL-04 ----

    public static TheoryData<string, string> BlankEdgeCases => new()
    {
        // Trailing blank rows are removed.
        { Table(Row("a", "b"), Row("c", "d"), Row("", ""), Row("", "")), "| a | b |\n| --- | --- |\n| c | d |\n" },
        // Interior blank rows and columns stay.
        { Table(Row("a", "", "c"), Row("", "", ""), Row("d", "", "f")), "|  |  |  |\n| --- | --- | --- |\n| a |  | c |\n|  |  |  |\n| d |  | f |\n" },
        // Trailing blank columns are removed.
        { Table(Row("a", "b", "", ""), Row("c", "d", "", "")), "| a | b |\n| --- | --- |\n| c | d |\n" },
        // A blank column that a span covers stays.
        { Table(Tr(Cell("a", Span(2))), Row("b", "c")), "|  |  |\n| --- | --- |\n| a |  |\n| b | c |\n" },
    };

    [Theory]
    [MemberData(nameof(BlankEdgeCases))]
    public void MD_TBL_04_OnlyTrailingBlankRowsAndColumnsAreRemoved(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_DOC_04_TableWithNoContentProducesNoOutput()
    {
        Assert.Equal(string.Empty, Convert(Table(Row("", ""), Row("", ""))));
    }

    // ---- MD-TBL-05 ----

    public static TheoryData<string, string> CellContentCases => new()
    {
        // The paragraphs of a cell are joined with <br>, and empty paragraphs are dropped.
        { Table(Tr(Tc(PT("one") + "<w:p/>" + PT("  ") + PT("two")), Cell("x"))), "|  |  |\n| --- | --- |\n| one<br>two | x |\n" },
        // An undefined numbering instance is an ordinary paragraph.
        { Table(Tr(Tc(PWith(NumberedListItem, R("plain"))), Cell("x"))), "|  |  |\n| --- | --- |\n| plain | x |\n" },
        // A nested table is one line per non-empty row, with cells joined by a slash.
        { Table(Tr(Tc(PT("before") + Table(Row("a", "b"), Row("", ""), Row("", "d"))), Cell("x"))), "|  |  |\n| --- | --- |\n| before<br>a / b<br> / d | x |\n" },
        // A nested table cell keeps its blocks joined with <br>.
        { Table(Tr(Tc(Table(Tr(Tc(PT("p1") + PT("p2")), Cell("c")))), Cell("x"))), "|  |  |\n| --- | --- |\n| p1<br>p2 / c | x |\n" },
        // A nested table keeps empty slots for merged and covered columns.
        { Table(Tr(Tc(Table(Tr(Cell("a", Span(2)), Cell("b")))), Cell("x"))), "|  |  |\n| --- | --- |\n| a /  / b | x |\n" },
        // A nested table inside a nested table is flattened too.
        { Table(Tr(Tc(Table(Tr(Tc(PT("mid") + Table(Row("deep"))), Cell("c")))), Cell("x"))), "|  |  |\n| --- | --- |\n| mid<br>deep / c | x |\n" },
        // Text that looks like block syntax at the start of a cell is not escaped.
        { Table(Row("1. item", "- dash"), Row("# hash", "> quote")), "| 1. item | - dash |\n| --- | --- |\n| # hash | > quote |\n" },
        // Text that looks like inline syntax in a cell is still escaped.
        { Table(Row("a<br>b", "*x*"), Row("c", "d")), "| a\\<br>b | \\*x* |\n| --- | --- |\n| c | d |\n" },
        // Emphasis in a cell keeps its markers.
        { Table(Tr(Tc(P(R("bold", "<w:b/>"), R(" and "), R("italic", "<w:i/>"))), Cell("x"))), "|  |  |\n| --- | --- |\n| **bold** and *italic* | x |\n" },
    };

    [Theory]
    [MemberData(nameof(CellContentCases))]
    public void MD_TBL_05_CellBlocksAreFlattenedIntoOneCellLine(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_TBL_05_HeadingInACellIsBoldText()
    {
        string cell = Tc(PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title")) + PT("body"));

        string markdown = Convert(Table(Tr(cell, Cell("x"))), Styles());

        Assert.Equal("|  |  |\n| --- | --- |\n| **Title**<br>body | x |\n", markdown);
    }

    private static readonly string s_romanAndComposite = NumberingXml.Part(
        NumberingXml.Abstract(0, NumberingXml.Level(0, "lowerRoman", "%1)") + NumberingXml.Level(1, "decimal", "%1.%2")) + NumberingXml.Num(1, 0));

    public static TheoryData<string, string, string> CellListCases => new()
    {
        // Bullet items start with a bullet and take one line each.
        { PWith(NumberedListItem, R("first")) + PWith(NumberedListItem, R("second")), NumberingXml.BulletAndDecimal(), "• first<br>• second" },
        // Decimal items start with their number.
        { PWith(NumberingXml.NumPr(2, 0), R("first")) + PWith(NumberingXml.NumPr(2, 0), R("second")), NumberingXml.BulletAndDecimal(), "1. first<br>2. second" },
        // Roman and composite items start with their literal marker.
        { PWith(NumberingXml.NumPr(1, 0), R("a")) + PWith(NumberingXml.NumPr(1, 1), R("b")) + PWith(NumberingXml.NumPr(1, 0), R("c")), s_romanAndComposite, "i) a<br>i.1 b<br>ii) c" },
    };

    [Theory]
    [MemberData(nameof(CellListCases))]
    public void MD_TBL_05_ListItemsInACellStartWithTheirLiteralMarker(string cellContent, string numbering, string expectedCell)
    {
        string markdown = Md.Convert(Table(Tr(Tc(cellContent), Cell("x"))), numbering: numbering);

        Assert.Equal("|  |  |\n| --- | --- |\n| " + expectedCell + " | x |\n", markdown);
    }

    // ---- MD-TBL-06 and MD-BLK-08 ----

    [Fact]
    public void MD_TBL_06_HardBreakInACellIsBr()
    {
        string cell = Tc(P(R("a"), "<w:r><w:br/></w:r>", R("b")));

        string markdown = Convert(Table(Tr(cell, Cell("x"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| a<br>b | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_06_BreaksAtTheEdgesAndRepeatedBreaksAreDropped()
    {
        string cell = Tc(P("<w:r><w:br/></w:r>", R("a"), "<w:r><w:br/></w:r>", "<w:r><w:br/></w:r>", R("b"), "<w:r><w:br/></w:r>"));

        string markdown = Convert(Table(Tr(cell, Cell("x"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| a<br>b | x |\n", markdown);
    }

    // ---- MD-TBL-07 ----

    [Fact]
    public void MD_TBL_07_PipeInCellTextIsEscaped()
    {
        string markdown = Convert(Table(Row("a|b", "c"), Row("d", "e")));

        Assert.Equal("| a\\|b | c |\n| --- | --- |\n| d | e |\n", markdown);
    }

    [Fact]
    public void MD_TBL_07_PipeInLinkTextIsEscapedAndPipeInTheDestinationIsPercentEncoded()
    {
        string link = Link("rId1", R("x|y"));
        string markdown = Convert(Docx(Table(Tr(Tc(P(link)), Cell("c"))), relationships: HyperlinkRelationships(("rId1", "https://e.com/?a|b"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| [x\\|y](https://e.com/?a%7Cb) | c |\n", markdown);
    }

    [Theory]
    [InlineData("a`b", "``a`b``")]
    [InlineData("a|b", "`a\\|b`")]
    [InlineData("a\\|b", "`a\\\\\\|b`")]
    [InlineData("`edge", "`` `edge ``")]
    [InlineData("a``b", "```a``b```")]
    [InlineData("two\nlines", "`two lines`")]
    public void MD_TBL_07_CodeSpanInACellEscapesPipesAndPicksTheShortestSafeDelimiter(string code, string expected)
    {
        using var unit = new DocSight.Internal.Markdown.UnitBuffer();

        DocSight.Internal.Tables.CellCodeSpan.Write(System.Text.Encoding.UTF8.GetBytes(code), unit);

        Assert.Equal(expected, System.Text.Encoding.UTF8.GetString(unit.Written));
    }

    // ---- MD-TBL-08 ----

    public static TheoryData<string, string> LayoutTableCases => new()
    {
        // A table with one row and one column writes its blocks and no pipe table.
        { Table(Tr(Tc(PT("first") + PT("second")))), "first\n\nsecond\n" },
        // A table with two rows is a data table.
        { Table(Row("1"), Row("2")), "|  |\n| --- |\n| 1 |\n| 2 |\n" },
        // A table with two cells is a data table.
        { Table(Row("a", "b")), "|  |  |\n| --- | --- |\n| a | b |\n" },
        // One cell that spans columns is a data table.
        { Table(Tr(Cell("a", Span(2)))), "|  |  |\n| --- | --- |\n| a |  |\n" },
        // A table with a grid of two columns and one cell is a data table.
        { Table(2, Row("a")), "|  |\n| --- |\n| a |\n" },
        // One cell with nothing in it produces no output.
        { Table(Tr(Tc("<w:p/>"))) + PT("keep"), "keep\n" },
        // A layout table writes its paragraphs as normal paragraphs, with escaping.
        { Table(Tr(Tc(PT("1. not a list | pipe")))), "1\\. not a list | pipe\n" },
        // A layout table that holds a table writes the rows of the inner table as lines.
        { Table(Tr(Tc(PT("intro") + Table(Row("a", "b"), Row("c", "d"))))), "intro\n\na / b\n\nc / d\n" },
    };

    [Theory]
    [MemberData(nameof(LayoutTableCases))]
    public void MD_TBL_08_TableOfOneGridCellIsUnwrappedAndAWiderOrLongerTableIsADataTable(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_TBL_08_LayoutTableUnwrapsAHeadingAndKeepsItAsAHeading()
    {
        string markdown = Convert(Table(Tr(Tc(PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title")) + PT("text")))), Styles());

        Assert.Equal("# Title\n\ntext\n", markdown);
    }

    [Fact]
    public void MD_LST_10_EmptyItemInALayoutTableWritesNoMarkerAsInACell()
    {
        // The item with only white space has no marker in a cell, and a layout container keeps what its cell writes.
        string cell = Tc(PWith(NumberingXml.NumPr(1, 0), R("W")) + PWith(NumberingXml.NumPr(1, 0), R(" ")));

        Assert.Equal("- W\n", Md.Convert(Table(Tr(cell)), numbering: NumberingXml.BulletAndDecimal()));
    }

    // ---- MD-TBL-09 ----

    [Fact]
    public void MD_TBL_09_TableIsSeparatedFromTheBlocksAroundItByBlankLines()
    {
        string markdown = Convert(PT("before") + Table(Row("a", "b")) + PT("after"));

        Assert.Equal("before\n\n|  |  |\n| --- | --- |\n| a | b |\n\nafter\n", markdown);
    }

    [Fact]
    public void MD_TBL_09_TwoTablesInARowAreSeparatedByABlankLine()
    {
        string markdown = Convert(Table(Row("a", "b")) + Table(Row("c", "d")));

        Assert.Equal("|  |  |\n| --- | --- |\n| a | b |\n\n|  |  |\n| --- | --- |\n| c | d |\n", markdown);
    }

    // ---- MD-ORD-02 ----

    [Fact]
    public void MD_ORD_02_UnwrappedLayoutTableCountsAsOneBlock()
    {
        var log = new BlockLog();

        Convert(Docx(Table(Tr(Tc(PT("a") + PT("b")))) + PT("after")), Options(observer: log));

        Assert.Equal([(0, DocSight.Internal.Diagnostics.BlockKind.Table), (1, DocSight.Internal.Diagnostics.BlockKind.Paragraph)], log.Blocks.Select(static b => (b.Ordinal, b.Kind)));
    }

    [Fact]
    public void MD_ORD_02_TableWithANestedTableIsOneBlock()
    {
        var log = new BlockLog();
        string table = Table(Tr(Tc(Table(Row("a", "b"), Row("c", "d"))), Cell("x")));

        Convert(Docx(PT("before") + table + PT("after")), Options(observer: log));

        Assert.Equal([0, 1, 2], log.Blocks.Select(static b => b.Ordinal));
    }

    // ---- Content controls and custom XML around rows and cells (MD-SPC-02) ----

    public static TheoryData<string, string> WrapperCases => new()
    {
        // A content control around a cell keeps the cell in its column.
        { Table(Tr(Sdt(string.Empty, Cell("a")), Cell("b"))), "|  |  |\n| --- | --- |\n| a | b |\n" },
        // A content control around rows keeps every row.
        { Table(Sdt(string.Empty, Row("a", "b") + Row("c", "d"))), "| a | b |\n| --- | --- |\n| c | d |\n" },
        // Custom XML around rows and cells keeps their content.
        {
            Table("<w:customXml w:element=\"r\">" + Tr("<w:customXml w:element=\"c\">" + Cell("a") + "</w:customXml>", Cell("b")) + "</w:customXml>", Row("c", "d")),
            "| a | b |\n| --- | --- |\n| c | d |\n"
        },
        // A content control inside a cell keeps its paragraphs.
        { Table(Tr(Tc(Sdt(string.Empty, PT("inside"))), Cell("b"))), "|  |  |\n| --- | --- |\n| inside | b |\n" },
    };

    [Theory]
    [MemberData(nameof(WrapperCases))]
    public void MD_SPC_02_ContentControlOrCustomXmlAroundRowsAndCellsKeepsTheirContent(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_SPC_02_RowsInsideARowLevelContentControlAreReportedAsTextThatAnydocLoses()
    {
        (string markdown, string[] sidecar) = ConvertWithDeviations(Table(Row("a", "b"), Sdt(string.Empty, Row("c", "d")), Row("e", "f")));

        Assert.Equal("| a | b |\n| --- | --- |\n| c | d |\n| e | f |\n", markdown);
        Assert.Contains(sidecar, static line => line.Contains("\"kind\":\"added-text\"", StringComparison.Ordinal) && line.Contains("\"text\":\"c\"", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_SPC_02_TableWhoseRowsAllSitInAContentControlIsReportedAsATableThatAnydocLoses()
    {
        (_, string[] sidecar) = ConvertWithDeviations(Table(Sdt(string.Empty, Row("c", "d"))));

        string all = string.Join('\n', sidecar);
        Assert.Contains("\"feature\":\"tables\",\"delta\":1", all, StringComparison.Ordinal);
        Assert.Contains("\"feature\":\"table_header_rows\",\"delta\":1", all, StringComparison.Ordinal);
    }

    // ---- MD-SPC-04 ----

    [Fact]
    public void MD_SPC_04_DeletedRowWritesNoRowAndDoesNotChangeTheColumnsOfTheOthers()
    {
        string markdown = Convert(Table(Row("a", "b"), TrWith(DeletedRow, Cell("gone"), Cell("x"), Cell("y")), Row("c", "d")));

        Assert.Equal("| a | b |\n| --- | --- |\n| c | d |\n", markdown);
    }

    [Fact]
    public void MD_SPC_04_DeletedRowOfTheOnlyRowOfATableProducesNoOutput()
    {
        Assert.Equal(string.Empty, Convert(Table(TrWith(DeletedRow, Cell("gone")))));
    }

    [Fact]
    public void MD_SPC_04_DeletedRowReportsItsTextAndTheMissingCells()
    {
        (_, string[] sidecar) = ConvertWithDeviations(Table(Row("a", "b"), TrWith(DeletedRow, Cell("gone"), Cell("words")), Row("c", "d")));

        Assert.Contains(sidecar, static line => line.Contains("\"kind\":\"dropped-text\"", StringComparison.Ordinal) && line.Contains("gone", StringComparison.Ordinal));
        Assert.Contains(sidecar, static line => line.Contains("\"feature\":\"table_cells\"", StringComparison.Ordinal) && line.Contains("\"delta\":-2", StringComparison.Ordinal));
    }

    // ---- Deviation sidecar (MD-TBL-08) ----

    [Fact]
    public void MD_TBL_08_UnwrappedTableIsReportedAsAStructureDifference()
    {
        (_, string[] sidecar) = ConvertWithDeviations(Table(Tr(Tc(PT("one") + PT("two")))));

        string all = string.Join('\n', sidecar);
        Assert.Contains("\"rule\":\"MD-TBL-08\",\"kind\":\"structure\",\"feature\":\"tables\",\"delta\":-1", all, StringComparison.Ordinal);
        Assert.Contains("\"feature\":\"table_cells\",\"delta\":-2", all, StringComparison.Ordinal);
        Assert.Contains("\"feature\":\"table_header_rows\",\"delta\":-1", all, StringComparison.Ordinal);
        Assert.Contains("\"feature\":\"paragraphs\",\"delta\":1", all, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_08_DataTableHasNoStructureDifference()
    {
        (_, string[] sidecar) = ConvertWithDeviations(Table(Row("a", "b"), Row("c", "d")));

        Assert.Empty(sidecar);
    }

    [Fact]
    public void MD_TBL_05_ParagraphThatVanishesInACellDoesNotReportAParagraphCount()
    {
        (_, string[] sidecar) = ConvertWithDeviations(Table(Tr(Tc(P(R("hidden words", "<w:vanish/>"))), Cell("b")), Row("c", "d")));

        Assert.DoesNotContain(sidecar, static line => line.Contains("\"feature\":\"paragraphs\"", StringComparison.Ordinal));
        Assert.Contains(sidecar, static line => line.Contains("MD-DOC-05", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_SPC_02_ColumnThatHoldsOnlyPlaceholderTextIsKept()
    {
        string placeholder = Tc(Sdt("<w:showingPlcHdr/>", PT("Click here to enter text.")));

        (string markdown, string[] sidecar) = ConvertWithDeviations(Table(Tr(Cell("a"), placeholder), Tr(Cell("c"), placeholder)));

        Assert.Equal("|  |  |\n| --- | --- |\n| a | <!-- placeholder -->Click here to enter text.<!-- /placeholder --> |\n| c | <!-- placeholder -->Click here to enter text.<!-- /placeholder --> |\n", markdown);
        Assert.Empty(sidecar);
    }

    // ---- Limits (MD-LIM-03) ----

    private static string SmallBuffer(string body, int rows = 3, int bytes = 4096) =>
        Convert(Docx(body), Options(new DocxLimits { TableBufferRows = rows, TableBufferBytes = bytes }));

    [Fact]
    public void MD_LIM_03_HeaderIsDecidedOnTheBufferedRows()
    {
        // The rows below the header have numbers in the first column, so a full read promotes the first row. The first rows that fit the buffer say the same.
        string body = Table(2, Row("Item", "Name"), Row("1", "a"), Row("2", "b"), Row("3", "c"), Row("4", "d"), Row("5", "e"));

        string small = SmallBuffer(body, rows: 3);

        Assert.StartsWith("| Item | Name |\n| --- | --- |\n| 1 | a |\n", small, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_03_OverflowedTableKeepsTrailingBlankRowsAndColumns()
    {
        string body = Table(2, Row("a", "b"), Row("c", "d"), Row("e", "f"), Row("g", "h"), Row("", ""), Row("", ""));

        string small = SmallBuffer(body, rows: 3);

        Assert.EndsWith("| g | h |\n|  |  |\n|  |  |\n", small, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_03_OverflowedTableReportsTheTrailingBlankRowsThatAnydocTrims()
    {
        string body = Table(2, Row("a", "b"), Row("c", "d"), Row("e", "f"), Row("g", "h"), Row("", ""), Row("", ""));
        using var sidecar = new MemoryStream();
        using (var recorder = new DocSight.Internal.Diagnostics.DeviationRecorder(sidecar))
        {
            Convert(Docx(body), Options(new DocxLimits { TableBufferRows = 3 }, deviations: recorder));
        }

        string text = System.Text.Encoding.UTF8.GetString(sidecar.ToArray());
        Assert.Contains("\"rule\":\"MD-LIM-03\",\"kind\":\"structure\",\"feature\":\"table_cells\",\"delta\":4", text, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_03_OverflowedTableFoldsCellsBeyondTheGridIntoTheLastColumn()
    {
        string body = Table(2, Row("a", "b"), Row("c", "d"), Row("e", "f"), Row("g", "h", "i"), Row("j"));

        string small = SmallBuffer(body, rows: 3);

        Assert.EndsWith("| g | h<br>i |\n| j |  |\n", small, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_03_OverflowedTableWithoutAGridHasTheWidthOfTheWidestBufferedRow()
    {
        string body = Table(Row("a", "b"), Row("c", "d", "x"), Row("e", "f"), Row("g", "h"));

        string small = SmallBuffer(body, rows: 3);

        Assert.Contains("| c | d | x |\n| e | f |  |\n", small, StringComparison.Ordinal);
    }

    private static string OversizedCell(int paragraphs) => Tc(string.Concat(Enumerable.Range(0, paragraphs).Select(static i => PT("paragraph " + i + " " + new string('x', 80)))));

    public static TheoryData<string, int, int> StreamedTableCases => new()
    {
        // A table that passes the row limit is written row by row with the same cells.
        { Numbered(12, 3, grid: 3), 3, 4096 },
        // A row larger than the buffer is written cell block by cell block with the same text.
        { Table(2, Tr(OversizedCell(8), Cell("x")), Row("y", "z")), 4, 512 },
        // An oversized cell in the middle of a row keeps the columns aligned.
        { Table(3, Tr(Cell("a"), OversizedCell(8), Cell("c")), Tr(Cell("d"), Cell("e"), Cell("f"))), 4, 512 },
        // An oversized row handles spans, merges and fills.
        {
            Table(4, Tr(OversizedCell(8), Cell("wide", Span(2)), Cell("e", VMergeRestart)), TrWith("<w:gridBefore w:val=\"1\"/>", Cell("b"), Cell("skip", VMergeContinue))),
            4,
            512
        },
    };

    [Theory]
    [MemberData(nameof(StreamedTableCases))]
    public void MD_LIM_03_TableThatPassesTheBufferIsStreamedWithTheSameOutput(string body, int rows, int bytes)
    {
        Assert.Equal(Convert(body), SmallBuffer(body, rows, bytes));
    }

    [Fact]
    public void MD_LIM_03_OversizedFirstRowWithTheHeaderMarkerGetsAnEmptyHeader()
    {
        string body = Table(2, TrWith(HeaderRow, OversizedCell(8), Cell("x")), Row("y", "z"));

        string small = SmallBuffer(body, rows: 4, bytes: 512);

        Assert.StartsWith("|  |  |\n| --- | --- |\n| paragraph 0 ", small, StringComparison.Ordinal);
        Assert.EndsWith("| x |\n| y | z |\n", small, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_03_OneColumnTableWhoseFirstCellPassesTheBufferIsUnwrappedToBlocks()
    {
        string body = Table(1, Tr(OversizedCell(12)));

        string small = SmallBuffer(body, rows: 4, bytes: 512);

        Assert.Equal(Convert(body), small);
        Assert.DoesNotContain("|", small, StringComparison.Ordinal);
        Assert.Contains("paragraph 11", small, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_03_UnwrappedTableStaysUnwrappedForItsLaterCells()
    {
        string body = Table(1, Tr(OversizedCell(12)), Row("second row"), Row("third row"));

        string small = SmallBuffer(body, rows: 4, bytes: 512);

        Assert.DoesNotContain("|", small, StringComparison.Ordinal);
        Assert.EndsWith("second row\n\nthird row\n", small, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_03_UnwrappedLayoutTableKeepsADataTableThatFollowsInItsCellAsAPipeTable()
    {
        string body = Table(1, Tr(Tc(string.Concat(Enumerable.Range(0, 12).Select(static i => PT("paragraph " + i + " " + new string('x', 80)))) + Table(2, Row("h1", "h2"), Row("a", "b")))));

        string small = SmallBuffer(body, rows: 4, bytes: 512);

        Assert.EndsWith("\n\n| h1 | h2 |\n| --- | --- |\n| a | b |\n", small, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_03_TableWithMoreThanOneColumnWhoseFirstCellPassesTheBufferIsAPipeTable()
    {
        string body = Table(2, Tr(OversizedCell(12), Cell("x")));

        string small = SmallBuffer(body, rows: 4, bytes: 512);

        Assert.StartsWith("|  |  |\n| --- | --- |\n| paragraph 0 ", small, StringComparison.Ordinal);
        Assert.Equal(Convert(body), small);
    }

    [Fact]
    public void MD_LIM_03_OversizedNestedTableLineGoesOutInPartsWithoutLosingText()
    {
        string inner = Table(Tr(OversizedCell(10), Cell("tail")));
        string body = Table(2, Tr(Tc(inner), Cell("x")), Row("y", "z"));

        string small = SmallBuffer(body, rows: 4, bytes: 512);

        for (int i = 0; i < 10; i++)
        {
            Assert.Contains("paragraph " + i + " ", small, StringComparison.Ordinal);
        }

        Assert.Contains("tail", small, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_03_CellLargerThanTheWholeBufferIsWrittenInFull()
    {
        string huge = new string('w', 5000);
        string body = Table(2, Tr(Tc(PT(huge)), Cell("x")), Row("y", "z"));

        string small = SmallBuffer(body, rows: 4, bytes: 512);

        Assert.Equal(Convert(body), small);
        Assert.Contains(huge, small, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_03_TableOfManyEmptyCellsIsBoundedByTheCellCharge()
    {
        string body = Table(0, Tr(string.Concat(Enumerable.Repeat(Cell("x"), 400))), Tr(string.Concat(Enumerable.Repeat(Cell("y"), 400))));

        string small = SmallBuffer(body, rows: 4, bytes: 2048);

        Assert.Equal(400, small.Count(static c => c == 'x'));
        Assert.Equal(400, small.Count(static c => c == 'y'));
    }
}
