using System.Text;
using PptSight.Internal.Package;
using PptSight.Internal.Xml;
using Xunit;

namespace PptSight.Tests;

// The children of an element that the caller skipped are checked against their end tags like any other element.
public sealed class OoxmlReaderSkipTests
{
    private const string Root = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">";

    // Reads the part. Every start event of the element named skipName hides its children.
    private static List<string> Events(string xml, string skipName, int maxDepth = 256)
    {
        using var part = new XmlPart("ppt/slides/slide1.xml", new MemoryStream(Encoding.UTF8.GetBytes(xml)));
        var reader = new OoxmlReader(maxDepth);
        reader.Rebind(part);
        var events = new List<string>();
        while (reader.Read())
        {
            string name = Encoding.UTF8.GetString(reader.LocalName);
            switch (reader.Kind)
            {
                case OoxmlEventKind.Start:
                    events.Add($"S:{name}");
                    if (name == skipName)
                    {
                        reader.SkipChildren();
                    }

                    break;
                case OoxmlEventKind.End:
                    events.Add(reader.IsRepaired ? $"E:{name}!" : $"E:{name}");
                    break;
                case OoxmlEventKind.Text:
                    events.Add($"T:{Encoding.UTF8.GetString(reader.Text)}");
                    break;
            }
        }

        events.Add($"unclosed={reader.UnclosedAtEndCount}");
        return events;
    }

    [Fact]
    public void SkipChildren_HidesNestedAndEmptyElementsAndTheirText()
    {
        string xml = $"{Root}<p:cSld><p:a><p:b/><p:c>text<p:d></p:d></p:c></p:a></p:cSld><p:after/></p:sld>";

        Assert.Equal(["S:sld", "S:cSld", "E:cSld", "S:after", "E:after", "E:sld", "unclosed=0"], Events(xml, "cSld"));
    }

    [Fact]
    public void SkipChildren_IgnoresAnEndTagThatClosesNothing()
    {
        string xml = $"{Root}<p:cSld><p:a></p:zz></p:a></p:b></p:cSld><p:after/></p:sld>";

        Assert.Equal(["S:sld", "S:cSld", "E:cSld", "S:after", "E:after", "E:sld", "unclosed=0"], Events(xml, "cSld"));
    }

    [Fact]
    public void SkipChildren_EndTagOfASkippedElementClosesTheOpenElementsAboveIt()
    {
        string xml = $"{Root}<p:cSld><p:a><p:b><p:c></p:a><p:d/></p:cSld></p:sld>";

        Assert.Equal(["S:sld", "S:cSld", "E:cSld", "E:sld", "unclosed=0"], Events(xml, "cSld"));
    }

    [Fact]
    public void SkipChildren_EndTagOfAnOuterElementEndsTheSkippedContentAndIsReportedAsRepaired()
    {
        string xml = $"{Root}<p:cSld><p:a><p:b></p:sld>";

        Assert.Equal(["S:sld", "S:cSld", "E:cSld!", "E:sld", "unclosed=0"], Events(xml, "cSld"));
    }

    [Fact]
    public void SkipChildren_ElementsStillOpenAtTheEndOfThePartAreCounted()
    {
        string xml = $"{Root}<p:cSld><p:a><p:b>";

        Assert.Equal(["S:sld", "S:cSld", "E:cSld!", "E:sld!", "unclosed=4"], Events(xml, "cSld"));
    }

    [Fact]
    public void SkipChildren_SkippedElementsCountAgainstTheDepthLimit()
    {
        string xml = $"{Root}<p:cSld>{string.Concat(Enumerable.Repeat("<p:a>", 10))}</p:cSld></p:sld>";

        PptSightException exception = Assert.Throws<PptSightException>(() => Events(xml, "cSld", maxDepth: 8));

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void SkipChildren_EmptyElementsCountAgainstTheDepthLimitToo()
    {
        string xml = $"{Root}<p:cSld>{string.Concat(Enumerable.Repeat("<p:a>", 6))}<p:e/></p:cSld></p:sld>";

        PptSightException exception = Assert.Throws<PptSightException>(() => Events(xml, "cSld", maxDepth: 8));

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void SkipChildren_SkippedSubtreeGrowsPastTheInitialFrameArray()
    {
        string deep = string.Concat(Enumerable.Repeat("<p:a>", 100)) + string.Concat(Enumerable.Repeat("</p:a>", 100));
        string xml = $"{Root}<p:cSld>{deep}</p:cSld><p:after/></p:sld>";

        Assert.Equal(["S:sld", "S:cSld", "E:cSld", "S:after", "E:after", "E:sld", "unclosed=0"], Events(xml, "cSld"));
    }

    [Fact]
    public void SkipChildren_CommentsAndCDataInSkippedContentHideTheirMarkup()
    {
        string xml = $"{Root}<p:cSld><p:a><!-- </p:cSld> --><![CDATA[</p:cSld>]]></p:a></p:cSld><p:after/></p:sld>";

        Assert.Equal(["S:sld", "S:cSld", "E:cSld", "S:after", "E:after", "E:sld", "unclosed=0"], Events(xml, "cSld"));
    }

    [Fact]
    public void UnknownNamespaceElement_DropsItsPrefixBindingsAtItsEndTag()
    {
        // The element in an unknown namespace is skipped with its subtree. Its xmlns:a ends with it, so a:t resolves to the drawing namespace again.
        string xml = $"{Root}<z:w xmlns:z=\"urn:unknown\" xmlns:a=\"urn:other\"><z:c><z:d/></z:c></z:w><a:t>x</a:t></p:sld>";
        using var part = new XmlPart("ppt/slides/slide1.xml", new MemoryStream(Encoding.UTF8.GetBytes(xml)));
        var reader = new OoxmlReader();
        reader.Rebind(part);
        var starts = new List<string>();
        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.Start)
            {
                starts.Add($"{Encoding.UTF8.GetString(reader.LocalName)}:{reader.Namespace}");
            }
        }

        Assert.Equal(["sld:P", "t:A"], starts);
    }

    [Fact]
    public void UnknownNamespaceElement_EndTagOfAnOuterElementEndsTheSkippedContent()
    {
        string xml = $"{Root}<p:cSld><z:w xmlns:z=\"urn:unknown\"><z:c></p:cSld><p:after/></p:sld>";

        Assert.Equal(["S:sld", "S:cSld", "E:cSld", "S:after", "E:after", "E:sld", "unclosed=0"], Events(xml, "none"));
    }
}
