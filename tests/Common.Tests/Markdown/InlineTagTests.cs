using System.Buffers;
using System.Text;
using Sight.Common.Markdown;
using Xunit;

namespace Sight.Common.Tests.Markdown;

public sealed class InlineTagTests
{
    private static string Render(Action<InlineBuffer> fill)
    {
        var sink = new ArrayBufferWriter<byte>();
        using var gate = new OutputGate(long.MaxValue, new FixedNotice("> notice\n"u8.ToArray()));
        using var writer = new MarkdownBlockWriter(gate);
        using var buffer = new InlineBuffer(4096);
        gate.Attach(sink);
        fill(buffer);
        Assert.True(writer.WriteParagraphEnd(buffer, new ParagraphInfo(0)));
        gate.Finish();
        return Encoding.UTF8.GetString(sink.WrittenSpan);
    }

    private static void Text(InlineBuffer buffer, string text, EmphasisStyle style = EmphasisStyle.None) =>
        buffer.AppendText(Encoding.UTF8.GetBytes(text), style, out _);

    [Fact]
    public void TagsAreWrittenAroundTheirText()
    {
        string markdown = Render(buffer =>
        {
            Text(buffer, "E = mc");
            buffer.AppendTag(HtmlTag.SuperscriptStart);
            Text(buffer, "2");
            buffer.AppendTag(HtmlTag.SuperscriptEnd);
            Text(buffer, " and H");
            buffer.AppendTag(HtmlTag.SubscriptStart);
            Text(buffer, "2");
            buffer.AppendTag(HtmlTag.SubscriptEnd);
            Text(buffer, "O");
        });

        Assert.Equal("E = mc<sup>2</sup> and H<sub>2</sub>O\n", markdown);
    }

    [Fact]
    public void TextInsideATagCanBeBoldAndTheMarkersStayOutsideTheTag()
    {
        string markdown = Render(buffer =>
        {
            Text(buffer, "x");
            buffer.AppendTag(HtmlTag.SuperscriptStart);
            Text(buffer, "n", EmphasisStyle.Bold);
            buffer.AppendTag(HtmlTag.SuperscriptEnd);
        });

        Assert.Equal("x<sup>**n**</sup>\n", markdown);
    }

    [Fact]
    public void TextAfterATagAtTheStartOfALineIsNotTreatedAsTheStartOfABlock()
    {
        string markdown = Render(buffer =>
        {
            buffer.AppendTag(HtmlTag.SuperscriptStart);
            Text(buffer, "1");
            buffer.AppendTag(HtmlTag.SuperscriptEnd);
            Text(buffer, ". First");
        });

        Assert.Equal("<sup>1</sup>. First\n", markdown);
    }
}
