using System.Buffers;
using System.Globalization;
using System.Text;
using Sight.Common.Markdown;
using Xunit;

namespace Sight.Common.Tests.Markdown;

public sealed class OutputGateNoticeTests
{
    private const string Unit = "aaaaaaaaa\n";

    // Reserves 30 bytes, writes "[cut at N]" and a line end, which is shorter.
    private sealed class TagNotice : NoticeFormatter
    {
        public override int MaxLength => 30;

        public override int Write(Span<byte> destination, long maxBytes, int unitTag) =>
            Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"[cut at {unitTag}]\n"), destination);
    }

    private static (string Output, OutputGate Gate) Run(long maxBytes, params int[] tags)
    {
        var sink = new ArrayBufferWriter<byte>();
        var gate = new OutputGate(maxBytes, new TagNotice());
        gate.Attach(sink);
        foreach (int tag in tags)
        {
            gate.SetUnitTag(tag);
            if (!gate.Submit(Encoding.UTF8.GetBytes(Unit), endsLine: true, startsBlock: true))
            {
                break;
            }
        }

        gate.Finish();
        return (Encoding.UTF8.GetString(sink.WrittenSpan), gate);
    }

    [Fact]
    public void NoticeNamesTheTagOfTheFirstDroppedUnit()
    {
        (string output, OutputGate gate) = Run(35, 1, 1, 2, 2);
        using (gate)
        {
            Assert.Equal("[cut at 1]\n", output);
            Assert.True(gate.Truncated);
            Assert.Equal(1, gate.CutTag);
        }
    }

    [Fact]
    public void NoticeNamesTheLaterTagWhenEarlierUnitsAreCommitted()
    {
        (string output, OutputGate gate) = Run(70, 1, 1, 2, 2, 3, 3, 4, 4);
        using (gate)
        {
            Assert.Equal(Unit + Unit + Unit + "\n[cut at 2]\n", output);
            Assert.Equal(2, gate.CutTag);
            Assert.Equal(2, gate.LastCommittedTag);
        }
    }

    [Fact]
    public void OutputThatFitsIsNotCutAndHasNoCutTag()
    {
        (string output, OutputGate gate) = Run(1000, 1, 2, 3);
        using (gate)
        {
            Assert.Equal(Unit + Unit + Unit, output);
            Assert.False(gate.Truncated);
            Assert.Equal(-1, gate.CutTag);
            Assert.Equal(3, gate.LastCommittedTag);
        }
    }

    [Fact]
    public void OutputNeverPassesTheLimitWhenTheNoticeIsShorterThanItsReservation()
    {
        for (long limit = 0; limit < 120; limit++)
        {
            (string output, OutputGate gate) = Run(limit, 7, 7, 8, 8, 9, 9);
            using (gate)
            {
                Assert.True(Encoding.UTF8.GetByteCount(output) <= limit, $"limit {limit}");
            }
        }
    }

    [Fact]
    public void FixedNoticeWritesItsText()
    {
        var sink = new ArrayBufferWriter<byte>();
        using var gate = new OutputGate(25, new FixedNotice("[end]\n"u8.ToArray()));
        gate.Attach(sink);
        gate.Submit(Encoding.UTF8.GetBytes(Unit), endsLine: true, startsBlock: true);
        gate.Submit(Encoding.UTF8.GetBytes(Unit), endsLine: true, startsBlock: true);
        gate.Submit(Encoding.UTF8.GetBytes(Unit), endsLine: true, startsBlock: true);
        gate.Finish();

        Assert.Equal(Unit + "\n[end]\n", Encoding.UTF8.GetString(sink.WrittenSpan));
    }
}
