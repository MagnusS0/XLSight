using DocSight.Internal.Styles;
using Sight.Common.Markdown;
using Xunit;

namespace DocSight.Tests.Markdown;

public sealed class EmphasisStyleTests
{
    [Fact]
    public void EmphasisFlags_HaveTheSameBitsAsTheRunToggles()
    {
        Assert.Equal((byte)RunToggles.Bold, (byte)EmphasisStyle.Bold);
        Assert.Equal((byte)RunToggles.Italic, (byte)EmphasisStyle.Italic);
        Assert.Equal((byte)RunToggles.Strike, (byte)EmphasisStyle.Strike);
    }
}
