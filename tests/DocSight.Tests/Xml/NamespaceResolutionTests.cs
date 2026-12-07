using System.Globalization;
using System.Text;
using DocSight.Internal.Xml;
using Xunit;
using static DocSight.Tests.TestSupport.XmlEventSupport;

namespace DocSight.Tests.Xml;

public sealed class NamespaceResolutionTests
{
    private const string DrawingBody =
        "<w:p><w:r><w:drawing><wp:inline><a:graphic><a:graphicData><pic:pic/></a:graphicData></a:graphic></wp:inline></w:drawing></w:r></w:p>";

    [Theory]
    [InlineData("http://schemas.openxmlformats.org/wordprocessingml/2006/main", "W")]
    [InlineData("http://purl.oclc.org/ooxml/wordprocessingml/main", "W")]
    [InlineData("http://schemas.openxmlformats.org/officeDocument/2006/relationships", "R")]
    [InlineData("http://purl.oclc.org/ooxml/officeDocument/relationships", "R")]
    [InlineData("http://schemas.openxmlformats.org/officeDocument/2006/math", "M")]
    [InlineData("http://purl.oclc.org/ooxml/officeDocument/math", "M")]
    [InlineData("http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing", "WP")]
    [InlineData("http://purl.oclc.org/ooxml/drawingml/wordprocessingDrawing", "WP")]
    [InlineData("http://schemas.openxmlformats.org/drawingml/2006/main", "A")]
    [InlineData("http://purl.oclc.org/ooxml/drawingml/main", "A")]
    [InlineData("http://schemas.openxmlformats.org/drawingml/2006/picture", "Pic")]
    [InlineData("http://purl.oclc.org/ooxml/drawingml/picture", "Pic")]
    [InlineData("http://schemas.openxmlformats.org/drawingml/2006/chart", "Chart")]
    [InlineData("http://purl.oclc.org/ooxml/drawingml/chart", "Chart")]
    [InlineData("http://schemas.openxmlformats.org/drawingml/2006/diagram", "Dgm")]
    [InlineData("http://purl.oclc.org/ooxml/drawingml/diagram", "Dgm")]
    [InlineData("http://schemas.openxmlformats.org/markup-compatibility/2006", "MC")]
    [InlineData("urn:schemas-microsoft-com:vml", "V")]
    [InlineData("urn:schemas-microsoft-com:office:office", "O")]
    [InlineData("urn:schemas-microsoft-com:office:word", "W10")]
    [InlineData("http://schemas.microsoft.com/office/word/2010/wordprocessingShape", "Wps")]
    [InlineData("http://schemas.microsoft.com/office/word/2010/wordprocessingGroup", "Wpg")]
    [InlineData("http://schemas.microsoft.com/office/word/2010/wordml", "W14")]
    [InlineData("http://schemas.microsoft.com/office/word/2012/wordml", "Other")]
    [InlineData("http://schemas.openxmlformats.org/wordprocessingml/2006/main/", "Other")]
    [InlineData("urn:something-else", "Other")]
    [InlineData("", "Unbound")]
    public void Classifier_MapsStrictAndTransitionalUrisToOneClass(string uri, string expected) =>
        Assert.Equal(expected, NamespaceClassifier.FromUri(Encoding.UTF8.GetBytes(uri)).ToString());

    [Fact]
    public void StrictAndTransitionalDocuments_ProduceTheSameEvents()
    {
        const string TransitionalExtras =
            """ xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" """;
        const string StrictExtras =
            """ xmlns:wp="http://purl.oclc.org/ooxml/drawingml/wordprocessingDrawing" xmlns:a="http://purl.oclc.org/ooxml/drawingml/main" xmlns:pic="http://purl.oclc.org/ooxml/drawingml/picture" xmlns:r="http://purl.oclc.org/ooxml/officeDocument/relationships" """;

        string transitional = Dump(Doc(DrawingBody, TransitionalExtras));
        string strict = Dump(
            $"""<w:document xmlns:w="{StrictW}"{StrictExtras}>{DrawingBody}</w:document>""");

        Assert.Equal(transitional, strict);
        Assert.Contains("<A:graphic>", strict, StringComparison.Ordinal);
        Assert.Contains("<Pic:pic>", strict, StringComparison.Ordinal);
        Assert.Contains("<WP:inline>", strict, StringComparison.Ordinal);
    }

    [Fact]
    public void DefaultNamespace_ResolvesUnprefixedElements()
    {
        string dump = Dump($"""<document xmlns="{W}"><body><p/></body></document>""");

        Assert.Equal(
            Lines("<W:document>", "  <W:body>", "    <W:p>", "    </W:p>", "  </W:body>", "</W:document>"),
            dump);
    }

    [Fact]
    public void UndeclaringTheDefaultNamespace_LeavesUnprefixedElementsUnbound()
    {
        string dump = Dump(Doc("""<w:p xmlns=""><plain>text</plain></w:p>""", $""" xmlns="{W}" """));

        Assert.Equal(Lines("<W:document>", "  <W:p>", "  </W:p>", "</W:document>"), dump);
    }

    [Fact]
    public void PrefixRebindingOnAChild_AppliesToThatSubtreeAndEndsWithIt()
    {
        string xml = Doc(
            """<w:p><w:r><w:t>kept</w:t></w:r></w:p>"""
            + """<w:wrapper xmlns:w="urn:other"><w:p><w:r><w:t>hidden</w:t></w:r></w:p></w:wrapper>"""
            + """<w:p><w:r><w:t>after</w:t></w:r></w:p>""");

        string dump = Dump(xml, chunkSize: null, out OoxmlReader reader);

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W:p>",
                "    <W:r>",
                "      <W:t>",
                "        \"kept\"",
                "      </W:t>",
                "    </W:r>",
                "  </W:p>",
                "  <W:p>",
                "    <W:r>",
                "      <W:t>",
                "        \"after\"",
                "      </W:t>",
                "    </W:r>",
                "  </W:p>",
                "</W:document>"),
            dump);
        Assert.Equal(1, reader.PrefixRebindingCount);
        Assert.Equal(1, reader.SkippedUnknownNamespaceCount);
    }

    [Fact]
    public void PrefixRebindingToWordprocessingML_MakesTheSubtreeReadable()
    {
        string xml = Doc(
            $"""<x:skipped/><w:p xmlns:x="{W}"><x:r/></w:p>""",
            """ xmlns:x="urn:other" """);

        string dump = Dump(xml, chunkSize: null, out OoxmlReader reader);

        Assert.Equal(
            Lines("<W:document>", "  <W:p>", "    <W:r>", "    </W:r>", "  </W:p>", "</W:document>"),
            dump);
        Assert.Equal(1, reader.PrefixRebindingCount);
    }

    [Fact]
    public void PrefixesBeyondTheLookupCache_StillResolveToTheirOwnNamespace()
    {
        var declarations = new StringBuilder();
        var children = new StringBuilder();
        var expected = new List<string> { "<W:document>" };
        for (int i = 0; i < 100; i++)
        {
            declarations.Append(CultureInfo.InvariantCulture, $""" xmlns:p{i}="{(i % 2 == 0 ? W : "urn:other")}" """);
            children.Append(CultureInfo.InvariantCulture, $"<p{i}:p/>");
        }

        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < 100; i += 2)
            {
                expected.Add("  <W:p>");
                expected.Add("  </W:p>");
            }
        }

        expected.Add("</W:document>");
        string xml = $"""<p0:document{declarations}>{children}{children}</p0:document>""";

        Assert.Equal(Lines([.. expected]), Dump(xml));
    }

    [Fact]
    public void UnknownNamespaceSubtree_IsSkippedWithItsText()
    {
        string xml = Doc(
            """<w:p><f:box xmlns:f="urn:foreign"><w:r><w:t>skipped</w:t></w:r>text</f:box><w:r><w:t>kept</w:t></w:r></w:p>""");

        string dump = Dump(xml, chunkSize: null, out OoxmlReader reader);

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W:p>",
                "    <W:r>",
                "      <W:t>",
                "        \"kept\"",
                "      </W:t>",
                "    </W:r>",
                "  </W:p>",
                "</W:document>"),
            dump);
        Assert.Equal(1, reader.SkippedUnknownNamespaceCount);
    }

    [Fact]
    public void UnknownNamespaceSubtree_IsCheckedAgainstEndTagsSoAnUnclosedChildDoesNotSwallowWhatFollows()
    {
        string xml = Doc(
            """<w:p><f:box xmlns:f="urn:foreign"><f:open></f:box><w:r><w:t>kept</w:t></w:r></w:p>""");

        string dump = Dump(xml);

        Assert.Contains("\"kept\"", dump, StringComparison.Ordinal);
        Assert.DoesNotContain('!', dump);
    }

    [Fact]
    public void ElementWithAnUndeclaredPrefix_IsSkippedAsUnbound()
    {
        string dump = Dump(Doc("<w:p><zz:thing>text</zz:thing></w:p>"), chunkSize: null, out OoxmlReader reader);

        Assert.Equal(Lines("<W:document>", "  <W:p>", "  </W:p>", "</W:document>"), dump);
        Assert.Equal(1, reader.SkippedUnknownNamespaceCount);
    }

    [Fact]
    public void KnownNonWordNamespaces_ArePassedThroughWithTheirClass()
    {
        string dump = Dump(
            Doc("<w14:checkbox/><v:shape/><m:oMath/>", $""" xmlns:w14="{W14}" xmlns:v="urn:schemas-microsoft-com:vml" xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math" """));

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W14:checkbox>",
                "  </W14:checkbox>",
                "  <V:shape>",
                "  </V:shape>",
                "  <M:oMath>",
                "  </M:oMath>",
                "</W:document>"),
            dump);
    }

    [Fact]
    public void StartTagTooLargeForItsAttributes_HidesItsDeclarationsAndCountsAsDamage()
    {
        string xml = Doc($"""<w:p w:junk="{new string('a', 70_000)}" xmlns:y="{W}"><y:r/></w:p>""");

        string dump = Dump(xml, chunkSize: null, out OoxmlReader reader);

        Assert.Equal(Lines("<W:document>", "  <W:p>", "  </W:p>", "</W:document>"), dump);
        Assert.Equal(1, reader.OversizedStartTagCount);
    }

    [Fact]
    public void MoreDeclaredPrefixesThanTheScopeHolds_FailsWithLimitExceeded()
    {
        var declarations = new StringBuilder();
        for (int i = 0; i < 300; i++)
        {
            declarations.Append(CultureInfo.InvariantCulture, $""" xmlns:p{i}="urn:p{i}" """);
        }

        DocSightException ex = Assert.Throws<DocSightException>(() => Dump(Doc(string.Empty, declarations.ToString())));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
    }

    [Fact]
    public void XmlDeclarationWithAnUnsupportedEncoding_FailsWithInvalidPackage()
    {
        DocSightException ex = Assert.Throws<DocSightException>(
            () => Dump($"""<?xml version="1.0" encoding="windows-1252"?>{Doc(string.Empty)}"""));

        Assert.Equal(DocSightErrorKind.InvalidPackage, ex.Kind);
    }
}
