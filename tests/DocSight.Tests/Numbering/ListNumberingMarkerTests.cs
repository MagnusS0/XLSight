using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Tests.TestSupport;
using Sight.Common.Markdown;
using Xunit;
using static DocSight.Tests.TestSupport.NumberingXml;

namespace DocSight.Tests.Numbering;

public sealed class ListNumberingMarkerTests
{
    private static ListNumbering Numbering()
    {
        using XmlPart part = XmlEventSupport.OpenPart(BulletAndDecimal());
        NumberingTable table = NumberingTable.Read(part, DocxLimits.Default, StyleTable.Empty);
        return new ListNumbering(table, StyleTable.Empty);
    }

    [Fact]
    public void Resolve_FillsTheMarkerOfTheCaller_SoAnotherMarkerKeepsItsValues()
    {
        ListNumbering numbering = Numbering();
        ListItemMarker? first = null;
        ListItemMarker? second = null;

        Assert.NotNull(numbering.Resolve(2, 0, -1, ref first));
        Assert.NotNull(numbering.Resolve(2, 0, -1, ref second));

        Assert.NotSame(first, second);
        Assert.Equal(1, first!.Number);
        Assert.Equal("1."u8.ToArray(), first.Label.ToArray());
        Assert.Equal(2, second!.Number);
        Assert.Equal("2."u8.ToArray(), second.Label.ToArray());
    }

    [Fact]
    public void Resolve_ReusesTheMarkerThatTheCallerPasses()
    {
        ListNumbering numbering = Numbering();
        ListItemMarker? slot = null;

        ListItemMarker? one = numbering.Resolve(2, 0, -1, ref slot);
        ListItemMarker? two = numbering.Resolve(2, 0, -1, ref slot);

        Assert.Same(slot, one);
        Assert.Same(one, two);
        Assert.Equal(2, two!.Number);
    }

    [Fact]
    public void Resolve_ForAParagraphWithoutNumbering_ReturnsNullAndCreatesNoMarker()
    {
        ListNumbering numbering = Numbering();
        ListItemMarker? slot = null;

        Assert.Null(numbering.Resolve(-1, -1, -1, ref slot));
        Assert.Null(slot);
    }
}
