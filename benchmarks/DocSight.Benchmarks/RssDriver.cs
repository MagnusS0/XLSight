using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace DocSight.Benchmarks;

/// <summary>
/// Runs many conversions at once on dedicated threads and reports peak resident set size.
/// Usage: <c>--rss [--parallel 64] [--rounds 3] [--set real|abuse|mixed]</c>. Reads the
/// <c>DOCSIGHT_BENCH_DOCX</c> and <c>DOCSIGHT_BENCH_ABUSE</c> variables. Peak RSS is VmHWM from
/// <c>/proc/self/status</c>. A <see cref="DocSightException"/> on an abuse fixture is expected; anything else is a failure.
/// </summary>
internal static class RssDriver
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private sealed record Work(string Path, bool IsAbuse, long XmlBytes);

    private sealed class Stats
    {
        public readonly ConcurrentDictionary<DocSightErrorKind, int> Kinds = new();
        public readonly ConcurrentQueue<string> Notes = new();
        public long Converted;
        public long MarkdownBytes;
        public long XmlBytes;
        public int Failures;
        public int Expected;
        public int AbuseCompleted;
    }

    public static int Run(string[] args)
    {
        int parallel = int.Parse(Option(args, "--parallel", "64"), Culture);
        int rounds = int.Parse(Option(args, "--rounds", "3"), Culture);
        string set = Option(args, "--set", "real");

        Work[] work = LoadWork(set);
        if (work.Length == 0)
        {
            Console.Error.WriteLine($"No documents: set {BenchEnvironment.RealDocuments} and {BenchEnvironment.AbuseDocuments}.");
            return 2;
        }

        long peakSampled = 0;
        using var stop = new CancellationTokenSource();
        var sampler = new Thread(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                peakSampled = Math.Max(peakSampled, ReadStatusKb("VmRSS"));
                Thread.Sleep(20);
            }
        }) { IsBackground = true };
        sampler.Start();

        var stats = new Stats();
        TimeSpan elapsed = RunWorkers(work, parallel, rounds, stats);
        stop.Cancel();
        sampler.Join();

        Report(set, parallel, rounds, work.Length, stats, elapsed, peakSampled);
        return stats.Failures == 0 ? 0 : 1;
    }

    private static Work[] LoadWork(string set)
    {
        Work[] real = [.. BenchEnvironment.Paths(BenchEnvironment.RealDocuments).Where(File.Exists)
            .Select(p => new Work(p, false, DocFixture.XmlLength(p)))];
        Work[] abuse = [.. BenchEnvironment.Paths(BenchEnvironment.AbuseDocuments).Where(File.Exists)
            .Select(p => new Work(p, true, 0))];
        return set switch
        {
            "real" => real,
            "abuse" => abuse,
            _ => [.. real, .. abuse],
        };
    }

    private static TimeSpan RunWorkers(Work[] work, int parallel, int rounds, Stats stats)
    {
        using var barrier = new Barrier(parallel);
        var sw = new Stopwatch();
        Thread[] workers = [.. Enumerable.Range(0, parallel).Select(worker => new Thread(() =>
        {
            var writer = new DiscardingBufferWriter();
            barrier.SignalAndWait();
            if (worker == 0)
            {
                sw.Start();
            }

            for (int round = 0; round < rounds; round++)
            {
                ConvertOne(work[(worker + round) % work.Length], writer, stats);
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
        return sw.Elapsed;
    }

    private static void ConvertOne(Work item, DiscardingBufferWriter writer, Stats stats)
    {
        string name = Path.GetFileName(item.Path);
        try
        {
            DocxMarkdownResult result;
            using (DocxDocument document = DocxDocument.Open(item.Path))
            {
                result = document.ConvertToMarkdown(writer);
            }

            Interlocked.Add(ref stats.MarkdownBytes, result.BytesWritten);
            Interlocked.Add(ref stats.XmlBytes, item.XmlBytes);
            Interlocked.Increment(ref stats.Converted);
            if (item.IsAbuse)
            {
                Interlocked.Increment(ref stats.AbuseCompleted);
            }
        }
        catch (DocSightException ex) when (item.IsAbuse)
        {
            Interlocked.Increment(ref stats.Expected);
            stats.Kinds.AddOrUpdate(ex.Kind, 1, (_, n) => n + 1);
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref stats.Failures);
            stats.Notes.Enqueue($"{name}: {ex.GetType().Name} {ex.Message}");
        }
    }

    private static void Report(string set, int parallel, int rounds, int documents, Stats stats, TimeSpan elapsed, long peakSampled)
    {
        double seconds = elapsed.TotalSeconds;
        Console.WriteLine(string.Create(Culture, $"set={set} parallel={parallel} rounds={rounds} documents={documents}"));
        Console.WriteLine(string.Create(Culture, $"gc: server={System.Runtime.GCSettings.IsServerGC} gen0={GC.CollectionCount(0)} gen1={GC.CollectionCount(1)} gen2={GC.CollectionCount(2)}"));
        Console.WriteLine(string.Create(Culture, $"peak RSS (VmHWM): {ReadStatusKb("VmHWM") / 1024.0:F0} MB; sampled max VmRSS: {peakSampled / 1024.0:F0} MB"));
        Console.WriteLine(string.Create(Culture, $"conversions ok={stats.Converted} (abuse fixtures that converted without error: {stats.AbuseCompleted}) expected-errors={stats.Expected} unexpected-failures={stats.Failures}"));
        foreach ((DocSightErrorKind kind, int n) in stats.Kinds)
        {
            Console.WriteLine(string.Create(Culture, $"  expected {kind}: {n}"));
        }

        foreach (string note in stats.Notes.Take(5))
        {
            Console.WriteLine($"  failure: {note}");
        }

        Console.WriteLine(string.Create(Culture, $"wall {seconds:F2} s; {(stats.Converted + stats.Expected) / seconds:F1} conversions/s; document.xml {stats.XmlBytes / 1e6 / seconds:F0} MB/s; markdown {stats.MarkdownBytes / 1e6 / seconds:F0} MB/s"));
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
