using System.Buffers;
using System.Text;
using DocSight.Internal.Markdown;
using Xunit;

namespace DocSight.Tests.Markdown;

// The closing sequence that the gate reserves for a streamed code block (MD-DOC-06, MD-BLK-12).
public sealed class OutputGateClosingTests
{
    private static readonly byte[] s_fence = "```\n"u8.ToArray();
    private static readonly byte[] s_tildes = "~~~\n"u8.ToArray();

    private static readonly string s_pad = new('x', 50);

    private static string Notice(long limit) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"> **[DocSight: output truncated at {limit} bytes]**\n");

    private static (string Output, OutputGate Gate) Run(long maxBytes, Action<OutputGate> script, bool closeOpenConstructs = false)
    {
        var sink = new ArrayBufferWriter<byte>();
        using var gate = new OutputGate(maxBytes, observer: null);
        gate.Attach(sink);
        script(gate);
        gate.Finish(closeOpenConstructs);
        return (Encoding.UTF8.GetString(sink.WrittenSpan), gate);
    }

    private static void Submit(OutputGate gate, string unit, byte[]? closing, bool endsLine = true)
    {
        gate.SetClosing(closing);
        gate.Submit(Encoding.UTF8.GetBytes(unit), endsLine, block: null);
    }

    [Fact]
    public void MD_DOC_06_CutInsideAFenceWritesTheClosingSequenceBeforeTheNotice()
    {
        bool seen = false;
        for (long limit = 0; limit < 500; limit++)
        {
            (string output, OutputGate gate) = Run(limit, g =>
            {
                Submit(g, "```\nfirst\n", s_fence);
                Submit(g, s_pad + "\n", s_fence);
                Submit(g, s_pad + "\n", s_fence);
                Submit(g, "```\n", null);
            });

            Assert.True(output.Length <= limit, $"limit {limit}");
            if (gate.Truncated && output.StartsWith("```\nfirst\n", StringComparison.Ordinal))
            {
                Assert.Contains("```\n\n> **[DocSight: output truncated", output, StringComparison.Ordinal);
                seen = true;
            }
        }

        Assert.True(seen);
    }

    [Fact]
    public void MD_DOC_06_ClosingSequenceUsesTheExpandedLengthAndTheLinePrefix()
    {
        // With the prefix "[^1]: " and the indent 4 the closing line is "    ```\n" (8 bytes).
        bool seen = false;
        for (long limit = 0; limit < 500; limit++)
        {
            (string output, OutputGate gate) = Run(limit, g =>
            {
                g.BeginLinePrefix("[^1]: "u8, indent: 4);
                Submit(g, "```\n", s_fence);
                Submit(g, "alpha\n" + s_pad + "\n", s_fence);
                Submit(g, "gamma\n" + s_pad + "\n", s_fence);
                Submit(g, "```\n", null);
                g.EndLinePrefix();
            });

            Assert.True(output.Length <= limit, $"limit {limit}");
            if (gate.Truncated && output.Contains("[^1]: ```", StringComparison.Ordinal))
            {
                Assert.EndsWith("\n    ```\n\n" + Notice(limit), output, StringComparison.Ordinal);
                seen = true;
            }
        }

        Assert.True(seen);
    }

    [Fact]
    public void MD_DOC_06_UnitThatEndsInTheMiddleOfALineGetsALineEndBeforeTheClosingSequence()
    {
        bool seen = false;
        for (long limit = 0; limit < 500; limit++)
        {
            (string output, OutputGate gate) = Run(limit, g =>
            {
                Submit(g, "```\nab", s_fence, endsLine: false);
                Submit(g, "cd" + s_pad + "\nef", s_fence, endsLine: false);
                Submit(g, "gh" + s_pad + "\n", s_fence);
                Submit(g, "```\n", null);
            });

            Assert.True(output.Length <= limit, $"limit {limit}");
            if (gate.Truncated && output.StartsWith("```\nab\n```\n\n>", StringComparison.Ordinal))
            {
                seen = true;
            }
        }

        Assert.True(seen);
    }

    [Fact]
    public void MD_DOC_06_ClosingSequenceOfAnEarlierUnitStaysWhenALaterUnitSwitchesTheFence()
    {
        bool seen = false;
        for (long limit = 0; limit < 500; limit++)
        {
            (string output, OutputGate gate) = Run(limit, g =>
            {
                Submit(g, "```\none\n", s_fence);
                Submit(g, "```\n\n~~~\n```\ntwo\n", s_tildes);
                Submit(g, s_pad + "\n", s_tildes);
                Submit(g, s_pad + "\n", s_tildes);
            });

            Assert.True(output.Length <= limit, $"limit {limit}");
            if (gate.Truncated && output.StartsWith("```\none\n```\n\n>", StringComparison.Ordinal))
            {
                seen = true;
            }

            if (gate.Truncated && output.StartsWith("```\none\n```\n\n~~~\n```\ntwo\n", StringComparison.Ordinal))
            {
                Assert.StartsWith("```\none\n```\n\n~~~\n```\ntwo\n~~~\n\n>", output, StringComparison.Ordinal);
            }
        }

        Assert.True(seen);
    }

    [Fact]
    public void MD_LIM_05_LimitErrorInAStreamedBlockWritesTheClosingSequence()
    {
        (string output, OutputGate gate) = Run(long.MaxValue, g =>
        {
            g.BeginLinePrefix("[^1]: "u8, indent: 4);
            Submit(g, "```\nline\n", s_fence);
        }, closeOpenConstructs: true);

        Assert.False(gate.Truncated);
        Assert.Equal("[^1]: ```\n    line\n    ```\n", output);
    }

    [Fact]
    public void MD_LIM_05_ClosingSequenceThatDoesNotFitDropsTheNewestUnit()
    {
        (string output, _) = Run(14, g =>
        {
            Submit(g, "```\n", s_fence);
            Submit(g, "abcdef\n", s_fence);
        }, closeOpenConstructs: true);

        Assert.Equal("```\n```\n", output);
    }

    [Fact]
    public void MD_BLK_12_ClosingSequenceLongerThanTheReserveIsRefused()
    {
        using var gate = new OutputGate(long.MaxValue, observer: null);

        Assert.Throws<ArgumentException>(() => gate.SetClosing(new byte[OutputGate.MaxClosingBytes + 1]));
    }
}
