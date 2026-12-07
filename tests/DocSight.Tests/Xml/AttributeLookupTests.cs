using System.Text;
using DocSight.Internal.Xml;
using Xunit;
using static DocSight.Tests.TestSupport.XmlEventSupport;

namespace DocSight.Tests.Xml;

public sealed class AttributeLookupTests
{
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string StrictRelationships = "http://purl.oclc.org/ooxml/officeDocument/relationships";

    // Reads the first start element with the given local name and returns the value of the attribute, or null.
    private static string? Lookup(string xml, string element, NsClass ns, string attribute, bool wordLookup = false)
    {
        using var part = OpenPart(xml);
        var reader = new OoxmlReader(part);
        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.Start && reader.LocalName.SequenceEqual(Encoding.UTF8.GetBytes(element)))
            {
                bool found = wordLookup
                    ? reader.TryGetWordAttribute(Encoding.UTF8.GetBytes(attribute), out ReadOnlySpan<byte> raw)
                    : reader.TryGetAttribute(ns, Encoding.UTF8.GetBytes(attribute), out raw);
                return found ? Encoding.UTF8.GetString(raw) : null;
            }
        }

        throw new InvalidOperationException($"No element {element}.");
    }

    [Fact]
    public void TryGetAttribute_MatchesThePrefixThatIsBoundToTheClass()
    {
        string xml = Doc("""<w:p w:val="a"/>""");

        Assert.Equal("a", Lookup(xml, "p", NsClass.W, "val"));
    }

    [Fact]
    public void TryGetAttribute_MatchesAnyPrefixBoundToTheSameClass()
    {
        string xml = $"""<ns0:document xmlns:ns0="{W}" xmlns:x="{W}"><ns0:p x:val="b"/></ns0:document>""";

        Assert.Equal("b", Lookup(xml, "p", NsClass.W, "val"));
    }

    [Fact]
    public void TryGetAttribute_ResolvesStrictAndTransitionalRelationshipPrefixesAlike()
    {
        string transitional = Doc("""<w:hyperlink r:id="rId7"/>""", $""" xmlns:r="{Relationships}" """);
        string strict = Doc("""<w:hyperlink r:id="rId7"/>""", $""" xmlns:r="{StrictRelationships}" """);

        Assert.Equal("rId7", Lookup(transitional, "hyperlink", NsClass.R, "id"));
        Assert.Equal("rId7", Lookup(strict, "hyperlink", NsClass.R, "id"));
    }

    [Fact]
    public void TryGetAttribute_UsesAPrefixDeclaredOnTheSameElement()
    {
        string xml = Doc($"""<w:hyperlink xmlns:rel="{Relationships}" rel:id="rId9"/>""");

        Assert.Equal("rId9", Lookup(xml, "hyperlink", NsClass.R, "id"));
    }

    [Fact]
    public void TryGetAttribute_FollowsAPrefixThatIsReboundOnADescendant()
    {
        string xml = Doc($"""<w:p xmlns:q="{W}"><w:r xmlns:q="{Mc}" q:val="rebound"/></w:p>""");

        Assert.Null(Lookup(xml, "r", NsClass.W, "val"));
        Assert.Equal("rebound", Lookup(xml, "r", NsClass.MC, "val"));
    }

    [Fact]
    public void TryGetAttribute_DoesNotMatchAnotherClassWithTheSameLocalName()
    {
        string xml = Doc("""<w:p w:val="a"/>""");

        Assert.Null(Lookup(xml, "p", NsClass.R, "val"));
    }

    [Fact]
    public void TryGetAttribute_MatchesUnprefixedAttributesOnlyForTheUnboundClass()
    {
        string xml = Doc("""<w:p val="plain"/>""");

        Assert.Equal("plain", Lookup(xml, "p", NsClass.Unbound, "val"));
        Assert.Null(Lookup(xml, "p", NsClass.W, "val"));
    }

    [Fact]
    public void TryGetAttribute_DoesNotMatchAPrefixThatIsNotDeclaredAsUnbound()
    {
        string xml = Doc("""<w:p q:val="x"/>""");

        Assert.Null(Lookup(xml, "p", NsClass.Unbound, "val"));
    }

    [Fact]
    public void TryGetAttribute_FindsTheReservedXmlPrefix()
    {
        string xml = Doc("""<w:t xml:space="preserve"/>""");

        Assert.Equal("preserve", Lookup(xml, "t", NsClass.Xml, "space"));
    }

    [Fact]
    public void TryGetAttribute_ReturnsTheRawValueWithoutDecodingEntities()
    {
        string xml = Doc("""<w:p w:val="a&amp;b"/>""");

        Assert.Equal("a&amp;b", Lookup(xml, "p", NsClass.W, "val"));
    }

    [Fact]
    public void TryGetAttribute_ReturnsTheFirstOfRepeatedAttributes()
    {
        string xml = Doc("""<w:p w:val="first" w:val="second"/>""");

        Assert.Equal("first", Lookup(xml, "p", NsClass.W, "val"));
    }

    [Fact]
    public void TryGetAttribute_FindsAttributesOfAnElementInsideSelectedAlternateContent()
    {
        string xml = Doc(
            $"""<mc:AlternateContent><mc:Choice Requires="wps"><w:p w:val="choice"/></mc:Choice></mc:AlternateContent>""",
            $""" xmlns:mc="{Mc}" xmlns:wps="{Wps}" """);

        Assert.Equal("choice", Lookup(xml, "p", NsClass.W, "val"));
    }

    [Fact]
    public void TryGetWordAttribute_PrefersThePrefixedAttributeOverTheUnprefixedOne()
    {
        string xml = Doc("""<w:p val="plain" w:val="prefixed"/>""");

        Assert.Equal("prefixed", Lookup(xml, "p", NsClass.W, "val", wordLookup: true));
    }

    [Fact]
    public void TryGetWordAttribute_AcceptsAnUnprefixedAttribute()
    {
        string xml = Doc("""<w:p val="plain"/>""");

        Assert.Equal("plain", Lookup(xml, "p", NsClass.W, "val", wordLookup: true));
    }

    [Fact]
    public void TryGetAttribute_FindsNothingOnAnEndEvent()
    {
        using var part = OpenPart(Doc("""<w:p w:val="a"/>"""));
        var reader = new OoxmlReader(part);
        bool foundOnEnd = true;
        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.End && reader.LocalName.SequenceEqual("p"u8))
            {
                foundOnEnd = reader.TryGetAttribute(NsClass.W, "val"u8, out _);
            }
        }

        Assert.False(foundOnEnd);
    }

    [Fact]
    public void TryGetAttribute_ReturnsTheSameValuesForEveryReadSize()
    {
        string xml = Doc($"""<w:body><w:p w:val="v1" xmlns:q="{W}" q:other="v2"/></w:body>""");

        foreach (int size in new[] { 1, 3, 17 })
        {
            using var part = OpenPart(xml, size);
            var reader = new OoxmlReader(part);
            string? seen = null;
            while (reader.Read())
            {
                if (reader.Kind == OoxmlEventKind.Start && reader.LocalName.SequenceEqual("p"u8)
                    && reader.TryGetAttribute(NsClass.W, "other"u8, out ReadOnlySpan<byte> raw))
                {
                    seen = Encoding.UTF8.GetString(raw);
                }
            }

            Assert.Equal("v2", seen);
        }
    }

    [Fact]
    public void TryGetAttribute_AllocatesNothing()
    {
        string xml = Doc(string.Concat(Enumerable.Repeat("""<w:p w:val="a" r:id="b"/>""", 2000)), $""" xmlns:r="{Relationships}" """);

        // The first pass over a new reader can allocate once, for example when a runtime component starts lazily on this
        // thread. A lookup that allocates would do so in every pass, so the smallest of three passes is the measure.
        long allocated = long.MaxValue;
        for (int pass = 0; pass < 3 && allocated != 0; pass++)
        {
            allocated = Math.Min(allocated, MeasureLookupAllocation(xml));
        }

        Assert.Equal(0, allocated);
    }

    private static long MeasureLookupAllocation(string xml)
    {
        using var part = OpenPart(xml);
        var reader = new OoxmlReader(part);
        int found = 0;
        for (int i = 0; i < 200 && reader.Read(); i++)
        {
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.Start
                && reader.TryGetAttribute(NsClass.W, "val"u8, out _)
                && reader.TryGetAttribute(NsClass.R, "id"u8, out _)
                && reader.TryGetWordAttribute("val"u8, out _))
            {
                found++;
            }
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(found > 1000);
        return allocated;
    }
}
