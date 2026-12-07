using System.Text;
using DocSight.Internal.Markdown;
using Xunit;

namespace DocSight.Tests.Markdown;

// The check of written emphasis markers against the bytes around them (MD-INL-10): flanking under four readings of punctuation, and the pairing of the
// delimiter runs.
public sealed class EmphasisCheckTests
{
    // Scans the markers of a Markdown string: every run of `*` (the widths 2 then 1) and of `~~` is a marker, opening when no marker of its character is open.
    private static EmphasisMarker[] Markers(string markdown)
    {
        var markers = new List<EmphasisMarker>();
        var open = new Stack<(byte Character, byte Width)>();
        byte[] bytes = Encoding.UTF8.GetBytes(markdown);
        int i = 0;
        while (i < bytes.Length)
        {
            byte c = bytes[i];
            if (c is not ((byte)'*' or (byte)'~'))
            {
                i++;
                continue;
            }

            int end = i;
            while (end < bytes.Length && bytes[end] == c)
            {
                end++;
            }

            if (c == (byte)'~' && end - i < 2)
            {
                i = end;
                continue;
            }

            int at = i;
            while (at < end)
            {
                byte width = (byte)(c == (byte)'~' ? 2 : Math.Min(end - at, 2));
                bool closing = open.Count > 0 && open.Peek().Character == c && open.Peek().Width == width;
                if (closing)
                {
                    open.Pop();
                }
                else
                {
                    open.Push((c, width));
                }

                markers.Add(new EmphasisMarker { Position = at, Character = c, Width = width, Closing = closing });
                at += width;
            }

            i = end;
        }

        return [.. markers];
    }

    private static bool Works(string markdown, Neighbour before = Neighbour.Space, Neighbour after = Neighbour.Space)
    {
        EmphasisMarker[] markers = Markers(markdown);
        return EmphasisCheck.Check(Encoding.UTF8.GetBytes(markdown), 0, before, after, markers);
    }

    [Theory]
    [InlineData("**a** b")]
    [InlineData("a **b** c")]
    [InlineData("x(**bar**)baz")]
    [InlineData("**Note**:Text")]
    [InlineData("a ~~**b**~~ c")]
    [InlineData("*a*~~b~~")]
    [InlineData("***A*B**C")]
    public void MD_INL_10_MarkersThatFlankPass(string markdown)
    {
        Assert.True(Works(markdown));
    }

    [Theory]
    [InlineData("a**(b)**c")]
    [InlineData("**Note:**Text")]
    [InlineData("3**:** 22")]
    [InlineData("provide~~**s**~~ that")]
    [InlineData("**a ** b")]
    [InlineData("***A*B*C***")]
    public void MD_INL_10_MarkersThatCannotFlankOrPairFail(string markdown)
    {
        Assert.False(Works(markdown));
    }

    [Theory]
    [InlineData("x**€**y")]
    [InlineData("x**©y**z")]
    [InlineData("x**y→**z")]
    public void MD_INL_10_SymbolNextToAMarkerFailsBecauseOneRendererReadsItAsPunctuation(string markdown)
    {
        // cmark-gfm: the symbol is a letter and the marker flanks; markdown-it: it is punctuation and the marker does not. The check needs both.
        Assert.False(Works(markdown));
    }

    [Fact]
    public void MD_INL_10_FailedMarkersAreFlaggedForTheirOwner()
    {
        // The opening marker flanks, and the closing one is followed by a letter after punctuation.
        EmphasisMarker[] markers = Markers("**(b)**c");
        markers[0].Owner = 4;
        markers[1].Owner = 5;

        EmphasisCheck.Check("**(b)**c"u8, 0, Neighbour.Space, Neighbour.Space, markers);

        Assert.False(markers[0].Failed);
        Assert.True(markers[1].Failed);
    }

    [Fact]
    public void MD_INL_10_PieceEdgesCountAsTheNeighboursThatTheRendererWasTold()
    {
        // A closing marker at the end of a piece, followed by text that the piece cannot see, counts as followed by a letter.
        Assert.True(Works("**word**", Neighbour.Space, Neighbour.Space));
        Assert.True(Works("**word**", Neighbour.Space, Neighbour.Word));
        Assert.False(Works("**word.**", Neighbour.Space, Neighbour.Word));
        Assert.True(Works("**word.**", Neighbour.Space, Neighbour.Space));
    }

    [Fact]
    public void MD_INL_10_TildeThatIsEscapedBeforeAMarkerReadsAsPunctuation()
    {
        // cmark-gfm does not close "*a\~*b", but it closes "*a~*b".
        Assert.False(Works("*a\\~*b"));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(400)]
    public void MD_INL_10_ChainThatLeavesAMarkerUnpairedFailsAtAnyNumberOfRuns(int repeats)
    {
        // Above 512 runs the check once trusted flanking alone, and this chain pairs as ***A*B*C with three literal stars left over.
        string markdown = "***A" + string.Concat(Enumerable.Repeat("*B*C A", repeats - 1)) + "*B*C***";

        Assert.False(Works(markdown));
    }

    [Fact]
    public void MD_INL_10_ManyRunsThatPairAsWrittenPassInLinearTime()
    {
        string markdown = string.Concat(Enumerable.Repeat("**a** *b* ~~c~~ ", 5000));

        Assert.True(Works(markdown));
    }

    [Fact]
    public void MD_INL_10_OnlyTheMarkersThatDidNotPairAreFlagged()
    {
        const string markdown = "**x** y ***A*B*C***";
        EmphasisMarker[] markers = Markers(markdown);

        EmphasisCheck.Check(Encoding.UTF8.GetBytes(markdown), 0, Neighbour.Space, Neighbour.Space, markers);

        Assert.False(markers[0].Failed);
        Assert.False(markers[1].Failed);
        Assert.Contains(markers, static m => m.Failed);
    }
}
