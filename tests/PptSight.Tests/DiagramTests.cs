using System.Globalization;
using System.Text;
using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// SmartArt diagrams written as nested lists: PS-SMA-01 to PS-SMA-06 and PS-EXC-24. Data parts are built in code.
public sealed class DiagramTests
{
    private const string DiagramNamespace = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    private const string Notice = "> **[PptSight: slide 1 could not be read completely]**";

    private static string Pt(string id, string? text, string? type = null) =>
        $"<dgm:pt modelId=\"{id}\"{(type is null ? string.Empty : $" type=\"{type}\"")}><dgm:prSet/><dgm:spPr/>"
        + (text is null ? string.Empty : $"<dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>{Pml.Xml(text)}</a:t></a:r></a:p></dgm:t>")
        + "</dgm:pt>";

    private static string Cxn(string parent, string child, long? order = 0, string? type = null) =>
        $"<dgm:cxn modelId=\"c{parent}{child}\"{(type is null ? string.Empty : $" type=\"{type}\"")} srcId=\"{parent}\" destId=\"{child}\"{(order is null ? string.Empty : $" srcOrd=\"{order.Value.ToString(CultureInfo.InvariantCulture)}\"")} destOrd=\"0\"/>";

    private static string DataModel(string points, string connections) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><dgm:dataModel xmlns:dgm="{DiagramNamespace}" xmlns:a="{Pml.DrawingNamespace}"><dgm:ptLst>{points}</dgm:ptLst><dgm:cxnLst>{connections}</dgm:cxnLst></dgm:dataModel>""";

    // The document point, a root with two children and a second root.
    private static string SimpleModel() =>
        DataModel(
            Pt("doc", null, "doc") + Pt("a", "Plan") + Pt("b", "Build") + Pt("c", "Ship") + Pt("d", "Review") + Pt("p1", null, "pres"),
            Cxn("doc", "a", 0) + Cxn("a", "b", 0) + Cxn("a", "c", 1) + Cxn("doc", "d", 1) + Cxn("a", "p1", 0, "presOf"));

    private static DeckBuilder Deck(string shapes, string? model = null, params string[] relationships) =>
        new DeckBuilder()
            .Slide(shapes)
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf([Pml.LayoutRelationship(), Pml.Rel("rId2", "diagramData", "../diagrams/data1.xml"), .. relationships]))
            .Part("ppt/diagrams/data1.xml", model ?? SimpleModel());

    private static string DiagramFrame(string cNvPr = "", string id = "rId2") =>
        Pml.Frame($"<dgm:relIds xmlns:dgm=\"{DiagramNamespace}\" r:dm=\"{id}\" r:lo=\"rId3\" r:qs=\"rId4\" r:cs=\"rId5\"/>", DiagramNamespace, cNvPr);

    private static string Convert(DeckBuilder deck, PptxLimits? limits = null) => TestSupport.Convert.ToMarkdown(deck, limits: limits);

    [Fact]
    public void PS_SMA_01_NodesAreANestedListInTheOrderOfTheConnections()
    {
        string markdown = Convert(Deck(DiagramFrame()));

        Assert.Equal("# Slide 1\n\n- Plan\n  - Build\n  - Ship\n- Review\n", markdown);
    }

    [Fact]
    public void PS_SMA_01_ChildrenFollowTheirSourceOrderAndNotThePartOrder()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + Pt("a", "A") + Pt("b", "B") + Pt("c", "C") + Pt("d", "D"),
            Cxn("doc", "a", 2) + Cxn("doc", "b", 0) + Cxn("doc", "c", 1) + Cxn("c", "d", 5));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- B\n- C\n  - D\n- A\n", markdown);
    }

    [Fact]
    public void PS_SMA_01_EqualAndMissingOrdersKeepTheOrderOfThePoints()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + Pt("a", "A") + Pt("b", "B") + Pt("c", "C"),
            Cxn("doc", "c", 0) + Cxn("doc", "a", null) + Cxn("doc", "b", 0));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- A\n- B\n- C\n", markdown);
    }

    [Fact]
    public void PS_SMA_01_AssistantNodesAreNodesAndTransitionAndPresentationPointsAreNot()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + Pt("a", "Boss") + Pt("s", "Assistant", "asst") + Pt("t", "TRANS", "parTrans") + Pt("u", "SIB", "sibTrans") + Pt("p", "PRES", "pres"),
            Cxn("doc", "a", 0) + Cxn("a", "s", 0) + Cxn("a", "t", 1) + Cxn("a", "u", 2) + Cxn("a", "p", 3));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- Boss\n  - Assistant\n", markdown);
    }

    [Fact]
    public void PS_SMA_01_OnlyParOfConnectionsMakeTheTree()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + Pt("a", "A") + Pt("b", "B"),
            Cxn("doc", "a", 0) + Cxn("doc", "b", 1) + Cxn("a", "b", 0, "presParOf") + Cxn("a", "b", 0, "presOf"));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- A\n- B\n", markdown);
    }

    [Fact]
    public void PS_SMA_01_ConnectionsBeforeThePointsBuildTheSameTree()
    {
        string model = $"""<dgm:dataModel xmlns:dgm="{DiagramNamespace}" xmlns:a="{Pml.DrawingNamespace}"><dgm:cxnLst>{Cxn("doc", "a")}{Cxn("a", "b")}</dgm:cxnLst><dgm:ptLst>{Pt("doc", null, "doc")}{Pt("a", "A")}{Pt("b", "B")}</dgm:ptLst></dgm:dataModel>""";

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- A\n  - B\n", markdown);
    }

    [Fact]
    public void PS_SMA_01_DiagramOfTheStrictNamespaceIsRead()
    {
        string strict = SimpleModel().Replace(DiagramNamespace, "http://purl.oclc.org/ooxml/drawingml/diagram", StringComparison.Ordinal);
        string frame = Pml.Frame("<dgm:relIds xmlns:dgm=\"http://purl.oclc.org/ooxml/drawingml/diagram\" r:dm=\"rId2\"/>", "http://purl.oclc.org/ooxml/drawingml/diagram");

        string markdown = Convert(Deck(frame, strict));

        Assert.Equal("# Slide 1\n\n- Plan\n  - Build\n  - Ship\n- Review\n", markdown);
    }

    [Fact]
    public void PS_SMA_02_TextOfANodeIsEscapedAndCutAt1024Bytes()
    {
        string model = DataModel(Pt("doc", null, "doc") + Pt("a", "# a_b_") + Pt("b", new string('é', 600)), Cxn("doc", "a", 0) + Cxn("doc", "b", 1));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- \\# a_b_\n- " + new string('é', 512) + "\n", markdown);
    }

    [Fact]
    public void PS_SMA_02_NodeWithoutTextIsNotWrittenAndItsChildrenStayAtItsLevel()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + Pt("a", "A") + Pt("e", null) + Pt("w", "   ") + Pt("b", "B") + Pt("c", "C"),
            Cxn("doc", "a", 0) + Cxn("a", "e", 0) + Cxn("e", "w", 0) + Cxn("w", "b", 0) + Cxn("a", "c", 1));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- A\n  - B\n  - C\n", markdown);
    }

    [Fact]
    public void PS_SMA_02_PointWithEmptyTextAndWithoutAnyNodeWritesNothingAndNoNotice()
    {
        string model = DataModel(Pt("doc", null, "doc") + Pt("a", null), Cxn("doc", "a", 0));

        string markdown = Convert(Deck(DiagramFrame("descr=\"Cycle diagram\""), model));

        Assert.Equal("# Slide 1\n\nCycle diagram\n", markdown);
    }

    [Fact]
    public void PS_SMA_02_RunsOfOneNodeAreOneItem()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + "<dgm:pt modelId=\"a\"><dgm:t><a:bodyPr/><a:p><a:r><a:t>Hello </a:t></a:r><a:r><a:t>world</a:t></a:r></a:p></dgm:t></dgm:pt>",
            Cxn("doc", "a", 0));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- Hello world\n", markdown);
    }

    [Fact]
    public void PS_SMA_02_ParagraphsOfOneNodeAreSeparatedByOneSpace()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + "<dgm:pt modelId=\"a\"><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Title</a:t></a:r></a:p><a:p><a:endParaRPr/></a:p><a:p><a:r><a:t>(detail)</a:t></a:r></a:p></dgm:t></dgm:pt>",
            Cxn("doc", "a", 0));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- Title (detail)\n", markdown);
    }

    [Theory]
    [InlineData("<a:r><a:t>Label</a:t></a:r><a:br/><a:r><a:t>5</a:t></a:r>", "Label 5")]
    [InlineData("<a:r><a:t>Label </a:t></a:r><a:br/><a:r><a:t>5</a:t></a:r>", "Label 5")]
    [InlineData("<a:r><a:t>Label</a:t></a:r><a:br/><a:r><a:t> 5</a:t></a:r>", "Label 5")]
    [InlineData("<a:r><a:t>One</a:t></a:r><a:br/><a:br/><a:r><a:t>Two</a:t></a:r>", "One Two")]
    [InlineData("<a:br/><a:r><a:t>Lead</a:t></a:r><a:br/>", "Lead")]
    public void PS_SMA_02_LineBreakInAParagraphOfOneNodeIsOneSpaceAndNeverTwo(string paragraph, string expected)
    {
        string model = DataModel(
            Pt("doc", null, "doc") + $"<dgm:pt modelId=\"a\"><dgm:t><a:bodyPr/><a:lstStyle/><a:p>{paragraph}</a:p></dgm:t></dgm:pt>",
            Cxn("doc", "a", 0));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal($"# Slide 1\n\n- {expected}\n", markdown);
    }

    [Fact]
    public void PS_SMA_03_CycleIsCutAtItsFirstNodeInThePartAndNoNodeIsWrittenTwiceOrLost()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + Pt("r", "Root") + Pt("a", "A") + Pt("b", "B") + Pt("c", "C"),
            Cxn("doc", "r", 0) + Cxn("a", "b", 0) + Cxn("b", "c", 0) + Cxn("c", "a", 0));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- Root\n- A\n  - B\n    - C\n", markdown);
    }

    [Fact]
    public void PS_SMA_03_SelfParentIsIgnoredAndTheNodeIsARoot()
    {
        string model = DataModel(Pt("doc", null, "doc") + Pt("a", "A") + Pt("b", "B"), Cxn("a", "a", 0) + Cxn("doc", "b", 0));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- B\n- A\n", markdown);
    }

    [Fact]
    public void PS_SMA_03_NodeWithAMissingParentOrNoConnectionIsARoot()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + Pt("a", "A") + Pt("b", "B") + Pt("c", "C"),
            Cxn("doc", "a", 0) + Cxn("ghost", "b", 0) + Cxn("a", "ghostchild", 0));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- A\n- B\n- C\n", markdown);
    }

    [Fact]
    public void PS_SMA_03_NodeKeepsItsFirstParentWhenAnotherConnectionNamesIt()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + Pt("a", "A") + Pt("b", "B") + Pt("c", "C"),
            Cxn("doc", "a", 0) + Cxn("doc", "b", 1) + Cxn("a", "c", 0) + Cxn("b", "c", 0));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- A\n  - C\n- B\n", markdown);
    }

    [Fact]
    public void PS_SMA_03_DuplicateModelIdsKeepEveryNodeAndTheFirstOneTakesTheConnections()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + Pt("x", "First") + Pt("x", "Second") + Pt("y", "Child"),
            Cxn("doc", "x", 0) + Cxn("x", "y", 0));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- First\n  - Child\n- Second\n", markdown);
    }

    [Fact]
    public void PS_SMA_03_ModelIdsAreCompared_NotJustTheirLength()
    {
        string model = DataModel(Pt("doc", null, "doc") + Pt("ab", "AB") + Pt("cd", "CD"), Cxn("doc", "ab", 0) + Cxn("ab", "ce", 0) + Cxn("zz", "cd", 0));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- AB\n- CD\n", markdown);
    }

    [Fact]
    public void PS_SMA_03_PointsWithoutModelIdAndHugeOrdersAreWrittenAsRoots()
    {
        string model = DataModel(
            "<dgm:pt><dgm:t><a:p><a:r><a:t>NoId</a:t></a:r></a:p></dgm:t></dgm:pt>" + Pt("a", "A") + Pt("b", "B"),
            Cxn("a", "b", 99999999999));

        string markdown = Convert(Deck(DiagramFrame(), model));

        Assert.Equal("# Slide 1\n\n- NoId\n- A\n  - B\n", markdown);
    }

    [Fact]
    public void PS_SMA_04_NodesPastTheCapAreNotWrittenAndALineCountsThem()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + Pt("a", "A") + Pt("b", "B") + Pt("c", "C") + Pt("d", "D"),
            Cxn("doc", "a", 0) + Cxn("a", "b", 0) + Cxn("a", "c", 1) + Cxn("a", "d", 2));

        string markdown = Convert(Deck(DiagramFrame(), model), new PptxLimits { MaxDiagramNodes = 2 });

        Assert.Equal("# Slide 1\n\n- A\n  - B\n\n> **[PptSight: 2 more SmartArt nodes not written]**\n", markdown);
    }

    [Fact]
    public void PS_SMA_04_DiagramAtTheCapWritesNoLine()
    {
        string markdown = Convert(Deck(DiagramFrame()), new PptxLimits { MaxDiagramNodes = 4 });

        Assert.DoesNotContain("PptSight", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SMA_04_DepthBombIsWrittenAtTheLastListLevelAndNoNodeIsLost()
    {
        var points = new StringBuilder(Pt("doc", null, "doc"));
        var connections = new StringBuilder(Cxn("doc", "n0", 0));
        for (int i = 0; i < 30; i++)
        {
            string id = "n" + i.ToString(CultureInfo.InvariantCulture);
            points.Append(Pt(id, "L" + i.ToString(CultureInfo.InvariantCulture)));
            if (i > 0)
            {
                connections.Append(Cxn("n" + (i - 1).ToString(CultureInfo.InvariantCulture), id, 0));
            }
        }

        string markdown = Convert(Deck(DiagramFrame(), DataModel(points.ToString(), connections.ToString())));

        string[] lines = markdown.TrimEnd('\n').Split('\n')[2..];
        Assert.Equal(30, lines.Length);
        Assert.Equal("- L0", lines[0]);
        Assert.All(lines[8..], line => Assert.EndsWith(" L" + (Array.IndexOf(lines, line)).ToString(CultureInfo.InvariantCulture), line, StringComparison.Ordinal));
        Assert.Equal(lines[8][..lines[8].IndexOf('-', StringComparison.Ordinal)], lines[29][..lines[29].IndexOf('-', StringComparison.Ordinal)]);
    }

    [Fact]
    public void PS_SMA_04_ManyNodesAndConnectionsStayWithinTheCapsAndTheDefaultCapIs1024()
    {
        var points = new StringBuilder(Pt("doc", null, "doc"));
        var connections = new StringBuilder();
        for (int i = 0; i < 3000; i++)
        {
            string id = "n" + i.ToString(CultureInfo.InvariantCulture);
            points.Append(Pt(id, "T" + i.ToString(CultureInfo.InvariantCulture)));
            connections.Append(Cxn("doc", id, i));
        }

        string markdown = Convert(Deck(DiagramFrame(), DataModel(points.ToString(), connections.ToString())));

        Assert.Contains("- T1023\n", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("T1024\n", markdown, StringComparison.Ordinal);
        Assert.Contains("> **[PptSight: 1976 more SmartArt nodes not written]**", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SMA_05_PartThatIsCutWritesNothingAndTheSlideHasTheNoticeAfterItsOtherContent()
    {
        string cut = SimpleModel();
        cut = cut[..cut.IndexOf("</dgm:ptLst>", StringComparison.Ordinal)];

        string markdown = Convert(Deck(Pml.TextBox("before") + DiagramFrame("descr=\"Alt\"") + Pml.TextBox("after"), cut));

        Assert.Equal("# Slide 1\n\nbefore\n\nAlt\n\nafter\n\n" + Notice + "\n", markdown);
    }

    [Fact]
    public void PS_SMA_05_PartThatIsNotXmlOrHasADoctypeWritesNothingAndTheSlideHasTheNotice()
    {
        string notXml = Convert(Deck(DiagramFrame(), "not xml at all <<<"));
        string doctype = Convert(Deck(DiagramFrame(), "<!DOCTYPE c [<!ENTITY e \"x\">]>" + SimpleModel()));

        Assert.Equal("# Slide 1\n\n" + Notice + "\n", notXml);
        Assert.Equal("# Slide 1\n\n" + Notice + "\n", doctype);
    }

    [Fact]
    public void PS_SMA_05_DiagramThatTheBudgetCannotTakeWritesNothingAndTheSlideHasTheNotice()
    {
        string markdown = Convert(Deck(DiagramFrame() + DiagramFrame()), new PptxLimits { MaxDrawingPartInflateBytes = 6 * 1024 });

        Assert.Equal(1, markdown.Split("- Plan", StringSplitOptions.None).Length - 1);
        Assert.EndsWith(Notice + "\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SMA_06_MissingRelationshipPartOrExternalTargetWritesNothingAndNoNotice()
    {
        string noRelationship = Convert(Deck(DiagramFrame(id: "rId9")));
        string noPart = Convert(Deck(DiagramFrame()).Remove("ppt/diagrams/data1.xml"));
        string wrongKind = Convert(Deck(DiagramFrame()).Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId2", "image", "../diagrams/data1.xml"))));
        string external = Convert(Deck(DiagramFrame()).Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId2", "diagramData", "https://example.com/data1.xml", external: true))));

        Assert.Equal("# Slide 1\n", noRelationship);
        Assert.Equal("# Slide 1\n", noPart);
        Assert.Equal("# Slide 1\n", wrongKind);
        Assert.Equal("# Slide 1\n", external);
    }

    [Fact]
    public void PS_SMA_06_AltTextOfTheFrameComesBeforeTheList()
    {
        string markdown = Convert(Deck(Pml.TextBox("before") + DiagramFrame("descr=\"Process diagram\"") + Pml.TextBox("after")));

        Assert.Equal("# Slide 1\n\nbefore\n\nProcess diagram\n\n- Plan\n  - Build\n  - Ship\n- Review\n\nafter\n", markdown);
    }

    [Fact]
    public void PS_SMA_06_DiagramInAGroupAndInNotesIsWrittenAndTwoFramesWriteItTwice()
    {
        DeckBuilder inGroup = Deck(Pml.Group(DiagramFrame()));
        DeckBuilder inNotes = Deck(string.Empty, null, Pml.Rel("rId90", "notesSlide", "../notesSlides/notesSlide1.xml"))
            .Notes(DiagramFrame())
            .Part("ppt/notesSlides/_rels/notesSlide1.xml.rels", Pml.RelationshipsOf(Pml.Rel("rId2", "diagramData", "../diagrams/data1.xml")));

        Assert.Equal("# Slide 1\n\n- Plan\n  - Build\n  - Ship\n- Review\n", Convert(inGroup));
        Assert.Equal("# Slide 1\n\n## Notes\n\n- Plan\n  - Build\n  - Ship\n- Review\n", Convert(inNotes));
        Assert.Equal(2, Convert(Deck(DiagramFrame() + DiagramFrame())).Split("Plan", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public void PS_EXC_24_DrawingPartPointsThatAreNoNodesAndConnectionTextAreNotRead()
    {
        string model = DataModel(
            Pt("doc", null, "doc") + Pt("a", "Plan") + Pt("t1", "TRANSITION TEXT", "parTrans") + Pt("p1", "PRESENTATION TEXT", "pres"),
            Cxn("doc", "a", 0) + Cxn("a", "p1", 0, "presOf").Replace("/>", " cxnText=\"CONNECTION TEXT\"/>", StringComparison.Ordinal));
        DeckBuilder deck = Deck(DiagramFrame(), model, Pml.Rel("rId6", "http://schemas.microsoft.com/office/2007/relationships/diagramDrawing", "../diagrams/drawing1.xml"))
            .Part("ppt/diagrams/drawing1.xml", "<dsp:drawing xmlns:dsp=\"http://schemas.microsoft.com/office/drawing/2008/diagram\" xmlns:a=\"" + Pml.DrawingNamespace + "\"><dsp:spTree><dsp:sp><dsp:txBody><a:p><a:r><a:t>DRAWING TEXT</a:t></a:r></a:p></dsp:txBody></dsp:sp></dsp:spTree></dsp:drawing>");

        Assert.Equal("# Slide 1\n\n- Plan\n", Convert(deck));
    }
}
