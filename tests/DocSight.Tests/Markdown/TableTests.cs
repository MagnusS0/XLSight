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

    [Fact]
    public void MD_TBL_02_RowWithTheHeaderMarkerIsTheHeader()
    {
        string markdown = Convert(Table(TrWith(HeaderRow, Cell("1"), Cell("2")), Row("3", "4")));

        Assert.Equal("| 1 | 2 |\n| --- | --- |\n| 3 | 4 |\n", markdown);
    }

    [Fact]
    public void MD_TBL_02_HeaderMarkerThatIsSwitchedOffIsNotAHeader()
    {
        string markdown = Convert(Table(TrWith("<w:tblHeader w:val=\"0\"/>", Cell("1"), Cell("2")), Row("3", "4")));

        Assert.Equal("|  |  |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n", markdown);
    }

    [Fact]
    public void MD_TBL_02_OnlyTheFirstRowCanBeTheHeader()
    {
        string markdown = Convert(Table(Row("1", "2"), TrWith(HeaderRow, Cell("3"), Cell("4"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n", markdown);
    }

    [Fact]
    public void MD_TBL_02_TextOverANumberColumnIsPromotedToTheHeader()
    {
        string markdown = Convert(Table(Row("Item", "Count"), Row("a", "1"), Row("b", "2")));

        Assert.StartsWith("| Item | Count |\n| --- | --- |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_02_TextOverTextWithShortLabelsIsPromotedToTheHeader()
    {
        string markdown = Convert(Table(Row("Name", "City"), Row("Ann", "Oslo"), Row("Bob", "Rome")));

        Assert.Equal("| Name | City |\n| --- | --- |\n| Ann | Oslo |\n| Bob | Rome |\n", markdown);
    }

    [Fact]
    public void MD_TBL_02_EmptyParagraphAfterALabelDoesNotMakeTheLabelMoreThanOneLine()
    {
        string label = Tc(PT("Name") + "<w:p/>");

        string markdown = Convert(Table(Tr(label, Cell("City")), Row("Ann", "Oslo")));

        Assert.StartsWith("| Name | City |\n| --- | --- |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_02_ParagraphOfSpacesAfterALabelMakesTheLabelMoreThanOneLine()
    {
        string label = Tc(PT("Name") + PT("   "));

        string markdown = Convert(Table(Tr(label, Cell("City")), Row("Ann", "Oslo")));

        Assert.StartsWith("|  |  |\n| --- | --- |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_02_NumbersOverNumbersAreNotAHeader()
    {
        string markdown = Convert(Table(Row("1", "2"), Row("3", "4"), Row("5", "6")));

        Assert.Equal("|  |  |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n| 5 | 6 |\n", markdown);
    }

    [Fact]
    public void MD_TBL_02_FirstRowWithAMergedCellIsNotPromoted()
    {
        string markdown = Convert(Table(Tr(Cell("Title", Span(2))), Row("a", "b"), Row("c", "d")));

        Assert.Equal("|  |  |\n| --- | --- |\n| Title |  |\n| a | b |\n| c | d |\n", markdown);
    }

    [Fact]
    public void MD_TBL_02_MergedCellInALaterRowDoesNotPreventPromotion()
    {
        string markdown = Convert(Table(Row("Name", "City"), Tr(Cell("wide", Span(2))), Row("Ann", "Oslo")));

        Assert.Equal("| Name | City |\n| --- | --- |\n| wide |  |\n| Ann | Oslo |\n", markdown);
    }

    [Fact]
    public void MD_TBL_02_FirstRowWithADifferentWidthFromTheRowsBelowIsNotPromoted()
    {
        string markdown = Convert(Table(Row("a", "b"), Row("c"), Row("d")));

        Assert.StartsWith("|  |  |\n| --- | --- |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_02_LabelOfMoreThan64CharactersIsNotPromotedWhenNothingElseDecides()
    {
        string longLabel = new('x', 65);
        string markdown = Convert(Table(Row(longLabel, "b"), Row("c", "d")));

        Assert.StartsWith("|  |  |\n| --- | --- |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_02_RepeatedLabelsAreNotAHeader()
    {
        string markdown = Convert(Table(Row("same", "same"), Row("a", "b")));

        Assert.StartsWith("|  |  |\n| --- | --- |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_02_FirstRowValueThatRecursBelowIsNotALabel()
    {
        string markdown = Convert(Table(Row("red", "x"), Row("red", "y"), Row("blue", "z")));

        Assert.StartsWith("|  |  |\n| --- | --- |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_02_UnnamedFirstColumnDoesNotPreventPromotion()
    {
        string markdown = Convert(Table(Row("", "Qty"), Row("x", "1"), Row("y", "2")));

        Assert.StartsWith("|  | Qty |\n| --- | --- |\n| x | 1 |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_02_DatesBelowATextLabelPromoteTheRow()
    {
        string markdown = Convert(Table(Row("When", "Who"), Row("2024-01-02", "Ann"), Row("2024-02-03", "Bob")));

        Assert.StartsWith("| When | Who |\n| --- | --- |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_TBL_02_TableWithoutHeaderGetsAnEmptyHeaderRow()
    {
        string markdown = Convert(Table(Row("1"), Row("2")));

        Assert.Equal("|  |\n| --- |\n| 1 |\n| 2 |\n", markdown);
    }

    // ---- MD-TBL-03 ----

    [Fact]
    public void MD_TBL_03_GridSpanPutsTheContentInTheFirstColumnAndLeavesTheCoveredColumnsEmpty()
    {
        string markdown = Convert(Table(TrWith(HeaderRow, Cell("Wide", Span(2)), Cell("End")), Row("a", "b", "c")));

        Assert.Equal("| Wide |  | End |\n| --- | --- | --- |\n| a | b | c |\n", markdown);
    }

    [Fact]
    public void MD_TBL_03_VerticalMergeContinuationRendersEmptyAndItsTextIsDropped()
    {
        string markdown = Convert(Table(
            Tr(Cell("Group", VMergeRestart), Cell("a")),
            Tr(Cell("ignored", VMergeContinue), Cell("b"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| Group | a |\n|  | b |\n", markdown);
    }

    [Fact]
    public void MD_TBL_03_VMergeContinueWithoutRestartStartsMerge()
    {
        string markdown = Convert(Table(Tr(Cell("kept", VMergeContinue), Cell("x"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| kept | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_03_VerticalMergeContinuesBelowACellThatDoesNotRestart()
    {
        string markdown = Convert(Table(Tr(Cell("a"), Cell("b")), Tr(Cell("c", VMergeContinue), Cell("d"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| a | b |\n|  | d |\n", markdown);
    }

    [Fact]
    public void MD_TBL_03_VerticalMergeIsMatchedByGridColumnAfterGridBefore()
    {
        string first = TrWith("<w:gridBefore w:val=\"1\"/>", Cell("m", VMergeRestart), Cell("x"));
        string second = TrWith("<w:gridBefore w:val=\"1\"/>", Cell("hidden", VMergeContinue), Cell("y"));

        string markdown = Convert(Table(first, second));

        Assert.Equal("|  |  |  |\n| --- | --- | --- |\n|  | m | x |\n|  |  | y |\n", markdown);
    }

    [Fact]
    public void MD_TBL_03_GridBeforeAndGridAfterAddEmptyCells()
    {
        string markdown = Convert(Table(
            Row("a", "b", "c"),
            TrWith("<w:gridBefore w:val=\"1\"/><w:gridAfter w:val=\"1\"/>", Cell("mid"))));

        Assert.Equal("| a | b | c |\n| --- | --- | --- |\n|  | mid |  |\n", markdown);
    }

    [Fact]
    public void MD_TBL_03_HorizontalMergeContinuationFoldsIntoTheCellThatStartsTheMerge()
    {
        string markdown = Convert(Table(
            Tr(Cell("start"), Cell("cont", HMergeContinue), Cell("end")),
            Row("1", "2", "3")));

        Assert.Equal("|  |  |  |\n| --- | --- | --- |\n| start<br>cont |  | end |\n| 1 | 2 | 3 |\n", markdown);
    }

    [Fact]
    public void MD_TBL_03_GridSpanOfTwoToThe31DoesNotGrowTheTableBeyondTheColumnLimit()
    {
        string markdown = Convert(Table(Tr(Cell("a", Span(2147483648)), Cell("b")), Row("c", "d")));

        string firstRow = markdown.Split('\n')[0];
        Assert.Equal(1001, firstRow.Count(static c => c == '|'));
    }

    // ---- MD-TBL-04 ----

    [Fact]
    public void MD_TBL_04_TrailingBlankRowsAreRemoved()
    {
        string markdown = Convert(Table(Row("a", "b"), Row("c", "d"), Row("", ""), Row("", "")));

        Assert.Equal("| a | b |\n| --- | --- |\n| c | d |\n", markdown);
    }

    [Fact]
    public void MD_TBL_04_InteriorBlankRowsAndColumnsStay()
    {
        string markdown = Convert(Table(Row("a", "", "c"), Row("", "", ""), Row("d", "", "f")));

        Assert.Equal("|  |  |  |\n| --- | --- | --- |\n| a |  | c |\n|  |  |  |\n| d |  | f |\n", markdown);
    }

    [Fact]
    public void MD_TBL_04_TrailingBlankColumnsAreRemoved()
    {
        string markdown = Convert(Table(Row("a", "b", "", ""), Row("c", "d", "", "")));

        Assert.Equal("| a | b |\n| --- | --- |\n| c | d |\n", markdown);
    }

    [Fact]
    public void MD_TBL_04_BlankColumnThatASpanCoversStays()
    {
        string markdown = Convert(Table(Tr(Cell("a", Span(2))), Row("b", "c")));

        Assert.Equal("|  |  |\n| --- | --- |\n| a |  |\n| b | c |\n", markdown);
    }

    [Fact]
    public void MD_DOC_04_TableWithNoContentProducesNoOutput()
    {
        Assert.Equal(string.Empty, Convert(Table(Row("", ""), Row("", ""))));
    }

    // ---- MD-TBL-05 ----

    [Fact]
    public void MD_TBL_05_ParagraphsOfACellAreJoinedWithBrAndEmptyParagraphsAreDropped()
    {
        string cell = Tc(PT("one") + "<w:p/>" + PT("  ") + PT("two"));

        string markdown = Convert(Table(Tr(cell, Cell("x"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| one<br>two | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_HeadingInACellIsBoldText()
    {
        string cell = Tc(PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title")) + PT("body"));

        string markdown = Convert(Table(Tr(cell, Cell("x"))), Styles());

        Assert.Equal("|  |  |\n| --- | --- |\n| **Title**<br>body | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_BulletItemsInACellStartWithABulletAndTakeOneLineEach()
    {
        string cell = Tc(PWith(NumberedListItem, R("first")) + PWith(NumberedListItem, R("second")));

        string markdown = Md.Convert(Table(Tr(cell, Cell("x"))), numbering: NumberingXml.BulletAndDecimal());

        Assert.Equal("|  |  |\n| --- | --- |\n| • first<br>• second | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_DecimalItemsInACellStartWithTheirNumber()
    {
        string item = NumberingXml.NumPr(2, 0);
        string cell = Tc(PWith(item, R("first")) + PWith(item, R("second")));

        string markdown = Md.Convert(Table(Tr(cell, Cell("x"))), numbering: NumberingXml.BulletAndDecimal());

        Assert.Equal("|  |  |\n| --- | --- |\n| 1. first<br>2. second | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_RomanAndCompositeItemsInACellStartWithTheirLiteralMarker()
    {
        string numbering = NumberingXml.Part(
            NumberingXml.Abstract(0, NumberingXml.Level(0, "lowerRoman", "%1)") + NumberingXml.Level(1, "decimal", "%1.%2")) + NumberingXml.Num(1, 0));
        string cell = Tc(PWith(NumberingXml.NumPr(1, 0), R("a")) + PWith(NumberingXml.NumPr(1, 1), R("b")) + PWith(NumberingXml.NumPr(1, 0), R("c")));

        string markdown = Md.Convert(Table(Tr(cell, Cell("x"))), numbering: numbering);

        Assert.Equal("|  |  |\n| --- | --- |\n| i) a<br>i.1 b<br>ii) c | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_UndefinedNumberingInstanceIsAnOrdinaryParagraph()
    {
        string markdown = Convert(Table(Tr(Tc(PWith(NumberedListItem, R("plain"))), Cell("x"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| plain | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_NestedTableIsOneLinePerNonEmptyRowWithCellsJoinedBySlash()
    {
        string inner = Table(Row("a", "b"), Row("", ""), Row("", "d"));

        string markdown = Convert(Table(Tr(Tc(PT("before") + inner), Cell("x"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| before<br>a / b<br> / d | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_NestedTableCellKeepsItsBlocksJoinedWithBr()
    {
        string inner = Table(Tr(Tc(PT("p1") + PT("p2")), Cell("c")));

        string markdown = Convert(Table(Tr(Tc(inner), Cell("x"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| p1<br>p2 / c | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_NestedTableKeepsEmptySlotsForMergedAndCoveredColumns()
    {
        string inner = Table(Tr(Cell("a", Span(2)), Cell("b")));

        string markdown = Convert(Table(Tr(Tc(inner), Cell("x"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| a /  / b | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_NestedTableInsideNestedTableIsFlattenedToo()
    {
        string deepest = Table(Row("deep"));
        string inner = Table(Tr(Tc(PT("mid") + deepest), Cell("c")));

        string markdown = Convert(Table(Tr(Tc(inner), Cell("x"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| mid<br>deep / c | x |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_TextThatLooksLikeBlockSyntaxAtTheStartOfACellIsNotEscaped()
    {
        string markdown = Convert(Table(Row("1. item", "- dash"), Row("# hash", "> quote")));

        Assert.Equal("| 1. item | - dash |\n| --- | --- |\n| # hash | > quote |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_TextThatLooksLikeInlineSyntaxInACellIsStillEscaped()
    {
        string markdown = Convert(Table(Row("a<br>b", "*x*"), Row("c", "d")));

        Assert.Equal("| a\\<br>b | \\*x* |\n| --- | --- |\n| c | d |\n", markdown);
    }

    [Fact]
    public void MD_TBL_05_EmphasisInACellKeepsItsMarkers()
    {
        string cell = Tc(P(R("bold", "<w:b/>"), R(" and "), R("italic", "<w:i/>")));

        string markdown = Convert(Table(Tr(cell, Cell("x"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| **bold** and *italic* | x |\n", markdown);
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

    [Fact]
    public void MD_TBL_08_TableWithOneRowAndOneColumnWritesItsBlocksAndNoPipeTable()
    {
        string markdown = Convert(Table(Tr(Tc(PT("first") + PT("second")))));

        Assert.Equal("first\n\nsecond\n", markdown);
    }

    [Fact]
    public void MD_TBL_08_LayoutTableUnwrapsAHeadingAndKeepsItAsAHeading()
    {
        string markdown = Convert(Table(Tr(Tc(PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title")) + PT("text")))), Styles());

        Assert.Equal("# Title\n\ntext\n", markdown);
    }

    [Fact]
    public void MD_TBL_08_TableWithTwoRowsOrTwoCellsIsADataTable()
    {
        Assert.Equal("|  |\n| --- |\n| 1 |\n| 2 |\n", Convert(Table(Row("1"), Row("2"))));
        Assert.Equal("|  |  |\n| --- | --- |\n| a | b |\n", Convert(Table(Row("a", "b"))));
    }

    [Fact]
    public void MD_TBL_08_OneCellThatSpansColumnsIsADataTable()
    {
        Assert.Equal("|  |  |\n| --- | --- |\n| a |  |\n", Convert(Table(Tr(Cell("a", Span(2))))));
    }

    [Fact]
    public void MD_TBL_08_TableWithAGridOfTwoColumnsAndOneCellIsADataTable()
    {
        Assert.Equal("|  |\n| --- |\n| a |\n", Convert(Table(2, Row("a"))));
    }

    [Fact]
    public void MD_TBL_08_OneCellWithNothingInItProducesNoOutput()
    {
        Assert.Equal("keep\n", Convert(Table(Tr(Tc("<w:p/>"))) + PT("keep")));
    }

    [Fact]
    public void MD_TBL_08_LayoutTableWritesItsParagraphsAsNormalParagraphsWithEscaping()
    {
        Assert.Equal("1\\. not a list | pipe\n", Convert(Table(Tr(Tc(PT("1. not a list | pipe"))))));
    }

    [Fact]
    public void MD_LST_10_EmptyItemInALayoutTableWritesNoMarkerAsInACell()
    {
        // The item with only white space has no marker in a cell, and a layout container keeps what its cell writes.
        string cell = Tc(PWith(NumberingXml.NumPr(1, 0), R("W")) + PWith(NumberingXml.NumPr(1, 0), R(" ")));

        Assert.Equal("- W\n", Md.Convert(Table(Tr(cell)), numbering: NumberingXml.BulletAndDecimal()));
    }

    [Fact]
    public void MD_TBL_08_LayoutTableThatHoldsATableWritesTheRowsOfTheInnerTableAsLines()
    {
        string inner = Table(Row("a", "b"), Row("c", "d"));

        string markdown = Convert(Table(Tr(Tc(PT("intro") + inner))));

        Assert.Equal("intro\n\na / b\n\nc / d\n", markdown);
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

    [Fact]
    public void MD_SPC_02_ContentControlAroundACellKeepsTheCellInItsColumn()
    {
        string markdown = Convert(Table(Tr(Sdt(string.Empty, Cell("a")), Cell("b"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| a | b |\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_ContentControlAroundRowsKeepsEveryRow()
    {
        string markdown = Convert(Table(Sdt(string.Empty, Row("a", "b") + Row("c", "d"))));

        Assert.Equal("| a | b |\n| --- | --- |\n| c | d |\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_CustomXmlAroundRowsAndCellsKeepsTheirContent()
    {
        string markdown = Convert(Table(
            "<w:customXml w:element=\"r\">" + Tr("<w:customXml w:element=\"c\">" + Cell("a") + "</w:customXml>", Cell("b")) + "</w:customXml>",
            Row("c", "d")));

        Assert.Equal("| a | b |\n| --- | --- |\n| c | d |\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_ContentControlInsideACellKeepsItsParagraphs()
    {
        string markdown = Convert(Table(Tr(Tc(Sdt(string.Empty, PT("inside"))), Cell("b"))));

        Assert.Equal("|  |  |\n| --- | --- |\n| inside | b |\n", markdown);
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
    public void MD_SPC_02_ColumnThatHoldsOnlyPlaceholderTextIsTrimmedAndReportedAsCellsThatAnydocWrites()
    {
        string placeholder = Tc(Sdt("<w:showingPlcHdr/>", PT("Click here to enter text.")));

        (string markdown, string[] sidecar) = ConvertWithDeviations(Table(Tr(Cell("a"), placeholder), Tr(Cell("c"), placeholder)));

        Assert.Equal("| a |\n| --- |\n| c |\n", markdown);
        Assert.Contains(sidecar, static line => line.Contains("\"rule\":\"MD-SPC-02\",\"kind\":\"structure\",\"feature\":\"table_cells\",\"delta\":-2", StringComparison.Ordinal));
    }

    // ---- Limits (MD-LIM-03) ----

    private static string SmallBuffer(string body, int rows = 3, int bytes = 4096) =>
        Convert(Docx(body), Options(new DocxLimits { TableBufferRows = rows, TableBufferBytes = bytes }));

    [Fact]
    public void MD_LIM_03_TableThatPassesTheRowLimitIsWrittenRowByRowWithTheSameCells()
    {
        string body = Numbered(12, 3, grid: 3);

        Assert.Equal(Convert(body), SmallBuffer(body));
    }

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

    [Fact]
    public void MD_LIM_03_RowLargerThanTheBufferIsWrittenCellBlockByCellBlockWithTheSameText()
    {
        string body = Table(2, Tr(OversizedCell(8), Cell("x")), Row("y", "z"));

        string big = Convert(body);
        string small = SmallBuffer(body, rows: 4, bytes: 512);

        Assert.Equal(big, small);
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
    public void MD_LIM_03_OversizedCellInTheMiddleOfARowKeepsTheColumnsAligned()
    {
        string body = Table(3, Tr(Cell("a"), OversizedCell(8), Cell("c")), Tr(Cell("d"), Cell("e"), Cell("f")));

        Assert.Equal(Convert(body), SmallBuffer(body, rows: 4, bytes: 512));
    }

    [Fact]
    public void MD_LIM_03_OversizedRowHandlesSpansMergesAndFills()
    {
        string first = Tr(OversizedCell(8), Cell("wide", Span(2)), Cell("e", VMergeRestart));
        string second = TrWith("<w:gridBefore w:val=\"1\"/>", Cell("b"), Cell("skip", VMergeContinue));
        string body = Table(4, first, second);

        Assert.Equal(Convert(body), SmallBuffer(body, rows: 4, bytes: 512));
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
