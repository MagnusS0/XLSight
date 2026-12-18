using System.Diagnostics;
using System.Globalization;

namespace PptSight.Benchmarks;

/// <summary>
/// Converts decks on many threads at once and reports the peak resident set size (<c>VmHWM</c> in <c>/proc/self/status</c>).
/// Usage: <c>--rss [--parallel 64] [--rounds 3]</c>. The decks are the paths in <c>PPTSIGHT_BENCH_PPTX</c>. Worker <c>i</c> converts
/// deck <c>(i + round) % n</c> in each round. A <see cref="PptSightException"/> is counted, and any other exception is a failure.
/// </summary>
internal static class RssDriver
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public static int Run(string[] args)
    {
        int parallel = int.Parse(Option(args, "--parallel", "64"), Culture);
        int rounds = int.Parse(Option(args, "--rounds", "3"), Culture);
        string[] decks = [.. BenchEnvironment.Paths(BenchEnvironment.RealDecks).Where(File.Exists)];
        if (decks.Length == 0)
        {
            Console.Error.WriteLine($"No decks: set {BenchEnvironment.RealDecks}.");
            return 2;
        }

        long converted = 0, typedErrors = 0, failures = 0, bytes = 0;
        using var barrier = new Barrier(parallel);
        var sw = Stopwatch.StartNew();
        Thread[] workers = [.. Enumerable.Range(0, parallel).Select(worker => new Thread(() =>
        {
            var writer = new DiscardingBufferWriter();
            barrier.SignalAndWait();
            for (int round = 0; round < rounds; round++)
            {
                try
                {
                    using PptxDocument document = PptxDocument.Open(decks[(worker + round) % decks.Length]);
                    Interlocked.Add(ref bytes, document.ConvertToMarkdown(writer).BytesWritten);
                    Interlocked.Increment(ref converted);
                }
                catch (PptSightException)
                {
                    Interlocked.Increment(ref typedErrors);
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref failures);
                    Console.Error.WriteLine(ex.GetType().Name);
                }
            }
        }))];

        foreach (Thread worker in workers)
        {
            worker.Start();
        }

        foreach (Thread worker in workers)
        {
            worker.Join();
        }

        sw.Stop();
        Console.WriteLine(string.Create(Culture, $"decks={decks.Length} parallel={parallel} rounds={rounds}"));
        Console.WriteLine(string.Create(Culture, $"peak RSS (VmHWM): {ReadStatusKb("VmHWM") / 1024.0:F0} MB"));
        Console.WriteLine(string.Create(Culture, $"conversions ok={converted} typed-errors={typedErrors} unexpected-failures={failures}; wall {sw.Elapsed.TotalSeconds:F2} s; markdown {bytes / 1e6:F1} MB"));
        return failures == 0 ? 0 : 1;
    }

    private static string Option(string[] args, string name, string fallback)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
    }

    private static long ReadStatusKb(string key)
    {
        foreach (string line in File.ReadLines("/proc/self/status"))
        {
            if (line.StartsWith(key + ":", StringComparison.Ordinal))
            {
                return long.Parse(line.AsSpan(key.Length + 1).Trim(" \tkB"), Culture);
            }
        }

        return 0;
    }
}
