using System.Buffers;
using System.Globalization;
using System.Text;
using Sight.Common.Markdown;
using Xunit;

namespace Sight.Common.Tests.Markdown;

public sealed class InlineBufferMoveTests
{
    private const int Capacity = 4096;
    private const int Items = 256;

    private static readonly string[] s_words = ["alpha", "beta", "gamma", "delta", "x", "[y]", "café", "a_b", "1."];
    private static readonly EmphasisStyle[] s_styles = [EmphasisStyle.None, EmphasisStyle.Bold, EmphasisStyle.Italic, EmphasisStyle.Bold | EmphasisStyle.Italic, EmphasisStyle.Strike];

    // Fills a buffer with a random paragraph: text with every style, breaks, links that are open or closed, anchors, check boxes, and
    // pieces that were removed, which leave a link that continues. One seed always gives the same buffer.
    private static InlineBuffer Build(int seed, int capacity = Capacity, int maxItems = Items)
    {
        var buffer = new InlineBuffer(capacity, maxItems);
        var random = new Random(seed);
        int operations = random.Next(1, 45);
        for (int i = 0; i < operations; i++)
        {
            switch (random.Next(10))
            {
                case 0 or 1 or 2:
                    string text = s_words[random.Next(s_words.Length)] + (random.Next(3) == 0 ? "" : " ");
                    buffer.AppendText(Encoding.UTF8.GetBytes(text), s_styles[random.Next(s_styles.Length)], out _);
                    break;
                case 3:
                    buffer.AppendBreak();
                    break;
                case 4 when !buffer.LinkOpen:
                    string target = random.Next(2) == 0 ? "https://example.com/" + random.Next(1000).ToString(CultureInfo.InvariantCulture) : "bookmark" + random.Next(50).ToString(CultureInfo.InvariantCulture);
                    buffer.AppendLinkStart(Encoding.UTF8.GetBytes(target), random.Next(2) == 0 ? InlineFlags.None : InlineFlags.InternalLink);
                    break;
                case 5 when buffer.LinkOpen:
                    buffer.AppendLinkEnd();
                    break;
                case 6:
                    buffer.AppendAnchor(Encoding.UTF8.GetBytes("anchor" + random.Next(30).ToString(CultureInfo.InvariantCulture)));
                    break;
                case 7:
                    buffer.AppendCheckbox(random.Next(2) == 0);
                    break;
                case 9:
                    buffer.AppendImage(Encoding.UTF8.GetBytes(random.Next(2) == 0 ? "alt [" + random.Next(100).ToString(CultureInfo.InvariantCulture) + "]" : ""), Encoding.UTF8.GetBytes("https://example.com/i" + random.Next(100).ToString(CultureInfo.InvariantCulture) + ".png"));
                    break;
                case 8 when buffer.ItemCount > 3 && random.Next(3) == 0:
                    int piece = MarkdownBlockWriter.ChoosePieceItems(buffer, itemCapReached: false);
                    buffer.RemovePrefix(piece);
                    break;
            }
        }

        return buffer;
    }

    // Writes the buffer as one paragraph and returns the Markdown. The writer empties the buffer.
    private static string Render(InlineBuffer buffer)
    {
        var sink = new ArrayBufferWriter<byte>();
        using var gate = new OutputGate(long.MaxValue, new FixedNotice("> notice\n"u8.ToArray()));
        gate.Attach(sink);
        using var writer = new MarkdownBlockWriter(gate);
        Assert.True(writer.WriteParagraphEnd(buffer, new ParagraphInfo(0)));
        gate.Finish();
        return Encoding.UTF8.GetString(sink.WrittenSpan);
    }

    private static string Describe(InlineBuffer buffer)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"text={Convert.ToHexString(buffer.Text)};aux={Convert.ToHexString(buffer.Aux)};");
        foreach (InlineItem item in buffer.Items)
        {
            text.Append(CultureInfo.InvariantCulture, $"[{item.Start},{item.Length},{item.AuxStart},{item.AuxLength},{item.Kind},{(int)item.Style},{item.Flags}]");
        }

        foreach (AnchorMark anchor in buffer.Anchors)
        {
            text.Append(CultureInfo.InvariantCulture, $"<{anchor}>");
        }

        text.Append(CultureInfo.InvariantCulture, $"link={buffer.LinkOpen};continued={buffer.HasContinuedLink}");
        if (buffer.HasContinuedLink)
        {
            text.Append(CultureInfo.InvariantCulture, $":{Convert.ToHexString(buffer.ContinuedDestination)}:{buffer.ContinuedFlags}");
        }

        text.Append(CultureInfo.InvariantCulture, $";totals={buffer.TotalTextBytes}/{buffer.TotalItemAppends}/{buffer.TotalAuxBytes}");
        return text.ToString();
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 400)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void MoveTo_OutAndBack_GivesTheSameStateAndTheSameRenderingAsNeverMoving(int seed)
    {
        using InlineBuffer reference = Build(seed);
        using InlineBuffer moved = Build(seed);
        using var stash = new InlineBuffer(Capacity, Items);
        using var back = new InlineBuffer(Capacity, Items);
        string expectedState = Describe(reference);

        moved.MoveTo(stash);
        Assert.Equal(0, moved.TextLength);
        Assert.Equal(0, moved.ItemCount);
        Assert.Equal(0, moved.AnchorCount);
        Assert.False(moved.LinkOpen);
        Assert.False(moved.HasContinuedLink);
        Assert.Equal(0, moved.TotalTextBytes);
        Assert.Equal(expectedState, Describe(stash));

        stash.MoveTo(back);
        Assert.Equal(expectedState, Describe(back));
        Assert.Equal(Render(reference), Render(back));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void MoveTo_RenderingTheStash_GivesTheRenderingOfTheSource(int seed)
    {
        using InlineBuffer reference = Build(seed);
        using InlineBuffer source = Build(seed);
        using var stash = new InlineBuffer(Capacity, Items);

        source.MoveTo(stash);

        Assert.Equal(Render(reference), Render(stash));
    }

    [Fact]
    public void MoveTo_IntoABufferWithContent_ReplacesThatContent()
    {
        using InlineBuffer source = Build(7);
        using InlineBuffer destination = Build(11);
        using InlineBuffer reference = Build(7);

        source.MoveTo(destination);

        Assert.Equal(Describe(reference), Describe(destination));
    }

    [Fact]
    public void MoveTo_ContentLargerThanTheDestination_ThrowsAndKeepsTheSource()
    {
        using var source = new InlineBuffer(Capacity, Items);
        source.AppendText(new byte[200].Select(static _ => (byte)'a').ToArray(), EmphasisStyle.None, out _);
        using var small = new InlineBuffer(64, InlineBuffer.MinItemCapacity);

        Assert.Throws<InvalidOperationException>(() => source.MoveTo(small));
        Assert.Equal(200, source.TextLength);
    }

    [Fact]
    public void Totals_CountWhatWasAppendedAndStartAtZeroAfterClear()
    {
        using var buffer = new InlineBuffer(Capacity, Items);
        buffer.AppendText("abc"u8, EmphasisStyle.Bold, out _);
        buffer.AppendText("def"u8, EmphasisStyle.Bold, out _);
        buffer.AppendText("g"u8, EmphasisStyle.None, out _);
        buffer.AppendBreak();
        buffer.AppendLinkStart("https://example.com"u8, InlineFlags.None);
        buffer.AppendLinkEnd();
        buffer.AppendAnchor("name"u8);
        buffer.AppendCheckbox(isChecked: true);

        Assert.Equal(7, buffer.TotalTextBytes);

        // The bold text extends one item. The others are the plain text, the break, the link start, the link end and the check box.
        Assert.Equal(6, buffer.TotalItemAppends);
        Assert.Equal("https://example.com".Length + "name".Length, buffer.TotalAuxBytes);

        buffer.Clear();

        Assert.Equal(0, buffer.TotalTextBytes);
        Assert.Equal(0, buffer.TotalItemAppends);
        Assert.Equal(0, buffer.TotalAuxBytes);
    }

    // Writes paragraphs the way the reader does: append, and when the buffer is full write the complete part as a piece and go on.
    private static (int Text, int Items, int Aux) CountsAfterAppending(int capacity)
    {
        using var buffer = new InlineBuffer(capacity, InlineBuffer.MaxItems);
        var random = new Random(5);
        for (int i = 0; i < 600; i++)
        {
            ReadOnlySpan<byte> chunk = Encoding.UTF8.GetBytes(s_words[random.Next(s_words.Length)] + " ");
            EmphasisStyle style = s_styles[(i / 4) % s_styles.Length];
            while (!chunk.IsEmpty)
            {
                int stored = buffer.AppendText(chunk, style, out bool itemCapReached);
                chunk = chunk[stored..];
                if (!chunk.IsEmpty)
                {
                    int piece = MarkdownBlockWriter.ChoosePieceItems(buffer, itemCapReached);
                    buffer.RemovePrefix(piece);
                }
            }
        }

        return (buffer.TotalTextBytes, buffer.TotalItemAppends, buffer.TotalAuxBytes);
    }

    [Fact]
    public void Totals_DoNotDependOnTheCapacityOfTheBuffer()
    {
        (int text, int items, int aux) small = CountsAfterAppending(64);
        (int text, int items, int aux) large = CountsAfterAppending(64 * 1024);

        Assert.Equal(large, small);
        Assert.True(large.text > 64 * 4, "The text must be many times the small capacity.");
    }
}
