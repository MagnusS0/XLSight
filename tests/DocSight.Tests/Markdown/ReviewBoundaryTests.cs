using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NumberingXml;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

public sealed class ReviewBoundaryTests
{
    [Theory]
    [InlineData(" ", "")]
    [InlineData("hidden", "<w:vanish/>")]
    public void InvisiblePrefixDoesNotNumberAnchorBeforeBox(string text, string properties)
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string box = StoryHarness.Box(PWith(NumPr(1, 0), R("inside")));
        string body = PWith(NumPr(1, 0), R(text, properties), box, R("tail"));

        Assert.Equal("1. inside\n\n2) tail\n", Md.Convert(body, numbering: numbering));
    }

    [Fact]
    public void HiddenFractionDoesNotExposeLinkTarget()
    {
        const string hidden = "<m:r><w:rPr><w:vanish/></w:rPr><m:t>x</m:t></m:r>";
        string equation = $"<m:oMath><m:f><m:num>{hidden}</m:num><m:den>{hidden}</m:den></m:f></m:oMath>";

        Assert.Equal("", ConvertWithLinks(P(Link("rId1", equation)), "https://example.org"));
    }

    [Fact]
    public void DeletedEquationDoesNotExposeLinkTarget()
    {
        string equation = "<m:oMath><w:del w:id=\"1\"><m:r><m:t>x</m:t></m:r></w:del></m:oMath>";

        Assert.Equal("", ConvertWithLinks(P(Link("rId1", equation)), "https://example.org"));
    }

    [Fact]
    public void PartlyHiddenEquationKeepsLink()
    {
        string equation = "<m:oMath><m:r><w:rPr><w:vanish/></w:rPr><m:t>x</m:t></m:r><m:r><m:t>y</m:t></m:r></m:oMath>";

        Assert.Equal("[$y$](https://example.org)\n", ConvertWithLinks(P(Link("rId1", equation)), "https://example.org"));
    }

    // A mixed equation is shown content, so the link around it behaves as it does around a visible equation.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PartlyHiddenEquationInLinkMatchesVisibleEquation(bool display)
    {
        const string hidden = "<m:r><w:rPr><w:vanish/></w:rPr><m:t>x</m:t></m:r>";
        const string visible = "<m:r><m:t>y</m:t></m:r>";
        string Body(string runs) => display
            ? P(Link("rId1", $"<m:oMathPara><m:oMath>{runs}</m:oMath></m:oMathPara>"))
            : P(Link("rId1", $"<m:oMath>{runs}</m:oMath>"));

        string expected = ConvertWithLinks(Body(visible), "https://example.org");

        Assert.Equal(expected, ConvertWithLinks(Body(hidden + visible), "https://example.org"));
    }

    [Fact]
    public void CharacterReferenceInRelationshipIdResolvesToSameLink()
    {
        const string url = "https://example.org";
        string body = P("<w:hyperlink r:id=\"rId&#49;\">", R("Label"), "</w:hyperlink>");

        Assert.Equal("[Label](https://example.org)\n", ConvertWithLinks(body, url));
    }

    [Theory]
    [InlineData("r:embed")]
    [InlineData("r:link")]
    public void CharacterReferenceInImageRelationshipIdResolvesToSameImage(string attribute)
    {
        byte[] docx = Docx(P(ImageXml.PicRun("alt", $"{attribute}=\"rIdL&#105;nk\"")), relationships: ImageXml.StandardRels());

        Assert.Equal("![alt](https://example.com/pic.png)\n", Md.Convert(docx));
    }

    [Fact]
    public void CharacterReferenceInVmlImageRelationshipIdResolvesToSameImage()
    {
        byte[] docx = Docx(P(ImageXml.VmlRun("rIdL&#105;nk")), relationships: ImageXml.StandardRels());

        Assert.Equal("![](https://example.com/pic.png)\n", Md.Convert(docx));
    }

    [Fact]
    public void CharacterReferenceInChartRelationshipIdResolvesToSameChart()
    {
        string chart = ChartXml.Part(ChartXml.Title("Only"), "");

        Assert.Equal("**Only**\n", Md.Convert(ChartXml.Doc(P(ChartXml.Run("rId&#67;")), chart)));
    }

    [Fact]
    public void NestedCodeSpanKeepsItsOpeningDelimiter()
    {
        string nested = Table(Tr(Tc(CodeTests.C("a `` b")), Cell("next")));
        string body = Table(Tr(Tc(nested + "<w:p/>")));

        Assert.Equal("```a `` b``` / next\n", Md.Convert(body, styles: CodeTests.s_styles));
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

    [Fact]
    public void HiddenLinkBeforeBoxDoesNotNumberAnchor()
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string box = StoryHarness.Box(PWith(NumPr(1, 0), R("inside")));
        string body = PWith(NumPr(1, 0), Link("rId1", R("hidden", "<w:vanish/>")), box, R("tail"));
        byte[] docx = Docx(body, relationships: HyperlinkRelationships(("rId1", "https://example.org")), numbering: numbering);

        Assert.Equal("1. inside\n\n2) tail\n", Md.Convert(docx));
    }

    [Fact]
    public void EmptyLinkBeforeBoxNumbersAnchorFirst()
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string box = StoryHarness.Box(PWith(NumPr(1, 0), R("inside")));
        string body = PWith(NumPr(1, 0), Link("rId1"), box, R("tail"));
        byte[] docx = Docx(body, relationships: HyperlinkRelationships(("rId1", "https://example.org")), numbering: numbering);

        Assert.Equal("1. [https://example.org](https://example.org)\n\n2) inside\n\ntail\n", Md.Convert(docx));
    }

    [Fact]
    public void BreakBeforeBoxDoesNotNumberAnchor()
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string box = StoryHarness.Box(PWith(NumPr(1, 0), R("inside")));
        string body = PWith(NumPr(1, 0), "<w:r><w:br/></w:r>", box, R("tail"));

        Assert.Equal("1. inside\n\n2) tail\n", Md.Convert(body, numbering: numbering));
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

    private static readonly DocxLimits s_smallParagraphBuffer = new() { ParagraphBufferBytes = 1024, ParagraphBufferItems = 64 };

    private static string LeadingFiller(bool breaks) =>
        breaks ? string.Concat(Enumerable.Repeat("<w:r><w:br/></w:r>", 200)) : R(new string(' ', 3000));

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void NumberedParagraphThatOverflowsBeforeItsTextIsOneItem(bool code, bool breaks)
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string body = PWith((code ? CodeTests.UseCode : "") + NumPr(1, 0), LeadingFiller(breaks), R("x"));
        byte[] docx = Docx(body, styles: CodeTests.s_styles, numbering: numbering);

        Assert.Equal("1. x\n", ConvertStrict(docx, s_smallParagraphBuffer));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OverflowBeforeTextDoesNotNumberAnchorBeforeBox(bool breaks)
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string box = StoryHarness.Box(PWith(NumPr(1, 0), R("inside")));
        string body = PWith(NumPr(1, 0), LeadingFiller(breaks), box, R("tail"));
        byte[] docx = Docx(body, numbering: numbering);

        Assert.Equal("1. inside\n\n2) tail\n", ConvertStrict(docx, s_smallParagraphBuffer));
    }

    // The held text of a paragraph with a deleted mark is shown content of the numbered paragraph that it joins, so the first piece is the item.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void NumberedParagraphThatJoinsHeldTextAndOverflowsKeepsItsMarker(bool code, bool breaks)
    {
        const string deletedMark = "<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>";
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string body = PWith(deletedMark, R("held")) + PWith((code ? CodeTests.UseCode : "") + NumPr(1, 0), LeadingFiller(breaks), R("x"));
        byte[] docx = Docx(body, styles: CodeTests.s_styles, numbering: numbering);

        Assert.StartsWith("1. held", ConvertStrict(docx, s_smallParagraphBuffer), StringComparison.Ordinal);
    }
}
