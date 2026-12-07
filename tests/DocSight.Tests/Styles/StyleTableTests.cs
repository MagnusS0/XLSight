using System.Text;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.StyleXml;

namespace DocSight.Tests.Styles;

public sealed class StyleTableTests
{
    [Fact]
    public void Read_RecordsIdKindDefaultFlagAndBasedOn()
    {
        StyleTable table = ReadStyles(
            Style("Normal", isDefault: true, name: "Normal")
            + Style("Body", basedOn: "Normal", name: "Body Text")
            + Style("Strong", type: "character", name: "Strong")
            + Style("Grid", type: "table")
            + Style("NoList", type: "numbering")
            + Style("Odd", type: "frobnicate"));

        Assert.Equal(6, table.Count);
        Assert.False(table.IsIncomplete);
        Assert.Equal(StyleKind.Paragraph, table[table.Find("Normal")].Kind);
        Assert.True(table[table.Find("Normal")].IsDefault);
        Assert.Equal(table.Find("Normal"), table[table.Find("Body")].BasedOn);
        Assert.Equal(StyleKind.Character, table[table.Find("Strong")].Kind);
        Assert.Equal(StyleKind.Table, table[table.Find("Grid")].Kind);
        Assert.Equal(StyleKind.Numbering, table[table.Find("NoList")].Kind);
        Assert.Equal(StyleKind.Other, table[table.Find("Odd")].Kind);
    }

    [Fact]
    public void Read_TreatsAStyleWithoutATypeAsAParagraphStyle()
    {
        StyleTable table = Read(StylesPart("""<w:style w:styleId="A"/>"""));

        Assert.Equal(StyleKind.Paragraph, table[table.Find("A")].Kind);
    }

    [Fact]
    public void Read_IgnoresAStyleWithoutAnIdAndLatentStyleEntries()
    {
        StyleTable table = ReadStyles(
            """<w:latentStyles w:count="1"><w:lsdException w:name="heading 1"/></w:latentStyles>"""
            + """<w:style w:type="paragraph"><w:name w:val="heading 1"/></w:style>"""
            + Style("A"));

        Assert.Equal(1, table.Count);
        Assert.Equal(0, table.Find("A"));
    }

    [Fact]
    public void Read_DoesNotReadChangeTrackingTableOverridesOrExtensionElements()
    {
        StyleTable table = ReadStyles(
            """
            <w:style w:type="paragraph" w:styleId="A">
              <w:name w:val="heading 2"/>
              <w:pPr><w:pPrChange w:id="1"><w:pPr><w:outlineLvl w:val="0"/></w:pPr></w:pPrChange></w:pPr>
              <w:rPr><w:rPrChange w:id="2"><w:rPr><w:b/></w:rPr></w:rPrChange></w:rPr>
              <w:tblStylePr w:type="firstRow"><w:rPr><w:i/></w:rPr></w:tblStylePr>
            </w:style>
            """);

        ref readonly StyleRecord style = ref table[table.Find("A")];

        Assert.Equal(RunToggles.None, style.OwnToggles);
        Assert.Equal(0, style.OwnOutline);
        Assert.Equal(2, style.HeadingLevel);
    }

    [Fact]
    public void Read_KeepsTheFirstOfTwoStylesWithTheSameId()
    {
        StyleTable table = ReadStyles(
            Style("A", name: "heading 1") + Style("A", name: "heading 2"));

        Assert.Equal(2, table.Count);
        Assert.Equal(1, table[table.Find("A")].HeadingLevel);
    }

    [Fact]
    public void Read_ReadsEntityReferencesInStyleIds()
    {
        StyleTable table = ReadStyles(Style("A&amp;B&#x31;", name: "Quote"));

        Assert.True(table.TryFind("A&amp;B&#x31;"u8, out int viaEntities));
        Assert.True(table.TryFind("A&B1"u8, out int plain));
        Assert.Equal(viaEntities, plain);
        Assert.Equal(StyleClass.Quote, table[plain].Class);
    }

    [Fact]
    public void TryFind_ComparesIdsCaseSensitivelyAndRejectsUnknownIds()
    {
        StyleTable table = ReadStyles(Style("Heading1"));

        Assert.True(table.TryFind("Heading1"u8, out _));
        Assert.False(table.TryFind("heading1"u8, out int index));
        Assert.Equal(-1, index);
        Assert.False(table.TryFind(default, out _));
        Assert.False(StyleTable.Empty.TryFind("x"u8, out _));
    }

    [Fact]
    public void Read_AcceptsStrictNamespaceAndOtherPrefixes()
    {
        const string Body = """<w:style w:type="paragraph" w:styleId="H"><w:name w:val="heading 4"/><w:rPr><w:b/></w:rPr></w:style>""";
        string prefixed = $"""<s:styles xmlns:s="{DocxBuilder.StrictWordNamespace}"><s:style s:type="paragraph" s:styleId="H"><s:name s:val="heading 4"/><s:rPr><s:b/></s:rPr></s:style></s:styles>""";

        foreach (StyleTable table in new[] { Read(StylesPart(Body, DocxBuilder.StrictWordNamespace)), Read(prefixed) })
        {
            ref readonly StyleRecord style = ref table[table.Find("H")];
            Assert.Equal(4, style.HeadingLevel);
            Assert.Equal(RunToggles.Bold, style.Parity);
        }
    }

    [Fact]
    public void Read_AcceptsAttributesWithoutAPrefix()
    {
        StyleTable table = Read(StylesPart("""<w:style type="paragraph" styleId="H"><w:name val="heading 2"/><w:rPr><w:b val="0"/><w:i/></w:rPr></w:style>"""));

        ref readonly StyleRecord style = ref table[table.Find("H")];

        Assert.Equal(2, style.HeadingLevel);
        Assert.Equal(RunToggles.Italic, style.Parity);
    }

    [Fact]
    public void Read_IgnoresStyleElementsInOtherNamespaces()
    {
        StyleTable table = Read($"""<w:styles xmlns:w="{DocxBuilder.TransitionalWordNamespace}" xmlns:x="urn:other"><x:style w:styleId="Foreign"/>{Style("Own")}</w:styles>""");

        Assert.Equal(1, table.Count);
    }

    [Fact]
    public void Read_ReturnsAnEmptyCompleteTableForAPartWithoutStyles()
    {
        StyleTable table = ReadStyles(string.Empty);

        Assert.Equal(0, table.Count);
        Assert.False(table.IsIncomplete);
        Assert.Equal(-1, table.DefaultParagraphStyle);
    }

    [Fact]
    public void Read_ReturnsTheSameTableForEveryReadSize()
    {
        string xml = StylesPart(
            DocDefaults("<w:b/>")
            + Style("Normal", isDefault: true)
            + Style("H1", name: "heading 1", basedOn: "Normal", runProperties: "<w:b/><w:caps/>")
            + Style("Custom", basedOn: "H1", paragraphProperties: """<w:numPr><w:numId w:val="3"/><w:ilvl w:val="1"/></w:numPr>""")
            + Style("Q", name: "Block Text"));

        string expected = Describe(Read(xml));

        foreach (int size in new[] { 1, 2, 5, 13, 64, 1000 })
        {
            Assert.Equal(expected, Describe(Read(xml, chunkSize: size)));
        }
    }

    [Fact]
    public void Read_ReadsNumberingBindingFromTheStyleAndItsBasedOnChain()
    {
        StyleTable table = ReadStyles(
            Style("Listed", paragraphProperties: """<w:numPr><w:ilvl w:val="2"/><w:numId w:val="7"/></w:numPr>""")
            + Style("Child", basedOn: "Listed")
            + Style("Off", basedOn: "Listed", paragraphProperties: """<w:numPr><w:numId w:val="0"/></w:numPr>""")
            + Style("Bad", paragraphProperties: """<w:numPr><w:numId w:val="-1"/><w:ilvl w:val="12"/></w:numPr>"""));

        Assert.Equal(7, table[table.Find("Listed")].OwnNumId);
        Assert.Equal(2, table[table.Find("Listed")].OwnIlvl);
        Assert.Equal(7, table[table.Find("Child")].NumId);
        Assert.Equal(StyleRecord.NoNumId, table[table.Find("Child")].OwnNumId);
        Assert.Equal(0, table[table.Find("Off")].NumId);
        Assert.Equal(StyleRecord.NoNumId, table[table.Find("Bad")].NumId);
        Assert.Equal(StyleRecord.NoIlvl, table[table.Find("Bad")].Ilvl);
    }

    [Fact]
    public void Read_ReadsDocDefaultToggles()
    {
        StyleTable table = ReadStyles(DocDefaults("""<w:b/><w:i w:val="0"/><w:dstrike/><w:vanish w:val="true"/>"""));

        Assert.Equal(RunToggles.Bold | RunToggles.Strike | RunToggles.Vanish, table.DocDefaultToggles);
        Assert.False(table.IsIncomplete);
    }

    [Fact]
    public void Read_CountsFalseToggleValuesInTheOnOffSet()
    {
        StyleTable table = ReadStyles(
            Style("Off0", runProperties: """<w:b w:val="0"/><w:i w:val="false"/><w:strike w:val="off"/><w:caps w:val="none"/>""")
            + Style("On", runProperties: """<w:b w:val="1"/><w:i w:val="true"/><w:strike w:val="on"/><w:caps w:val="weird"/><w:vanish/>"""));

        Assert.Equal(RunToggles.None, table[table.Find("Off0")].OwnToggles);
        Assert.Equal(
            RunToggles.Bold | RunToggles.Italic | RunToggles.Strike | RunToggles.Caps | RunToggles.Vanish,
            table[table.Find("On")].OwnToggles);
    }

    [Fact]
    public void Read_TakesTheFirstOfRepeatedToggleElements()
    {
        StyleTable table = ReadStyles(Style("A", runProperties: """<w:b w:val="0"/><w:b/>"""));

        Assert.Equal(RunToggles.None, table[table.Find("A")].OwnToggles);
    }

    [Fact]
    public void Read_SetsStrikeWhenEitherStrikeOrDoubleStrikeIsOn()
    {
        StyleTable table = ReadStyles(
            Style("S", runProperties: "<w:strike/>")
            + Style("D", runProperties: "<w:dstrike/>")
            + Style("Both", runProperties: "<w:strike/><w:dstrike/>")
            + Style("Mixed", runProperties: """<w:strike w:val="0"/><w:dstrike/>"""));

        Assert.Equal(RunToggles.Strike, table[table.Find("S")].Parity);
        Assert.Equal(RunToggles.Strike, table[table.Find("D")].Parity);
        Assert.Equal(RunToggles.Strike, table[table.Find("Both")].Parity);
        Assert.Equal(RunToggles.Strike, table[table.Find("Mixed")].Parity);
    }

    [Fact]
    public void Read_ReportsAPartThatEndsInsideMarkupAsIncomplete()
    {
        string xml = StylesPart(Style("A") + Style("B", runProperties: "<w:b/>"));
        string truncated = xml[..xml.IndexOf("<w:b/>", StringComparison.Ordinal)] + "<w:b";

        StyleTable table = Read(truncated);

        Assert.True(table.IsIncomplete);
        Assert.True(table.Find("A") >= 0);
    }

    [Fact]
    public void Read_KeepsAPrefixOfTheStylesWhenTheStyleCountLimitIsReached()
    {
        string body = string.Concat(Enumerable.Range(0, 10).Select(i => Style($"S{i}", name: i == 7 ? "heading 1" : "Other")));

        StyleTable table = ReadStyles(body, new DocxLimits { MaxStyles = 4 });

        Assert.Equal(4, table.Count);
        Assert.True(table.IsIncomplete);
        Assert.Equal(3, table.Find("S3"));
        Assert.Equal(-1, table.Find("S4"));
        Assert.Equal(0, table.HeadingStyleCount);
    }

    [Fact]
    public void Read_KeepsADocDefaultsThatFollowsTheDroppedStyles()
    {
        StyleTable table = ReadStyles(Style("A") + Style("B") + DocDefaults("<w:b/>"), new DocxLimits { MaxStyles = 1 });

        Assert.Equal(RunToggles.Bold, table.DocDefaultToggles);
        Assert.True(table.IsIncomplete);
    }

    [Fact]
    public void Read_KeepsAPrefixOfTheStylesWhenTheIdArenaLimitIsReached()
    {
        string body = string.Concat(Enumerable.Range(0, 20).Select(i => Style($"Style{i:D4}", basedOn: "Style0000")));

        StyleTable table = ReadStyles(body, new DocxLimits { MaxStyleArenaBytes = 40 });

        // Each style needs 9 bytes for its id and 9 for its basedOn id.
        Assert.Equal(2, table.Count);
        Assert.True(table.IsIncomplete);
    }

    [Fact]
    public void Read_ProducesTheSameKeptStylesWhateverTheReadSize()
    {
        string xml = StylesPart(string.Concat(Enumerable.Range(0, 30).Select(i => Style($"S{i}", runProperties: "<w:b/>"))));
        var limits = new DocxLimits { MaxStyles = 11 };

        StyleTable whole = Read(xml, limits);
        StyleTable chunked = Read(xml, limits, chunkSize: 3);

        Assert.Equal(11, whole.Count);
        Assert.Equal(Describe(whole), Describe(chunked));
    }

    [Fact]
    public void Read_IgnoresAStyleWhoseIdIsLongerThanTheLimitAndMarksTheTableIncomplete()
    {
        StyleTable table = ReadStyles(Style(new string('x', StyleTable.MaxIdBytes + 1)) + Style("Ok"));

        Assert.Equal(1, table.Count);
        Assert.True(table.IsIncomplete);
    }

    [Fact]
    public void Read_TreatsABasedOnThatNamesNoStyleAsNoParent()
    {
        StyleTable table = ReadStyles(Style("A", basedOn: "Missing", runProperties: "<w:b/>"));

        ref readonly StyleRecord style = ref table[table.Find("A")];

        Assert.Equal(-1, style.BasedOn);
        Assert.Equal(RunToggles.Bold, style.Parity);
        Assert.False(style.IsChainCut);
    }

    [Fact]
    public void Read_ThrowsLimitExceededWhenElementsNestTooDeep()
    {
        string deep = string.Concat(Enumerable.Repeat("<w:x>", OoxmlReaderDepth()));
        string xml = StylesPart($"""<w:style w:styleId="A">{deep}</w:style>""");

        DocSightException ex = Assert.Throws<DocSightException>(() => Read(xml));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);

        static int OoxmlReaderDepth() => DocSight.Internal.Xml.OoxmlReader.MaxElementDepth + 1;
    }

    [Fact]
    public void Read_ThrowsInvalidPackageForAnUnsupportedEncoding()
    {
        string xml = StylesPart(Style("A")).Replace("UTF-8", "ISO-8859-1", StringComparison.Ordinal);

        DocSightException ex = Assert.Throws<DocSightException>(() => Read(xml));

        Assert.Equal(DocSightErrorKind.InvalidPackage, ex.Kind);
    }

    // A one-line description of every style, so that two tables compare with one assertion.
    private static string Describe(StyleTable table)
    {
        var text = new StringBuilder();
        text.Append(CultureInvariant($"count={table.Count} incomplete={table.IsIncomplete} defaults={table.DocDefaultToggles} para={table.DefaultParagraphStyle}\n"));
        for (int i = 0; i < table.Count; i++)
        {
            ref readonly StyleRecord s = ref table[i];
            text.Append(CultureInvariant($"{i}: kind={s.Kind} own={s.OwnToggles} parity={s.Parity} level={s.HeadingLevel} class={s.Class} num={s.NumId}/{s.Ilvl} basedOn={s.BasedOn}\n"));
        }

        return text.ToString();
    }

    private static string CultureInvariant(FormattableString text) => FormattableString.Invariant(text);
}
