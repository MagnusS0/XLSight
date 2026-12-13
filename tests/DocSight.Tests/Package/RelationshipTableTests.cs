using System.Text;
using DocSight.Internal.Package;
using Xunit;

namespace DocSight.Tests.Package;

public sealed class RelationshipTableTests
{
    private const string Transitional = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Strict = "http://purl.oclc.org/ooxml/officeDocument/relationships/";

    private static RelationshipTable Read(string xml, DocxLimits? limits = null)
    {
        using var part = new XmlPart("test.rels", new MemoryStream(Encoding.UTF8.GetBytes(xml)));
        return RelationshipTable.Read(part, limits ?? DocxLimits.Default);
    }

    private static string Rels(params string[] relationships) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">{string.Concat(relationships)}</Relationships>""";

    private static string Rel(string id, string type, string target, string? mode = null) =>
        $"""<Relationship Id="{id}" Type="{type}" Target="{target}"{(mode is null ? "" : $" TargetMode=\"{mode}\"")}/>""";

    private static string Target(RelationshipTable table, string id) =>
        table.TryGet(Encoding.UTF8.GetBytes(id), out Relationship relationship)
            ? Encoding.UTF8.GetString(relationship.Target)
            : "<missing>";

    [Fact]
    public void Read_KeepsExternalTargetsWithTheirKindAndExternalFlag()
    {
        RelationshipTable table = Read(Rels(
            Rel("rId1", Transitional + "hyperlink", "https://example.com/a", "External"),
            Rel("rId2", Transitional + "image", "https://example.com/i.png", "External"),
            Rel("rId3", Transitional + "oleObject", "file:///share/x.bin", "External")));

        Assert.Equal(3, table.Count);
        Assert.False(table.IsIncomplete);
        Assert.True(table.TryGet("rId1"u8, out Relationship link));
        Assert.Equal(RelationshipKind.Hyperlink, link.Kind);
        Assert.True(link.IsExternal);
        Assert.Equal("https://example.com/a", Encoding.UTF8.GetString(link.Target));
        Assert.True(table.TryGet("rId2"u8, out Relationship image));
        Assert.Equal(RelationshipKind.Image, image.Kind);
        Assert.True(table.TryGet("rId3"u8, out Relationship other));
        Assert.Equal(RelationshipKind.Other, other.Kind);
    }

    [Fact]
    public void Read_KeepsInternalPartsThatTheConverterUses()
    {
        string[] names = ["chart", "diagramData", "footnotes", "endnotes", "styles", "numbering"];
        RelationshipTable table = Read(Rels([.. names.Select((name, i) => Rel($"r{i}", Transitional + name, $"{name}.xml"))]));

        Assert.Equal(names.Length, table.Count);
        for (int i = 0; i < names.Length; i++)
        {
            Assert.True(table.TryGet(Encoding.UTF8.GetBytes($"r{i}"), out Relationship relationship));
            Assert.False(relationship.IsExternal);
            Assert.Equal($"{names[i]}.xml", Encoding.UTF8.GetString(relationship.Target));
        }
    }

    [Fact]
    public void Read_TreatsStrictAndTransitionalTypesAlike()
    {
        RelationshipTable table = Read(Rels(Rel("a", Strict + "styles", "s.xml"), Rel("b", Transitional + "styles", "t.xml")));

        Assert.True(table.TryGet("a"u8, out Relationship strict));
        Assert.True(table.TryGet("b"u8, out Relationship transitional));
        Assert.Equal(RelationshipKind.Styles, strict.Kind);
        Assert.Equal(RelationshipKind.Styles, transitional.Kind);
    }

    [Fact]
    public void Read_DropsInternalRelationshipsThatTheConverterDoesNotUse()
    {
        RelationshipTable table = Read(Rels(
            Rel("ole", Transitional + "oleObject", "embeddings/o.bin"),
            Rel("theme", Transitional + "theme", "theme/theme1.xml"),
            Rel("settings", Transitional + "settings", "settings.xml"),
            Rel("header", Transitional + "header", "header1.xml"),
            Rel("footer", Transitional + "footer", "footer1.xml"),
            Rel("link", Transitional + "hyperlink", "#anchor"),
            Rel("fx", Transitional + "stylesWithEffects", "stylesWithEffects.xml")));

        Assert.Equal(0, table.Count);
        Assert.False(table.IsIncomplete);
    }

    [Fact]
    public void Read_KeepsInternalImageRelationshipsForThePartNameOfAnImage()
    {
        RelationshipTable table = Read(Rels(Rel("img", Transitional + "image", "media/image1.png")));

        Assert.Equal("media/image1.png", Target(table, "img"));
    }

    [Fact]
    public void Read_DecodesEntityReferencesInIdsAndTargets()
    {
        RelationshipTable table = Read(Rels(Rel("a&amp;b", Transitional + "hyperlink", "https://example.com/?x=1&amp;y=2&#x4E2D;", "External")));

        Assert.Equal("https://example.com/?x=1&y=2中", Target(table, "a&b"));
    }

    [Fact]
    public void Read_KeepsTheFirstRelationshipWhenAnIdRepeats()
    {
        RelationshipTable table = Read(Rels(
            Rel("rId1", Transitional + "hyperlink", "https://first.example", "External"),
            Rel("rId1", Transitional + "hyperlink", "https://second.example", "External")));

        Assert.Equal("https://first.example", Target(table, "rId1"));
    }

    [Fact]
    public void TryGet_ComparesIdsCaseSensitively()
    {
        RelationshipTable table = Read(Rels(Rel("rId1", Transitional + "hyperlink", "https://a.example", "External")));

        Assert.Equal("<missing>", Target(table, "RID1"));
        Assert.Equal("<missing>", Target(table, "rId10"));
        Assert.Equal("<missing>", Target(table, string.Empty));
    }

    [Fact]
    public void Read_FindsEveryRelationshipInATableLargerThanItsFirstIndexSize()
    {
        RelationshipTable table = Read(Rels([.. Enumerable.Range(0, 1000).Select(i => Rel($"rId{i}", Transitional + "hyperlink", $"https://e.example/{i}", "External"))]));

        Assert.Equal(1000, table.Count);
        for (int i = 0; i < 1000; i++)
        {
            Assert.Equal($"https://e.example/{i}", Target(table, $"rId{i}"));
        }
    }

    [Fact]
    public void Read_MatchesElementsByLocalNameAndIgnoresTheTargetModeCase()
    {
        string xml = $"""<r:Relationships xmlns:r="x"><r:Relationship Id="a" Type="{Transitional}hyperlink" Target="https://a.example" TargetMode="external"/></r:Relationships>""";

        RelationshipTable table = Read(xml);

        Assert.True(table.TryGet("a"u8, out Relationship relationship));
        Assert.True(relationship.IsExternal);
    }

    [Theory]
    [InlineData("""<Relationship Type="t/hyperlink" Target="x" TargetMode="External"/>""")]
    [InlineData("""<Relationship Id="a" Type="t/hyperlink" TargetMode="External"/>""")]
    [InlineData("""<Relationship Id="" Type="t/hyperlink" Target="x" TargetMode="External"/>""")]
    public void Read_SkipsARelationshipWithoutAnIdOrATarget(string relationship)
    {
        RelationshipTable table = Read(Rels(relationship));

        Assert.Equal(0, table.Count);
    }

    [Fact]
    public void Read_DropsRelationshipsPastTheRecordLimitAndMarksTheTableIncomplete()
    {
        var limits = new DocxLimits { MaxRelationships = 4096 };
        RelationshipTable table = Read(Rels([.. Enumerable.Range(0, 5000).Select(i => Rel($"r{i}", Transitional + "hyperlink", "https://e.example", "External"))]), limits);

        Assert.Equal(4096, table.Count);
        Assert.True(table.IsIncomplete);
        Assert.Equal("https://e.example", Target(table, "r4095"));
        Assert.Equal("<missing>", Target(table, "r4096"));
    }

    [Fact]
    public void Read_DropsRelationshipsPastTheArenaLimitAndMarksTheTableIncomplete()
    {
        // Each tag stays below the lexer's 64 KiB tag limit, so its attributes are readable.
        string longTarget = $"https://e.example/{new string('x', 30_000)}";
        string[] relationships = [.. Enumerable.Range(0, 10).Select(i => Rel($"r{i}", Transitional + "hyperlink", longTarget, "External"))];

        RelationshipTable table = Read(Rels(relationships));

        // 8 targets of about 30 KB fit in the 256 KiB arena; the ninth and every later one are dropped.
        Assert.Equal(8, table.Count);
        Assert.True(table.IsIncomplete);
        Assert.Equal(longTarget, Target(table, "r7"));
        Assert.Equal("<missing>", Target(table, "r8"));
        Assert.Equal("<missing>", Target(table, "r9"));
    }

    [Fact]
    public void Read_MarksATruncatedPartIncompleteAndKeepsWhatItRead()
    {
        string xml = Rels(Rel("a", Transitional + "hyperlink", "https://a.example", "External"))[..^16] + "<Relationship Id=\"b\"";

        RelationshipTable table = Read(xml);

        Assert.True(table.IsIncomplete);
        Assert.Equal("https://a.example", Target(table, "a"));
    }

    [Fact]
    public void TryGetFirst_ReturnsTheFirstRelationshipOfAKindInDocumentOrder()
    {
        RelationshipTable table = Read(Rels(
            Rel("x", Transitional + "officeDocument", "other.xml", "External"),
            Rel("y", Transitional + "officeDocument", "word/a.xml"),
            Rel("z", Transitional + "officeDocument", "word/b.xml")));

        Assert.True(table.TryGetFirst(RelationshipKind.OfficeDocument, internalOnly: true, out Relationship internalOne));
        Assert.Equal("word/a.xml", Encoding.UTF8.GetString(internalOne.Target));
        Assert.True(table.TryGetFirst(RelationshipKind.OfficeDocument, internalOnly: false, out Relationship any));
        Assert.Equal("other.xml", Encoding.UTF8.GetString(any.Target));
        Assert.False(table.TryGetFirst(RelationshipKind.Styles, internalOnly: false, out _));
    }

    [Fact]
    public void Empty_ContainsNothing()
    {
        Assert.Equal(0, RelationshipTable.Empty.Count);
        Assert.False(RelationshipTable.Empty.IsIncomplete);
        Assert.False(RelationshipTable.Empty.TryGet("a"u8, out _));
        Assert.True(RelationshipTable.Unreadable.IsIncomplete);
    }
}
