using Xunit;

namespace PptSight.Tests;

public sealed class SlideRangeTests
{
    [Fact]
    public void Constructor_KeepsBothEndsIncluded()
    {
        var range = new SlideRange(3, 5);

        Assert.Equal(3, range.Start);
        Assert.Equal(5, range.End);
    }

    [Fact]
    public void Constructor_AllowsASingleSlide()
    {
        var range = new SlideRange(7, 7);

        Assert.Equal(7, range.Start);
        Assert.Equal(7, range.End);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(-1, 3)]
    public void Constructor_RejectsAStartBelowOne(int start, int end)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SlideRange(start, end));
    }

    [Fact]
    public void Constructor_RejectsAnEndBeforeTheStart()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SlideRange(5, 4));
    }

    [Fact]
    public void From_HasNoUpperEnd()
    {
        SlideRange range = SlideRange.From(12);

        Assert.Equal(12, range.Start);
        Assert.Null(range.End);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void From_RejectsAStartBelowOne(int start)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SlideRange.From(start));
    }

    [Fact]
    public void DefaultValue_SelectsEverySlide()
    {
        SlideRange range = default;

        Assert.Equal(1, range.Start);
        Assert.Null(range.End);
        Assert.Equal(SlideRange.From(1), range);
    }

    [Fact]
    public void Equality_ComparesStartAndEnd()
    {
        Assert.Equal(new SlideRange(2, 4), new SlideRange(2, 4));
        Assert.NotEqual(new SlideRange(2, 4), new SlideRange(2, 5));
        Assert.NotEqual(new SlideRange(2, 4), SlideRange.From(2));
    }

    [Fact]
    public void ToString_WritesTheEndsWithAHyphen()
    {
        Assert.Equal("3-5", new SlideRange(3, 5).ToString());
        Assert.Equal("12-", SlideRange.From(12).ToString());
    }
}
