using DocSight.Internal.Markdown;
using DocSight.Internal.Styles;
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

    [Fact]
    public void EmphasisCast_KeepsTheStyleBitsAndDropsCapsAndVanish()
    {
        const RunToggles All = RunToggles.Bold | RunToggles.Italic | RunToggles.Strike | RunToggles.Caps | RunToggles.Vanish;
        const RunToggles Mask = RunToggles.Bold | RunToggles.Italic | RunToggles.Strike;

        Assert.Equal(EmphasisStyle.Bold | EmphasisStyle.Italic | EmphasisStyle.Strike, (EmphasisStyle)(All & Mask));
    }
}
