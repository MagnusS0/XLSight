using System.Diagnostics;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// The escaper decides once for each run of identical delimiters, so a run of 60,000 bytes (what one paragraph buffer of 64 KiB holds) costs a linear scan
// (MD-LIM-02). The long run is 8 times as long as the short one, so a linear scan takes about 8 times as long and a quadratic scan about 64 times as long.
public sealed class EscapingAbuseTests
{
    private const int ShortRun = 7_500;
    private const int LongRun = 60_000;
    private const int Paragraphs = 2;
    private const int Attempts = 5;
    private const int Rounds = 3;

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

        // A load burst can slow one measurement and not the other. Each round therefore alternates the two documents and keeps the
        // fastest time of each. The threshold of 22 is near the geometric middle between 8 (linear) and 64 (quadratic). A quadratic
        // scan exceeds it in every round, so the test passes when any of up to three rounds stays under it. The 1 ms floor covers timer noise.
        string failure = "";
        for (int round = 0; round < Rounds; round++)
        {
            (double shortTime, double longTime) = Fastest(shortRun, longRun);
            Assert.True(longTime < 2000, $"{LongRun} bytes took {longTime:F1} ms");
            if (longTime < 22 * Math.Max(shortTime, 1.0))
            {
                return;
            }

            failure = $"{ShortRun} bytes: {shortTime:F1} ms, {LongRun} bytes: {longTime:F1} ms";
        }

        Assert.Fail($"The long run was not linear in {Rounds} rounds. Last round: {failure}");
    }

    private static string Body(char delimiter, int run, bool inTableCell)
    {
        string text = "a" + new string(delimiter, run) + "a";
        string paragraphs = string.Concat(Enumerable.Repeat(P(R(text)), Paragraphs));
        return inTableCell ? Table(1, Tr(Tc(paragraphs))) : paragraphs;
    }

    private static (double Short, double Long) Fastest(byte[] shortDocx, byte[] longDocx)
    {
        double bestShort = double.MaxValue;
        double bestLong = double.MaxValue;
        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            long start = Stopwatch.GetTimestamp();
            _ = Convert(shortDocx);
            bestShort = Math.Min(bestShort, Stopwatch.GetElapsedTime(start).TotalMilliseconds);

            start = Stopwatch.GetTimestamp();
            _ = Convert(longDocx);
            bestLong = Math.Min(bestLong, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        return (bestShort, bestLong);
    }
}
