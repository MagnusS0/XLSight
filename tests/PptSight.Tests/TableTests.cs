using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// Tables: PS-TBL-*, and the table limits of PS-LIM-01.
public sealed class TableTests
{
    private static string Convert(DeckBuilder deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null) =>
        TestSupport.Convert.ToMarkdown(deck, options, limits);

    private static string OneSlide(string shapes, PptxLimits? limits = null) => Convert(new DeckBuilder().Slide(shapes), limits: limits);

    [Fact]
    public void PS_TBL_01_TableIsWrittenAsAPipeTableInTheOrderOfTheShapes()
    {
        string markdown = OneSlide(
            Pml.TextBox("before")
            + Pml.Table("firstRow=\"1\"", 2, Pml.Tr(Pml.Tc("Name"), Pml.Tc("Qty")), Pml.Tr(Pml.Tc("Bolt"), Pml.Tc("4")))
            + Pml.TextBox("after"));

        Assert.Equal("# Slide 1\n\nbefore\n\n| Name | Qty |\n| --- | --- |\n| Bolt | 4 |\n\nafter\n", markdown);
    }

    [Fact]
    public void PS_TBL_01_TableWithOneCellIsATableAndNotALayoutContainer()
    {
        string markdown = OneSlide(Pml.Table(string.Empty, 1, Pml.Tr(Pml.Tc("only"))));

        Assert.Equal("# Slide 1\n\n|  |\n| --- |\n| only |\n", markdown);
    }

    [Fact]
    public void PS_TBL_01_TableInAGroupAndInAPlaceholderFrameIsWrittenInPlace()
    {
        string frame = Pml.Table("firstRow=\"1\"", 1, Pml.Tr(Pml.Tc("H")), Pml.Tr(Pml.Tc("v")));
        string inPlaceholder = frame.Replace("<p:nvPr/>", "<p:nvPr><p:ph type=\"tbl\" idx=\"13\"/></p:nvPr>", StringComparison.Ordinal);

        string markdown = OneSlide(Pml.Group(Pml.TextBox("in group"), inPlaceholder));

        Assert.Equal("# Slide 1\n\nin group\n\n| H |\n| --- |\n| v |\n", markdown);
    }

    [Fact]
    public void PS_TBL_02_FirstRowFlagMakesTheFirstRowTheHeader()
    {
        // Two columns of numbers: without the flag the first row is data, as its labels are numbers too.
        string rows = Pml.Tr(Pml.Tc("1"), Pml.Tc("2")) + Pml.Tr(Pml.Tc("3"), Pml.Tc("4"));

        string flagged = OneSlide(Pml.Table("firstRow=\"1\"", 2, rows));
        string plain = OneSlide(Pml.Table("firstRow=\"0\"", 2, rows));

        Assert.Equal("# Slide 1\n\n| 1 | 2 |\n| --- | --- |\n| 3 | 4 |\n", flagged);
        Assert.Equal("# Slide 1\n\n|  |  |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n", plain);
    }

    [Fact]
    public void PS_TBL_02_FirstRowWithoutTheFlagIsPromotedWhenItsColumnsAreTyped()
    {
        string markdown = OneSlide(Pml.Table(string.Empty, 2, Pml.Tr(Pml.Tc("Item"), Pml.Tc("Price")), Pml.Tr(Pml.Tc("Bolt"), Pml.Tc("4.50")), Pml.Tr(Pml.Tc("Nut"), Pml.Tc("1.25"))));

        Assert.Equal("# Slide 1\n\n| Item | Price |\n| --- | --- |\n| Bolt | 4.50 |\n| Nut | 1.25 |\n", markdown);
    }

    [Fact]
    public void PS_TBL_03_HorizontalMergeWritesTheTextInTheFirstCellAndLeavesTheCoveredCellEmpty()
    {
        string markdown = OneSlide(Pml.Table(
            "firstRow=\"1\"",
            3,
            Pml.Tr(Pml.Tc("Wide", "gridSpan=\"2\""), Pml.Tc("hidden text", "hMerge=\"1\""), Pml.Tc("End")),
            Pml.Tr(Pml.Tc("a"), Pml.Tc("b"), Pml.Tc("c"))));

        Assert.Equal("# Slide 1\n\n| Wide |  | End |\n| --- | --- | --- |\n| a | b | c |\n", markdown);
    }

    [Fact]
    public void PS_TBL_03_VerticalMergeWritesTheTextInTheFirstCellAndLeavesTheCoveredCellEmpty()
    {
        string markdown = OneSlide(Pml.Table(
            "firstRow=\"1\"",
            2,
            Pml.Tr(Pml.Tc("H1"), Pml.Tc("H2")),
            Pml.Tr(Pml.Tc("Tall", "rowSpan=\"2\""), Pml.Tc("x")),
            Pml.Tr(Pml.Tc("dropped", "vMerge=\"1\""), Pml.Tc("y"))));

        Assert.Equal("# Slide 1\n\n| H1 | H2 |\n| --- | --- |\n| Tall | x |\n|  | y |\n", markdown);
    }

    [Fact]
    public void PS_TBL_03_GridSpanAndRowSpanTogetherCoverABlock()
    {
        string markdown = OneSlide(Pml.Table(
            "firstRow=\"1\"",
            3,
            Pml.Tr(Pml.Tc("H1"), Pml.Tc("H2"), Pml.Tc("H3")),
            Pml.Tr(Pml.Tc("Block", "gridSpan=\"2\" rowSpan=\"2\""), Pml.Tc(string.Empty, "hMerge=\"1\""), Pml.Tc("r1")),
            Pml.Tr(Pml.Tc(string.Empty, "rowSpan=\"2\" vMerge=\"1\""), Pml.Tc(string.Empty, "hMerge=\"1\" vMerge=\"1\""), Pml.Tc("r2"))));

        Assert.Equal("# Slide 1\n\n| H1 | H2 | H3 |\n| --- | --- | --- |\n| Block |  | r1 |\n|  |  | r2 |\n", markdown);
    }

    [Fact]
    public void PS_TBL_04_ParagraphsOfACellAreJoinedWithLineBreaksAndListItemsKeepTheirMarker()
    {
        string cell = Pml.TcOf(
            string.Empty,
            Pml.P(Pml.R("first")),
            Pml.P(Pml.R("second"), Pml.Br(), Pml.R("third")),
            Pml.Para("item one", Pml.BulletChar),
            Pml.Para("item two", Pml.AutoNum()),
            Pml.P(Pml.Run("site", children: Pml.HlinkClick("rId2"))));
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Table("firstRow=\"1\"", 2, Pml.Tr(Pml.Tc("H1"), Pml.Tc("H2")), Pml.Tr(cell, Pml.Tc("x"))))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.ExternalRelationship("rId2", "https://example.com/")));

        Assert.Equal(
            "# Slide 1\n\n| H1 | H2 |\n| --- | --- |\n| first<br>second<br>third<br>• item one<br>1. item two<br>[site](https://example.com/) | x |\n",
            Convert(deck));
    }

    [Fact]
    public void PS_TBL_04_PipesAndMarkdownSpecialCharactersInCellsAreEscaped()
    {
        string markdown = OneSlide(Pml.Table(
            "firstRow=\"1\"",
            2,
            Pml.Tr(Pml.Tc("a|b"), Pml.Tc("# [x]")),
            Pml.Tr(Pml.Tc("*not* _em_"), Pml.Tc("`code` <b>"))));

        Assert.Equal("# Slide 1\n\n| a\\|b | # \\[x] |\n| --- | --- |\n| \\*not* \\_em_ | \\`code\\` \\<b> |\n", markdown);
    }

    [Fact]
    public void PS_TBL_04_EmphasisInACellIsWritten()
    {
        string cell = Pml.TcOf(string.Empty, Pml.P(Pml.Run("bold", "b=\"1\""), Pml.R(" plain")));

        string markdown = OneSlide(Pml.Table(string.Empty, 1, Pml.Tr(Pml.Tc("H")), Pml.Tr(cell)));

        Assert.Contains("| **bold** plain |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_TBL_05_TrailingBlankRowsAndColumnsAreRemovedAndABlankTableWritesNothing()
    {
        string trimmed = OneSlide(Pml.Table(
            "firstRow=\"1\"",
            3,
            Pml.Tr(Pml.Tc("H1"), Pml.Tc("H2"), Pml.Tc(string.Empty)),
            Pml.Tr(Pml.Tc("a"), Pml.Tc("b"), Pml.Tc(string.Empty)),
            Pml.Tr(Pml.Tc(string.Empty), Pml.Tc(string.Empty), Pml.Tc(string.Empty))));
        string blank = OneSlide(Pml.Table(string.Empty, 2, Pml.Tr(Pml.Tc(string.Empty), Pml.Tc(" ")), Pml.Tr(Pml.Tc(string.Empty), Pml.Tc(string.Empty))));

        Assert.Equal("# Slide 1\n\n| H1 | H2 |\n| --- | --- |\n| a | b |\n", trimmed);
        Assert.Equal("# Slide 1\n", blank);
    }

    [Fact]
    public void PS_TBL_01_HiddenTableIsDropped()
    {
        string frame = Pml.Frame(
            "<a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"1\"/></a:tblGrid><a:tr h=\"1\">" + Pml.Tc("secret") + "</a:tr></a:tbl>",
            cNvPr: "hidden=\"1\"");

        Assert.Equal("# Slide 1\n\nkept\n", OneSlide(frame + Pml.TextBox("kept")));
    }

    [Fact]
    public void PS_TBL_01_TableAtTheStartOfASlideDoesNotContinueAListOfTheShapeBefore()
    {
        string list = Pml.Shape(null, Pml.BodyOf(string.Empty, Pml.Para("item", Pml.BulletChar)));
        string markdown = OneSlide(list + Pml.Table("firstRow=\"1\"", 1, Pml.Tr(Pml.Tc("H")), Pml.Tr(Pml.Tc("v"))) + list);

        Assert.Equal("# Slide 1\n\n- item\n\n| H |\n| --- |\n| v |\n\n- item\n", markdown);
    }

    [Fact]
    public void PS_LIM_01_TableWithMoreRowsThanTheLimitFailsTheConversion()
    {
        string rows = string.Concat(Enumerable.Range(0, 5).Select(static i => Pml.Tr(Pml.Tc("r" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)))));
        byte[] deck = new DeckBuilder().Slide(Pml.Table(string.Empty, 1, rows)).ToBytes();

        PptSightException exception = TestSupport.Convert.Fails(deck, limits: new PptxLimits { MaxTableRows = 4 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
        Assert.Contains("rows", exception.Message, StringComparison.Ordinal);
        Assert.Equal(5, TestSupport.Convert.ToMarkdown(deck, limits: new PptxLimits { MaxTableRows = 5 }).Split('\n').Count(static line => line.StartsWith("| r", StringComparison.Ordinal)));
    }

    [Fact]
    public void PS_LIM_01_TableWithMoreCellsThanTheLimitFailsTheConversionAndCoveredCellsCount()
    {
        string row = Pml.Tr(Pml.Tc("a"), Pml.Tc("b", "hMerge=\"1\""), Pml.Tc("c"));
        byte[] deck = new DeckBuilder().Slide(Pml.Table(string.Empty, 3, row + row)).ToBytes();

        PptSightException exception = TestSupport.Convert.Fails(deck, limits: new PptxLimits { MaxTableCells = 5 });

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
        Assert.Contains("cells", exception.Message, StringComparison.Ordinal);
        Assert.NotEmpty(TestSupport.Convert.ToMarkdown(deck, limits: new PptxLimits { MaxTableCells = 6 }));
    }

    [Fact]
    public void PS_LIM_01_LimitOfTablesIsPerTableAndNotPerSlide()
    {
        string table = Pml.Table(string.Empty, 1, Pml.Tr(Pml.Tc("a")), Pml.Tr(Pml.Tc("b")));
        byte[] deck = new DeckBuilder().Slide(table + table + table).ToBytes();

        Assert.NotEmpty(TestSupport.Convert.ToMarkdown(deck, limits: new PptxLimits { MaxTableRows = 2, MaxTableCells = 2 }));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(257)]
    public void PS_TBL_01_ReadSizeAndTableBufferSizeDoNotChangeTheOutput(int readSize)
    {
        DeckBuilder deck = RichTableDeck();

        string reference = Convert(deck);
        string actual = Convert(deck, limits: new PptxLimits { LexerReadSize = readSize });
        string streamed = Convert(deck, limits: new PptxLimits { LexerReadSize = readSize, TableBufferRows = 2, TableBufferBytes = 256 });

        Assert.Equal(reference, actual);
        Assert.Equal(reference, streamed);
        Assert.Contains("| Wide |", reference, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SLD_05_RangeOfOneSlideIsTheSliceOfTheFullOutputForTablesAndPictures()
    {
        DeckBuilder deck = RichTableDeck();
        string full = Convert(deck);
        string[] slides = full.Split("\n\n# Slide ", StringSplitOptions.None);
        Assert.Equal(2, slides.Length);

        for (int number = 1; number <= 2; number++)
        {
            string expected = (number == 1 ? slides[0] : "# Slide " + slides[number - 1]).TrimEnd('\n') + "\n";

            Assert.Equal(expected, Convert(deck, new PptxMarkdownOptions { Slides = new SlideRange(number, number) }));
        }
    }

    [Fact]
    public void PS_TRN_01_EveryLimitThroughATableEndsAtAUnitWithTheNotice()
    {
        DeckBuilder deck = RichTableDeck();
        string full = Convert(deck);
        int cuts = 0;

        for (int limit = 0; limit < full.Length; limit++)
        {
            using var document = PptxDocument.Open(deck.ToStream());
            using var output = new MemoryStream();
            PptxMarkdownResult result = document.ConvertToMarkdown(output, new PptxMarkdownOptions { MaxOutputBytes = limit });
            string markdown = System.Text.Encoding.UTF8.GetString(output.ToArray());

            Assert.True(markdown.Length <= limit, $"limit {limit}");
            Assert.True(result.IsTruncated, $"limit {limit}");
            if (markdown.Length > 0)
            {
                cuts++;
                Assert.EndsWith("]**\n", markdown, StringComparison.Ordinal);
                Assert.DoesNotContain("\n\n\n", markdown, StringComparison.Ordinal);
            }
        }

        Assert.True(cuts > 100);
    }

    [Fact]
    public void PS_ERR_01_SlideThatEndsInsideATableFailsWithATypedErrorAndKeepsTheRowsThatWereComplete()
    {
        string slide = Pml.Slide(Pml.Title("T") + Pml.TextBox("before") + Pml.Table("firstRow=\"1\"", 2, Pml.Tr(Pml.Tc("a"), Pml.Tc("b")), Pml.Tr(Pml.Tc("c"), Pml.Tc("d"))));
        slide = slide[..(slide.IndexOf("<a:tr h=\"100\"><a:tc ><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>c", StringComparison.Ordinal) + 40)];
        byte[] bytes = new DeckBuilder().Slide(Pml.Title("T")).Part("ppt/slides/slide1.xml", slide).ToBytes();

        foreach (int readSize in new[] { 1, 64, 4096 })
        {
            using var document = PptxDocument.Open(new MemoryStream(bytes), new PptxLimits { LexerReadSize = readSize });
            using var output = new MemoryStream();
            PptSightException exception = Assert.Throws<PptSightException>(() => document.ConvertToMarkdown(output));

            Assert.Equal(PptSightErrorKind.InvalidPackage, exception.Kind);
            Assert.Equal("# Slide 1: T\n\nbefore\n\n| a | b |\n| --- | --- |\n", System.Text.Encoding.UTF8.GetString(output.ToArray()));
        }
    }

    private static DeckBuilder RichTableDeck()
    {
        string cell = Pml.TcOf(string.Empty, Pml.P(Pml.R("one"), Pml.Br(), Pml.R("two")), Pml.Para("item", Pml.BulletChar));
        string rows = Pml.Tr(Pml.Tc("Wide", "gridSpan=\"2\""), Pml.Tc(string.Empty, "hMerge=\"1\""), Pml.Tc("End"))
            + Pml.Tr(cell, Pml.Tc("b|c"), Pml.Tc("long " + new string('x', 200)))
            + string.Concat(Enumerable.Range(0, 6).Select(static i => Pml.Tr(Pml.Tc("r" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)), Pml.Tc("v"), Pml.Tc("w"))));
        return new DeckBuilder()
            .Slide(Pml.Title("Data") + Pml.Table("firstRow=\"1\"", 3, rows))
            .Slide(Pml.Table("firstRow=\"1\"", 2, Pml.Tr(Pml.Tc("A"), Pml.Tc("B")), Pml.Tr(Pml.Tc("1"), Pml.Tc("2"))) + Pml.TextBox("tail"));
    }
}
