using PptSight.Internal.Package;
using PptSight.Internal.Slides;
using PptSight.Internal.Xml;
using PptSight.Tests.TestSupport;
using System.Text;
using Xunit;

namespace PptSight.Tests;

public sealed class ShapeTreeWalkerTests
{
    private static List<string> Walk(string shapes, ShapePolicy policy, ShapeNeeds needs = ShapeNeeds.None, int maxGroupDepth = 32, bool skipContent = true)
    {
        byte[] xml = Encoding.UTF8.GetBytes(Pml.Slide(shapes));
        using var stream = new MemoryStream(xml);
        using var part = new XmlPart("slide.xml", stream);
        var reader = new OoxmlReader();
        reader.Rebind(part);
        Assert.True(reader.Read());
        var walker = new ShapeTreeWalker(reader, policy, needs, maxGroupDepth);
        var events = new List<string>();
        while (true)
        {
            WalkEvent walkEvent = walker.Read();
            if (walkEvent == WalkEvent.End)
            {
                return events;
            }

            switch (walkEvent)
            {
                case WalkEvent.ShapeStart:
                    ShapeHeader header = walker.Header;
                    events.Add($"start {header.Kind} #{header.Ordinal}{(header.IsPlaceholder ? $" ph={header.Type}/{(header.HasIndex ? header.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-")}" : string.Empty)}");
                    if (skipContent)
                    {
                        walker.SkipContent();
                    }

                    break;
                case WalkEvent.ShapeEnd:
                    events.Add("end");
                    break;
                case WalkEvent.Skipped:
                    events.Add($"skipped {walker.SkipReason} #{walker.Header.Ordinal}");
                    break;
                case WalkEvent.Content when reader.Kind == OoxmlEventKind.Text:
                    events.Add($"text {Encoding.UTF8.GetString(reader.Text)}");
                    break;
            }
        }
    }

    [Fact]
    public void Walk_ReportsShapesInDocumentOrderWithOrdinals()
    {
        List<string> events = Walk(Pml.Title("A") + Pml.TextBox("B") + Pml.Body("C"), ShapePolicy.Markdown);

        Assert.Equal(
            ["start Shape #0 ph=Title/0", "end", "start Shape #1", "end", "start Shape #2 ph=Body/1", "end"],
            events);
    }

    [Fact]
    public void Walk_MarkdownPolicyReportsEveryDroppedShapeWithItsReason()
    {
        string shapes = Pml.Shape("type=\"dt\" idx=\"10\"", Pml.TextBody("d"))
            + Pml.Shape("type=\"ftr\" idx=\"11\"", Pml.TextBody("f"))
            + Pml.Shape("type=\"sldNum\" idx=\"12\"", Pml.TextBody("1"))
            + Pml.Shape(null, Pml.TextBody("h"), "hidden=\"1\"")
            + Pml.TextBox("kept");

        List<string> events = Walk(shapes, ShapePolicy.Markdown);

        Assert.Equal(
            ["skipped DateOrSlideNumber #0", "skipped Footer #1", "skipped DateOrSlideNumber #2", "skipped HiddenShape #3", "start Shape #4", "end"],
            events);
    }

    [Fact]
    public void Walk_TypelessPlaceholderIsDroppedByTheTypeThatTheResolverGives()
    {
        byte[] xml = Encoding.UTF8.GetBytes(Pml.Slide(Pml.Shape("idx=\"12\"", Pml.TextBody("5")) + Pml.Shape("idx=\"1\"", Pml.TextBody("kept"))));
        using var stream = new MemoryStream(xml);
        using var part = new XmlPart("slide.xml", stream);
        var reader = new OoxmlReader();
        reader.Rebind(part);
        Assert.True(reader.Read());
        var walker = new ShapeTreeWalker(reader, ShapePolicy.Markdown, ShapeNeeds.None, 32, static (in ShapeHeader header) => header.Index == 12 ? PlaceholderType.SlideNumber : PlaceholderType.Body);

        Assert.Equal(WalkEvent.Skipped, walker.Read());
        Assert.Equal(SkipReason.DateOrSlideNumber, walker.SkipReason);
        Assert.Equal(WalkEvent.ShapeStart, walker.Read());
        Assert.Equal(PlaceholderType.Body, walker.Header.Type);
    }

    [Fact]
    public void Walk_KeepAllPolicyDropsNothing()
    {
        string shapes = Pml.Shape("type=\"ftr\" idx=\"11\"", Pml.TextBody("f")) + Pml.Shape(null, Pml.TextBody("h"), "hidden=\"1\"");

        List<string> events = Walk(shapes, ShapePolicy.KeepAll);

        Assert.Equal(["start Shape #0 ph=Footer/11", "end", "start Shape #1", "end"], events);
    }

    [Fact]
    public void Walk_HiddenGroupIsDroppedWithItsChildren()
    {
        string hidden = Pml.Group(Pml.Title("inside")).Replace("name=\"Group\"", "name=\"Group\" hidden=\"1\"", StringComparison.Ordinal);

        List<string> events = Walk(hidden + Pml.TextBox("after"), ShapePolicy.Markdown);

        Assert.Equal(["skipped HiddenShape #0", "start Shape #1", "end"], events);
    }

    [Fact]
    public void Walk_GroupChildrenArriveBetweenTheStartAndTheEndOfTheGroup()
    {
        List<string> events = Walk(Pml.Group(Pml.TextBox("a"), Pml.Group(Pml.TextBox("b"))) + Pml.TextBox("c"), ShapePolicy.Markdown);

        Assert.Equal(
            ["start Group #0", "start Shape #1", "end", "start Group #2", "start Shape #3", "end", "end", "end", "start Shape #4", "end"],
            events);
    }

    [Fact]
    public void Walk_FooterInsideAGroupIsDropped()
    {
        List<string> events = Walk(Pml.Group(Pml.Shape("type=\"ftr\" idx=\"11\"", Pml.TextBody("f")), Pml.TextBox("a")), ShapePolicy.Markdown);

        Assert.Equal(["start Group #0", "skipped Footer #1", "start Shape #2", "end", "end"], events);
    }

    [Fact]
    public void Walk_GroupNestingOverTheLimitThrows()
    {
        var exception = Assert.Throws<PptSightException>(() => Walk(Pml.Group(Pml.Group(Pml.TextBox("x"))), ShapePolicy.Markdown, maxGroupDepth: 1));

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void Walk_ReadsTheContentOfAShapeWhenTheConsumerAsksForIt()
    {
        List<string> events = Walk(Pml.Title("Hello"), ShapePolicy.Markdown, skipContent: false);

        Assert.Equal(["start Shape #0 ph=Title/0", "text Hello", "end"], events);
    }

    [Fact]
    public void Walk_PlaceholderWithoutIndexHasIndexZeroAndTheSentinelHasNone()
    {
        List<string> events = Walk(Pml.Shape("", Pml.TextBody("a")) + Pml.Shape("type=\"body\" idx=\"4294967295\"", Pml.TextBody("b")), ShapePolicy.Markdown);

        Assert.Equal(["start Shape #0 ph=Obj/0", "end", "start Shape #1 ph=Body/-", "end"], events);
    }

    [Fact]
    public void Walk_TakesTheChoiceOfAlternateContentAndNeverBothBranches()
    {
        string shapes = $"""<mc:AlternateContent><mc:Choice Requires="p14">{Pml.TextBox("choice")}</mc:Choice><mc:Fallback>{Pml.TextBox("fallback")}</mc:Fallback></mc:AlternateContent>""";

        List<string> events = Walk(shapes, ShapePolicy.Markdown, skipContent: false);

        Assert.Equal(["start Shape #0", "text choice", "end"], events);
    }

    [Fact]
    public void Walk_ShapeWithoutANonVisualElementHasNoPlaceholder()
    {
        List<string> events = Walk("<p:sp><p:spPr/></p:sp><p:pic/><p:graphicFrame/><p:cxnSp/>", ShapePolicy.Markdown);

        Assert.Equal(["start Shape #0", "end", "start Picture #1", "end", "start GraphicFrame #2", "end", "start Connector #3", "end"], events);
    }

    [Fact]
    public void Walk_ElementsThatAreNotShapesAreIgnored()
    {
        List<string> events = Walk("<p:extLst><p:ext uri=\"x\"/></p:extLst>" + Pml.TextBox("a"), ShapePolicy.Markdown);

        Assert.Equal(["start Shape #0", "end"], events);
    }
}
