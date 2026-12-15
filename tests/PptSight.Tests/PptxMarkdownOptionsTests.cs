using Xunit;

namespace PptSight.Tests;

public sealed class PptxMarkdownOptionsTests
{

    [Fact]
    public void MaxOutputBytes_AcceptsZero()
    {
        var options = new PptxMarkdownOptions { MaxOutputBytes = 0 };

        Assert.Equal(0, options.MaxOutputBytes);
    }

    [Fact]
    public void MaxOutputBytes_RejectsANegativeValue()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PptxMarkdownOptions { MaxOutputBytes = -1 });
    }

    [Theory]
    [InlineData("https://example.com/deck-42/")]
    [InlineData("media/")]
    public void ImageBaseUrl_AcceptsAUrlOrPath(string value)
    {
        var options = new PptxMarkdownOptions { ImageBaseUrl = value };

        Assert.Equal(value, options.ImageBaseUrl);
    }

    [Theory]
    [InlineData("javascript:alert(1)//")]
    [InlineData("data:text/html,")]
    [InlineData("vbscript:x")]
    public void ImageBaseUrl_RejectsAnUnsafeScheme(string value)
    {
        Assert.Throws<ArgumentException>(() => new PptxMarkdownOptions { ImageBaseUrl = value });
    }
}
