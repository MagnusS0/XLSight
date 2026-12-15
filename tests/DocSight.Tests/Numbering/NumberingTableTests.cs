using System.Text;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Tests.TestSupport;
using Sight.Common.Markdown;
using Xunit;
using static DocSight.Tests.TestSupport.NumberingXml;

namespace DocSight.Tests.Numbering;

public sealed class NumberingTableTests
{
    private const string NumberingType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/numbering";

    private static NumberingTable Read(string xml, DocxLimits? limits = null, StyleTable? styles = null, int? chunkSize = null)
    {
        using XmlPart part = XmlEventSupport.OpenPart(xml, chunkSize);
        return NumberingTable.Read(part, limits ?? DocxLimits.Default, styles ?? StyleTable.Empty);
    }

    private static int FindNum(NumberingTable table, int numId)
    {
        Assert.True(table.TryFindNum(numId, out int index));
        return index;
    }

    private static NumberFormat FormatOf(NumberingTable table, int numId, int level) =>
        table.Level(FindNum(table, numId), level, out _).Format;

    [Fact]
    public void LevelCount_FitsInTheMarkdownWriterListLevels()
    {
        Assert.True(ListItemMarker.MaxLevels >= NumberingTable.LevelCount);
    }

    [Fact]
    public void Read_KeepsTheLevelsOfEachDefinitionAndResolvesTheNumsToThem()
    {
        NumberingTable table = Read(Part(
            Abstract(7, Level(0, "lowerRoman", "%1)", start: 3) + Level(1, "bullet") + Level(8, "upperLetter"))
            + Num(1, 7)
            + Num(2, 7)));

        Assert.Equal(1, table.AbstractCount);
        Assert.Equal(NumberFormat.LowerRoman, FormatOf(table, 2, 0));
        Assert.Equal(NumberFormat.Bullet, FormatOf(table, 1, 1));
        Assert.Equal(NumberFormat.UpperLetter, FormatOf(table, 1, 8));
        int num = FindNum(table, 1);
        Assert.Equal(3, table.Level(num, 0, out _).Start);
        Assert.Equal("%1)", Encoding.UTF8.GetString(table.TextOf(table.Level(num, 0, out _))));
    }

    [Fact]
    public void Read_LevelThatTheDefinitionLeavesOutIsABulletThatStartsAtOne()
    {
        NumberingTable table = Read(Part(Abstract(0, Level(0)) + Num(1, 0)));

        Assert.Equal(NumberFormat.Bullet, FormatOf(table, 1, 5));
        Assert.Equal(1, table.Level(FindNum(table, 1), 5, out _).Start);
    }

    [Theory]
    [InlineData("decimal", "Decimal")]
    [InlineData("decimalZero", "Decimal")]
    [InlineData("ordinal", "Decimal")]
    [InlineData("upperRoman", "UpperRoman")]
    [InlineData("lowerLetter", "LowerLetter")]
    [InlineData("none", "None")]
    [InlineData("bullet", "Bullet")]
    public void Read_MapsNumFmtToTheFormatsOfTheContract(string format, string expected)
    {
        NumberingTable table = Read(Part(Abstract(0, Level(0, format)) + Num(1, 0)));

        Assert.Equal(expected, FormatOf(table, 1, 0).ToString());
    }

    [Fact]
    public void Read_LevelIndexAboveEightAndAnUnknownAbstractNumAreIgnored()
    {
        NumberingTable table = Read(Part(Abstract(0, Level(9, "decimal") + Level(0, "decimal")) + Num(1, 0) + Num(2, 5)));

        Assert.Equal(NumberFormat.Decimal, FormatOf(table, 1, 0));
        Assert.False(table.TryFindNum(2, out _));
    }

    [Fact]
    public void Read_NumWithTwoOverridesOfOneLevelMergesThem()
    {
        NumberingTable table = Read(Part(Abstract(0, Level(0)) + Num(1, 0, Override(0, startOverride: 4) + Override(0, replacement: Level(0, "lowerLetter")))));

        Assert.Equal(1, table.OverrideCount);
        Assert.Equal(NumberFormat.LowerLetter, table.Level(FindNum(table, 1), 0, out int overrideIndex).Format);
        Assert.Equal(4, table.Override(overrideIndex).StartOverride);
    }

    [Fact]
    public void Read_StartValuesAreClampedAndReadWithoutOverflow()
    {
        string hugeStart = Level(2).Replace("<w:numFmt", "<w:start w:val=\"99999999999999999999\"/><w:numFmt", StringComparison.Ordinal);
        NumberingTable table = Read(Part(Abstract(0, Level(0, start: -5) + Level(1, start: int.MaxValue) + hugeStart) + Num(1, 0)));

        int num = FindNum(table, 1);
        Assert.Equal(0, table.Level(num, 0, out _).Start);
        Assert.Equal(int.MaxValue, table.Level(num, 1, out _).Start);
        Assert.Equal(int.MaxValue, table.Level(num, 2, out _).Start);
    }

    [Fact]
    public void Read_LevelTextIsCutAtTheCapAtACharacterBoundary()
    {
        NumberingTable table = Read(Part(Abstract(0, Level(0, text: new string('é', 100))) + Num(1, 0)));

        string text = Encoding.UTF8.GetString(table.TextOf(table.Level(FindNum(table, 1), 0, out _)));

        Assert.Equal(new string('é', NumberingTable.MaxLevelTextBytes / 2), text);
    }

    [Fact]
    public void Read_LevelPStyleResolvesToTheIndexOfTheStyle()
    {
        StyleTable styles = StyleXml.ReadStyles(StyleXml.Style("A") + StyleXml.Style("B"));
        NumberingTable table = Read(Part(Abstract(0, Level(0, pStyle: "B") + Level(1, pStyle: "Missing")) + Num(1, 0)), styles: styles);

        int num = FindNum(table, 1);
        Assert.True(styles.TryFind("B"u8, out int b));
        Assert.Equal(0, table.LevelOfStyle(num, b));
        Assert.Equal(-1, table.LevelOfStyle(num, -1));
        Assert.Equal(-1, table.Level(num, 1, out _).PStyle);
    }

    [Fact]
    public void Read_NumStyleLinkChainsResolveToTheDefinitionWithTheLevels()
    {
        StyleTable styles = StyleXml.ReadStyles(
            StyleXml.Style("S1", type: "numbering", paragraphProperties: NumPr(2)) + StyleXml.Style("S2", type: "numbering", paragraphProperties: NumPr(3)));
        NumberingTable table = Read(
            Part(
                Abstract(0, Level(0, "bullet"), "<w:numStyleLink w:val=\"S1\"/>")
                + Abstract(1, Level(0, "lowerRoman"), "<w:numStyleLink w:val=\"S2\"/>")
                + Abstract(2, Level(0, "upperLetter"))
                + Num(1, 0)
                + Num(2, 1)
                + Num(3, 2)),
            styles: styles);

        Assert.Equal(NumberFormat.UpperLetter, FormatOf(table, 1, 0));
        Assert.Equal(2, table.SourceOf(FindNum(table, 1)));
    }

    [Fact]
    public void Read_StyleLinkNamesTheDefinitionWhenTheNumberingStyleHasNoNumPr()
    {
        StyleTable styles = StyleXml.ReadStyles(StyleXml.Style("S", type: "numbering"));
        NumberingTable table = Read(
            Part(Abstract(0, Level(0, "bullet"), "<w:numStyleLink w:val=\"S\"/>") + Abstract(1, Level(0), "<w:styleLink w:val=\"S\"/>") + Num(1, 0)),
            styles: styles);

        Assert.Equal(NumberFormat.Decimal, FormatOf(table, 1, 0));
    }

    [Fact]
    public void Read_NumStyleLinkCycleKeepsTheOwnLevelsAndIsCounted()
    {
        StyleTable styles = StyleXml.ReadStyles(
            StyleXml.Style("A", type: "numbering", paragraphProperties: NumPr(2)) + StyleXml.Style("B", type: "numbering", paragraphProperties: NumPr(1)));
        NumberingTable table = Read(
            Part(Abstract(0, Level(0, "bullet"), "<w:numStyleLink w:val=\"A\"/>") + Abstract(1, Level(0, "decimal"), "<w:numStyleLink w:val=\"B\"/>") + Num(1, 0) + Num(2, 1)),
            styles: styles);

        Assert.Equal(NumberFormat.Bullet, FormatOf(table, 1, 0));
        Assert.Equal(NumberFormat.Decimal, FormatOf(table, 2, 0));
    }

    [Fact]
    public void Read_NumStyleLinkToItselfIsACycle()
    {
        StyleTable styles = StyleXml.ReadStyles(StyleXml.Style("A", type: "numbering", paragraphProperties: NumPr(1)));
        NumberingTable table = Read(Part(Abstract(0, Level(0), "<w:numStyleLink w:val=\"A\"/>") + Num(1, 0)), styles: styles);

        Assert.Equal(0, table.SourceOf(FindNum(table, 1)));
    }

    [Fact]
    public void Read_LongCycleOfNumStyleLinksLeavesEachDefinitionWithItsOwnLevels()
    {
        const int count = 1000;
        var styles = new StringBuilder();
        var definitions = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            styles.Append(StyleXml.Style("S" + i, type: "numbering", paragraphProperties: NumPr(i + 1)));
            definitions.Append(Abstract(i, Level(0), $"<w:numStyleLink w:val=\"S{(i + 1) % count}\"/>"));
        }

        string numbering = Part(definitions + string.Concat(Enumerable.Range(0, count).Select(static i => Num(i + 1, i))));

        NumberingTable table = Read(numbering, styles: StyleXml.ReadStyles(styles.ToString()));

        for (int i = 0; i < count; i++)
        {
            Assert.Equal(i, table.SourceOf(FindNum(table, i + 1)));
        }
    }

    [Fact]
    public void Read_LastDefinitionWithAnIdWins()
    {
        NumberingTable table = Read(Part(Abstract(0, Level(0, "bullet")) + Num(1, 0) + Abstract(0, Level(0, "decimal")) + Num(1, 0) + Num(9, 0)));

        Assert.Equal(NumberFormat.Decimal, FormatOf(table, 1, 0));
        Assert.Equal(NumberFormat.Decimal, FormatOf(table, 9, 0));
    }

    [Fact]
    public void Read_ResultDoesNotDependOnTheChunkSizeOfTheInput()
    {
        string xml = Part(Abstract(0, Level(0, "lowerRoman", "%1)&amp;") + Level(1, pStyle: "S")) + Num(1, 0, Override(1, 9)));
        NumberingTable reference = Read(xml);

        foreach (int chunk in new[] { 1, 3, 16, 257 })
        {
            NumberingTable table = Read(xml, chunkSize: chunk);
            Assert.Equal(reference.AbstractCount, table.AbstractCount);
            Assert.Equal(reference.OverrideCount, table.OverrideCount);
            Assert.Equal("%1)&", Encoding.UTF8.GetString(table.TextOf(table.Level(FindNum(table, 1), 0, out _))));
            Assert.Equal(9, table.Override(0).StartOverride);
        }
    }

    [Fact]
    public void Read_PartWithoutDefinitionsGivesTheEmptyTable()
    {
        Assert.Same(NumberingTable.Empty, Read(Part(string.Empty)));
    }

    [Theory]
    [InlineData(1, 100, 100, 1000)]
    [InlineData(100, 1, 100, 1000)]
    [InlineData(100, 100, 1, 1000)]
    [InlineData(100, 100, 100, 20)]
    public void Read_PastALimitThrowsALimitError(int abstractLimit, int numLimit, int overrideLimit, int arenaLimit)
    {
        var limits = new DocxLimits
        {
            MaxAbstractNums = abstractLimit,
            MaxNums = numLimit,
            MaxLevelOverrides = overrideLimit,
            MaxNumberingArenaBytes = arenaLimit,
        };
        string xml = Part(Abstract(0, Level(0, text: "ab%1cdefghijklmnopqrstuvwxyz")) + Abstract(1, Level(0)) + Num(1, 0, Override(0, 2)) + Num(2, 1, Override(0, 3)));

        DocSightException error = Assert.Throws<DocSightException>(() => Read(xml, limits));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    [Fact]
    public void Read_HugeNumberOfDefinitionsFailsWithALimitError()
    {
        string xml = Part(string.Concat(Enumerable.Range(0, 100_000).Select(static i => Abstract(i, Level(0)))));

        DocSightException error = Assert.Throws<DocSightException>(() => Read(xml));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    // ---- DocxPackage ----

    private static string MainRelationships(string target) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{NumberingType}" Target="{target}"/></Relationships>""";

    private static NumberingTable ReadFrom(DocxBuilder builder)
    {
        using var package = DocxPackage.Open(builder.ToStream());
        RelationshipTable relationships = package.ReadMainRelationships();
        return package.ReadNumbering(relationships, package.ReadStyles(relationships));
    }

    [Theory]
    [InlineData("numbering.xml", "word/numbering.xml")]
    [InlineData("/word/numbering.xml", "word/numbering.xml")]
    [InlineData("custom/n.xml", "word/custom/n.xml")]
    public void ReadNumbering_FindsThePartThroughTheNumberingRelationship(string target, string partName)
    {
        DocxBuilder builder = DocxBuilder.Standard()
            .Add("word/_rels/document.xml.rels", MainRelationships(target))
            .Add(partName, Part(Abstract(0, Level(0)) + Num(1, 0)));

        Assert.True(ReadFrom(builder).TryFindNum(1, out _));
    }

    [Fact]
    public void ReadNumbering_FallsBackToTheNumberingPartNextToTheMainPart()
    {
        DocxBuilder builder = DocxBuilder.Standard()
            .Add("word/_rels/document.xml.rels", MainRelationships("missing.xml"))
            .Add("word/numbering.xml", Part(Abstract(0, Level(0)) + Num(1, 0)));

        Assert.True(ReadFrom(builder).TryFindNum(1, out _));
    }

    [Fact]
    public void ReadNumbering_PackageWithoutANumberingPartGivesTheEmptyTable()
    {
        Assert.Same(NumberingTable.Empty, ReadFrom(DocxBuilder.Standard()));
    }

    [Fact]
    public void ReadNumbering_PartWithAnUnsupportedEncodingGivesAnIncompleteEmptyTable()
    {
        DocxBuilder builder = DocxBuilder.Standard().Add("word/numbering.xml", "<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?><w:numbering xmlns:w=\"" + DocxBuilder.TransitionalWordNamespace + "\"/>");

        NumberingTable table = ReadFrom(builder);

        Assert.True(table.IsIncomplete);
        Assert.False(table.TryFindNum(1, out _));
    }

    [Fact]
    public void ReadNumbering_PartThatPassesALimitFailsWithALimitError()
    {
        DocxBuilder builder = DocxBuilder.Standard().Add("word/numbering.xml", Part(string.Concat(Enumerable.Range(0, 2000).Select(static i => Abstract(i, Level(0))))));
        using var package = DocxPackage.Open(builder.ToStream());
        RelationshipTable relationships = package.ReadMainRelationships();
        StyleTable styles = package.ReadStyles(relationships);

        DocSightException error = Assert.Throws<DocSightException>(() => package.ReadNumbering(relationships, styles));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }
}
