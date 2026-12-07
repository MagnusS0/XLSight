using System.Diagnostics;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// The escaper decides once for each run of identical delimiters, so a run of 60,000 bytes (what one paragraph buffer of 64 KiB holds) costs a linear scan
// (MD-LIM-02). A quadratic scan would take 16 times as long for a run that is 4 times as long.
public sealed class EscapingAbuseTests
{
    private const int ShortRun = 15_000;
    private const int LongRun = 60_000;
    private const int Paragraphs = 2;
    private const int Attempts = 5;

    [Theory]
    [InlineData('*', false)]
    [InlineData('_', false)]
    [InlineData('~', false)]
    [InlineData('`', false)]
    [InlineData('*', true)]
    [InlineData('_', true)]
    [InlineData('~', true)]
    [InlineData('`', true)]
    public void MD_LIM_02_RunOfDelimitersCostsTimeInProportionToItsLength(char delimiter, bool inTableCell)
    {
        byte[] shortRun = Docx(Body(delimiter, ShortRun, inTableCell));
        byte[] longRun = Docx(Body(delimiter, LongRun, inTableCell));
        _ = Convert(shortRun);
        _ = Convert(longRun);

        double shortTime = Fastest(shortRun);
        double longTime = Fastest(longRun);

        // The input is 4 times as long, so a linear scan takes about 4 times as long; the margin is for timer noise on a short run.
        Assert.True(longTime < 8 * Math.Max(shortTime, 1.0), $"{ShortRun} bytes: {shortTime:F1} ms, {LongRun} bytes: {longTime:F1} ms");
        Assert.True(longTime < 2000, $"{LongRun} bytes took {longTime:F1} ms");
    }

    private static string Body(char delimiter, int run, bool inTableCell)
    {
        string text = "a" + new string(delimiter, run) + "a";
        string paragraphs = string.Concat(Enumerable.Repeat(P(R(text)), Paragraphs));
        return inTableCell ? Table(1, Tr(Tc(paragraphs))) : paragraphs;
    }

    private static double Fastest(byte[] docx)
    {
        double best = double.MaxValue;
        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            long start = Stopwatch.GetTimestamp();
            _ = Convert(docx);
            best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        return best;
    }
}
