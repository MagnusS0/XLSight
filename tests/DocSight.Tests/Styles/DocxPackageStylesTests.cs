using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.StyleXml;

namespace DocSight.Tests.Styles;

public sealed class DocxPackageStylesTests
{
    private const string TransitionalStyles = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles";
    private const string StrictStyles = "http://purl.oclc.org/ooxml/officeDocument/relationships/styles";

    private static string MainRelationships(string type, string target) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{type}" Target="{target}"/></Relationships>""";

    private static StyleTable ReadFrom(DocxBuilder builder, DocxLimits? limits = null)
    {
        using var package = DocxPackage.Open(builder.ToStream(), limits);
        return package.ReadStyles(package.ReadMainRelationships());
    }

    private static readonly string s_oneHeading = StylesPart(Style("Kop", name: "heading 1"));

    [Theory]
    [InlineData("styles.xml", "word/styles.xml")]
    [InlineData("/word/styles.xml", "word/styles.xml")]
    [InlineData("custom/s.xml", "word/custom/s.xml")]
    public void ReadStyles_FindsThePartThroughTheStylesRelationship(string target, string partName)
    {
        DocxBuilder builder = DocxBuilder.Standard()
            .Add("word/_rels/document.xml.rels", MainRelationships(TransitionalStyles, target))
            .Add(partName, s_oneHeading);

        StyleTable table = ReadFrom(builder);

        Assert.Equal(1, table[table.Find("Kop")].HeadingLevel);
    }

    [Fact]
    public void ReadStyles_FindsThePartThroughAStrictRelationshipType()
    {
        DocxBuilder builder = DocxBuilder.Standard()
            .Add("word/_rels/document.xml.rels", MainRelationships(StrictStyles, "styles.xml"))
            .Add("word/styles.xml", StylesPart(Style("Kop", name: "heading 1"), DocxBuilder.StrictWordNamespace));

        StyleTable table = ReadFrom(builder);

        Assert.Equal(1, table[table.Find("Kop")].HeadingLevel);
    }

    [Fact]
    public void ReadStyles_FollowsTheRelationshipTargetAndNotTheConventionalName()
    {
        DocxBuilder builder = DocxBuilder.Standard()
            .Add("word/_rels/document.xml.rels", MainRelationships(TransitionalStyles, "other.xml"))
            .Add("word/other.xml", StylesPart(Style("FromRelationship")))
            .Add("word/styles.xml", StylesPart(Style("FromConvention")));

        StyleTable table = ReadFrom(builder);

        Assert.True(table.Find("FromRelationship") >= 0);
        Assert.Equal(-1, table.Find("FromConvention"));
    }

    [Fact]
    public void ReadStyles_FallsBackToTheConventionalNameWhenThereIsNoRelationship()
    {
        StyleTable table = ReadFrom(DocxBuilder.Standard().Add("word/styles.xml", s_oneHeading));

        Assert.Equal(1, table[table.Find("Kop")].HeadingLevel);
    }

    [Fact]
    public void ReadStyles_FallsBackToTheConventionalNameWhenTheTargetIsMissing()
    {
        DocxBuilder builder = DocxBuilder.Standard()
            .Add("word/_rels/document.xml.rels", MainRelationships(TransitionalStyles, "gone.xml"))
            .Add("word/styles.xml", s_oneHeading);

        Assert.Equal(1, ReadFrom(builder).Count);
    }

    [Fact]
    public void ReadStyles_ReturnsAnEmptyCompleteTableWhenThePackageHasNoStylesPart()
    {
        StyleTable table = ReadFrom(DocxBuilder.Standard());

        Assert.Same(StyleTable.Empty, table);
        Assert.False(table.IsIncomplete);
    }

    [Fact]
    public void ReadStyles_ReturnsAnEmptyIncompleteTableForAnUnreadableStylesPart()
    {
        DocxBuilder builder = DocxBuilder.Standard()
            .Add("word/styles.xml", s_oneHeading.Replace("UTF-8", "ISO-8859-1", StringComparison.Ordinal));

        StyleTable table = ReadFrom(builder);

        Assert.Equal(0, table.Count);
        Assert.True(table.IsIncomplete);
    }

    [Fact]
    public void ReadStyles_ConvertsTheDocumentWhenTheStylesPartHasOnlyGarbage()
    {
        StyleTable table = ReadFrom(DocxBuilder.Standard().Add("word/styles.xml", "this is not xml"));

        Assert.Equal(0, table.Count);
    }

    [Fact]
    public void ReadStyles_PropagatesAPartSizeLimit()
    {
        DocxBuilder builder = DocxBuilder.Standard().Add("word/styles.xml", s_oneHeading);

        DocSightException ex = Assert.Throws<DocSightException>(() => ReadFrom(builder, new DocxLimits { MaxAuxiliaryPartBytes = 20 }));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
    }

    [Fact]
    public void ReadStyles_UsesTheTableLimitsOfThePackage()
    {
        string many = StylesPart(string.Concat(Enumerable.Range(0, 10).Select(i => Style($"S{i}"))));

        StyleTable table = ReadFrom(DocxBuilder.Standard().Add("word/styles.xml", many), new DocxLimits { MaxStyles = 3 });

        Assert.Equal(3, table.Count);
        Assert.True(table.IsIncomplete);
    }

    [Fact]
    public void ReadStyles_ReadsAMainPartThatIsNotInTheWordFolder()
    {
        byte[] bytes = new DocxBuilder()
            .Add("_rels/.rels", DocxBuilder.PackageRelationshipsXml(target: "doc/main.xml"))
            .Add("doc/main.xml", DocxBuilder.DocumentXml())
            .Add("doc/_rels/main.xml.rels", MainRelationships(TransitionalStyles, "st/styles.xml"))
            .Add("doc/st/styles.xml", s_oneHeading)
            .ToBytes();

        using var package = DocxPackage.Open(new MemoryStream(bytes));
        StyleTable table = package.ReadStyles(package.ReadMainRelationships());

        Assert.Equal(1, table.Count);
    }
}
