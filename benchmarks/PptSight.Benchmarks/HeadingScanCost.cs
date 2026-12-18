using System.Diagnostics;
using System.Globalization;
using PptSight.Internal.Package;
using PptSight.Internal.Slides;

namespace PptSight.Benchmarks;

/// <summary>
/// Measures what the heading prescan costs. For each file the driver times one whole conversion and one pass of
/// <see cref="HeadingScanner"/> over every slide, the same work that the conversion does before it renders a slide.
/// The scan time minus the time to open the package is the cost that the conversion would not pay without the prescan. The driver also counts the bytes that the scan inflates
/// against the bytes of the slide parts. Usage: <c>--heading-scan LIST [--passes 5]</c>, where LIST has one path on each line.
/// The output has counts and rates only.
/// </summary>
internal static class HeadingScanCost
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public static int Run(string[] args)
    {
        string[] files = [.. File.ReadAllLines(args[0]).Where(l => l.Length > 0)];
        int passes = args.Length > 2 && string.Equals(args[1], "--passes", StringComparison.Ordinal) ? int.Parse(args[2], Culture) : 5;
        var writer = new DiscardingBufferWriter();
        long convertTicks = 0, scanTicks = 0, openTicks = 0, scanBytes = 0, slideBytes = 0;
        int decks = 0, slides = 0, untitled = 0, skipped = 0;
        long untitledScanBytes = 0, untitledSlideBytes = 0;

        foreach (string path in files)
        {
            try
            {
                double convert = Median(passes, () =>
                {
                    using PptxDocument document = PptxDocument.Open(path);
                    document.ConvertToMarkdown(writer);
                });
                Counts counts = null!;
                double scan = Median(passes, () => counts = ScanAll(path, scanSlides: true));
                double open = Median(passes, () => ScanAll(path, scanSlides: false));
                openTicks += (long)open;
                convertTicks += (long)convert;
                scanTicks += (long)scan;
                scanBytes += counts.ScanBytes;
                slideBytes += counts.SlideBytes;
                untitledScanBytes += counts.UntitledScanBytes;
                untitledSlideBytes += counts.UntitledSlideBytes;
                slides += counts.Slides;
                untitled += counts.Untitled;
                decks++;
            }
            catch (Exception ex) when (ex is PptSightException or IOException or InvalidDataException)
            {
                skipped++;
            }
        }

        double toMs = 1000.0 / Stopwatch.Frequency;
        Console.WriteLine(string.Create(Culture, $"decks={decks} skipped={skipped} slides={slides} untitled-slides={untitled} passes={passes}"));
        Console.WriteLine(string.Create(Culture, $"convert total {convertTicks * toMs:F1} ms; package open {openTicks * toMs:F1} ms; open and heading scan {scanTicks * toMs:F1} ms; prescan alone {(scanTicks - openTicks) * toMs:F1} ms = {100.0 * (scanTicks - openTicks) / convertTicks:F1} % of convert"));
        Console.WriteLine(string.Create(Culture, $"slide XML {slideBytes / 1e6:F1} MB; inflated by the scan {scanBytes / 1e6:F1} MB ({100.0 * scanBytes / slideBytes:F1} % of slide XML)"));
        Console.WriteLine(string.Create(Culture, $"untitled slides: slide XML {untitledSlideBytes / 1e6:F1} MB; inflated by the scan {untitledScanBytes / 1e6:F1} MB ({100.0 * untitledScanBytes / Math.Max(1, untitledSlideBytes):F1} %)"));
        return 0;
    }

    private sealed record Counts(int Slides, int Untitled, long ScanBytes, long SlideBytes, long UntitledScanBytes, long UntitledSlideBytes);

    private static Counts ScanAll(string path, bool scanSlides)
    {
        using PptxPackage package = PptxPackage.Open(path);
        if (!scanSlides)
        {
            return new Counts(0, 0, 0, 0, 0, 0);
        }

        var budget = new InflateBudget(package.Limits.MaxInflateBytes);
        using var scanner = new HeadingScanner(package, budget, new LayoutCache(package, budget));
        int slides = 0, untitled = 0;
        long scanBytes = 0, slideBytes = 0, untitledScan = 0, untitledSlide = 0;
        foreach (SlideEntry slide in package.Presentation.Slides.ToArray())
        {
            HeadingScan scan = scanner.Scan(slide, stopIfHidden: false);
            long size = slide.EntryIndex < 0 ? 0 : package.Archive.Entries[slide.EntryIndex].Length;
            slides++;
            scanBytes += scanner.InflatedBytes;
            slideBytes += size;
            if (!scan.HasTitle)
            {
                untitled++;
                untitledScan += scanner.InflatedBytes;
                untitledSlide += size;
            }
        }

        return new Counts(slides, untitled, scanBytes, slideBytes, untitledScan, untitledSlide);
    }

    // Returns the median time of the action in Stopwatch ticks, after one untimed call.
    private static double Median(int passes, Action action)
    {
        action();
        var ticks = new long[passes];
        for (int i = 0; i < passes; i++)
        {
            long start = Stopwatch.GetTimestamp();
            action();
            ticks[i] = Stopwatch.GetTimestamp() - start;
        }

        Array.Sort(ticks);
        return ticks[passes / 2];
    }
}
