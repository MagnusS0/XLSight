using System.Globalization;
using System.Text;
using DocSight.Internal.Markdown;
using Xunit;

namespace DocSight.Tests.Markdown;

public sealed class LinkTargetTableTests
{
    private static byte[] Name(int i) => Encoding.UTF8.GetBytes("name" + i.ToString(CultureInfo.InvariantCulture));

    [Fact]
    public void MD_LNK_04_EmptyTableRentsNothingAndKnowsNoName()
    {
        using var table = new LinkTargetTable();

        Assert.Equal(0, table.Slots);
        Assert.False(table.IsLinked("a"u8));
        Assert.False(table.IsPassed("a"u8));
    }

    [Fact]
    public void MD_LNK_04_NameIsLinkedOrPassedAndKeepsBothMarks()
    {
        using var table = new LinkTargetTable();

        Assert.True(table.MarkPassed("p"u8));
        Assert.True(table.MarkLinked("l"u8));
        Assert.True(table.MarkLinked("p"u8));

        Assert.True(table.IsPassed("p"u8));
        Assert.True(table.IsLinked("p"u8));
        Assert.True(table.IsLinked("l"u8));
        Assert.False(table.IsPassed("l"u8));
        Assert.Equal(2, table.Count);
    }

    [Fact]
    public void MD_LNK_04_TableGrowsFrom256SlotsToTwiceTheCapacityAndNeverPassesHalfFull()
    {
        using var table = new LinkTargetTable();

        for (int i = 0; i < LinkTargetTable.DefaultMaxNames; i++)
        {
            Assert.True(table.MarkLinked(Name(i)));
            Assert.True(table.Count * 2 <= table.Slots);
        }

        Assert.Equal(16384, table.Slots);
        for (int i = 0; i < LinkTargetTable.DefaultMaxNames; i++)
        {
            Assert.True(table.IsLinked(Name(i)));
        }

        Assert.False(table.IsLinked(Name(LinkTargetTable.DefaultMaxNames)));
    }

    [Fact]
    public void MD_LNK_04_FullTableRefusesNewNamesCountsThemAndStillUpdatesKnownNames()
    {
        using var table = new LinkTargetTable(maxNames: 4);
        for (int i = 0; i < 4; i++)
        {
            Assert.True(table.MarkPassed(Name(i)));
        }

        Assert.False(table.MarkLinked(Name(4)));
        Assert.False(table.MarkPassed(Name(5)));
        Assert.Equal(2, table.Dropped);
        Assert.True(table.MarkLinked(Name(0)));
        Assert.True(table.IsLinked(Name(0)));
        Assert.False(table.IsPassed(Name(4)));
        Assert.Equal(4, table.Count);
    }

    [Fact]
    public void MD_LNK_04_TableStartsSmallWhenTheCapacityIsSmall()
    {
        using var table = new LinkTargetTable(maxNames: 3);

        table.MarkLinked("a"u8);

        Assert.Equal(256, table.Slots);
    }
}
