using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.XmlEventSupport;

namespace DocSight.Tests.Xml;

public sealed class OoxmlReaderRebindTests
{
    private const string Damaged = "<w:p><w:r><w:t>one</w:t></w:p></w:r><w:p><w:p></w:tc>";

    [Fact]
    public void Rebind_AfterAnotherPartEnded_GivesTheEventsOfANewReader()
    {
        string second = Doc("<w:p><w:r><w:t>two</w:t></w:r></w:p>");
        using XmlPart first = OpenPart(Doc(Damaged));
        using XmlPart part = OpenPart(second);
        var reused = new OoxmlReader(first);
        _ = OoxmlEventDump.Create(reused);

        reused.Rebind(part);

        Assert.Equal(Dump(second, chunkSize: null, out OoxmlReader fresh), OoxmlEventDump.Create(reused));
        Assert.Equal(fresh.RepairCount, reused.RepairCount);
        Assert.Equal(fresh.UnclosedAtEndCount, reused.UnclosedAtEndCount);
    }

    [Fact]
    public void Rebind_InTheMiddleOfAPart_ForgetsTheOpenElementsAndTheNamespaceBindings()
    {
        // The first part binds the prefix x to WordprocessingML and stops inside an open element.
        string firstXml = $"""<x:document xmlns:x="{W}"><x:p><x:r>""";
        string secondXml = Doc("<w:p><x:r><w:t>two</w:t></x:r></w:p>");
        using XmlPart first = OpenPart(firstXml);
        using XmlPart part = OpenPart(secondXml);
        var reused = new OoxmlReader(first);
        Assert.True(reused.Read());
        Assert.True(reused.Read());

        reused.Rebind(part);

        Assert.Equal(Dump(secondXml, chunkSize: null, out OoxmlReader fresh), OoxmlEventDump.Create(reused));
        Assert.Equal(fresh.SkippedUnknownNamespaceCount, reused.SkippedUnknownNamespaceCount);
        Assert.Equal(fresh.RepairCount, reused.RepairCount);
    }

    [Fact]
    public void Rebind_ResetsTheCounters()
    {
        using XmlPart first = OpenPart(Doc(Damaged));
        using XmlPart part = OpenPart(Doc("<w:p/>"));
        var reused = new OoxmlReader(first);
        _ = OoxmlEventDump.Create(reused);
        Assert.NotEqual(0, reused.RepairCount);

        reused.Rebind(part);

        Assert.Equal(0, reused.RepairCount);
        Assert.Equal(OoxmlEventKind.None, reused.Kind);
    }

    [Fact]
    public void Rebind_StylesThenNumberingThroughOneReader_GiveTheTablesOfSeparateReaders()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1", runProperties: "<w:b/>") + StyleXml.Style("Body", basedOn: "Heading1"));
        string numbering = NumberingXml.Part(NumberingXml.Abstract(0, NumberingXml.Levels()) + NumberingXml.Num(5, 0));

        // The shared reader starts on a damaged part that ends inside open elements, as the previous part of a conversion can.
        using XmlPart damaged = OpenPart(Doc(Damaged));
        var shared = new OoxmlReader(damaged);
        _ = OoxmlEventDump.Create(shared);
        using XmlPart stylesPart = OpenPart(styles);
        StyleTable sharedStyles = StyleTable.Read(stylesPart, DocxLimits.Default, shared);
        using XmlPart numberingPart = OpenPart(numbering);
        NumberingTable sharedNumbering = NumberingTable.Read(numberingPart, DocxLimits.Default, sharedStyles, shared);

        StyleTable separateStyles = StyleXml.Read(styles);
        Assert.True(sharedStyles.TryFind("Body"u8, out int body));
        Assert.True(separateStyles.TryFind("Body"u8, out int separateBody));
        Assert.Equal(separateStyles.ParagraphBase(separateBody), sharedStyles.ParagraphBase(body));
        Assert.NotEqual(RunToggles.None, sharedStyles.ParagraphBase(body));
        Assert.Equal(separateStyles.IsIncomplete, sharedStyles.IsIncomplete);
        Assert.True(sharedNumbering.TryFindNum(5, out _));
        Assert.False(sharedNumbering.IsIncomplete);
    }
}
