using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace PptSight.Tests;

/// <summary>
/// For every deck of a list, every image link that a conversion writes for a part resolves through <see cref="PptxDocument.TryGetImage"/>, and
/// <see cref="PptxDocument.CopyImageTo"/> copies the image with the length that the image declares. The test runs only when
/// <c>PPTSIGHT_PROPERTY_LIST</c> names a text file with one deck path per line, relative to <c>PPTSIGHT_PROPERTY_ROOT</c>
/// (default <c>~/.cache/sight-corpus/pptx</c>). <c>PPTSIGHT_PROPERTY_REPORT</c> names a file for the summary and the failures.
/// </summary>
public sealed partial class ImageCorpusPropertyTests
{
    private const string BaseUrl = "https://image.test/";

    [GeneratedRegex(@"!\[(?:\\.|[^\]\\\n])*\]\((<[^>\n]*>|[^)\s]*)\)", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex ImageLink();

    [Fact]
    public void Corpus_EveryImageLinkOfTheOutputResolvesAndCopiesWithItsDeclaredLength()
    {
        string? list = Environment.GetEnvironmentVariable("PPTSIGHT_PROPERTY_LIST");
        Assert.SkipWhen(string.IsNullOrEmpty(list), "Set PPTSIGHT_PROPERTY_LIST to run the corpus properties.");
        string root = Environment.GetEnvironmentVariable("PPTSIGHT_PROPERTY_ROOT")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "sight-corpus", "pptx");
        string[] paths = [.. File.ReadAllLines(list!).Where(static line => line.Length > 0).Select(line => Path.Combine(root, line))];
        var failures = new ConcurrentBag<string>();
        var damaged = new ConcurrentBag<string>();
        int checkedDecks = 0;
        int skipped = 0;
        long links = 0;
        long images = 0;

        Parallel.ForEach(paths, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, path =>
        {
            PptxDocument document;
            try
            {
                document = PptxDocument.Open(path);
            }
            catch (PptSightException ex) when (ex.Kind != PptSightErrorKind.InternalError)
            {
                Interlocked.Increment(ref skipped);
                return;
            }

            try
            {
                using PptxDocument opened = document;
                string markdown;
                try
                {
                    markdown = document.ConvertToString(new PptxMarkdownOptions { ImageBaseUrl = BaseUrl, IncludeNotes = true });
                }
                catch (PptSightException ex) when (ex.Kind != PptSightErrorKind.InternalError)
                {
                    // A deck that does not convert in full writes no complete list of links to check.
                    Interlocked.Increment(ref skipped);
                    return;
                }

                Interlocked.Add(ref images, document.GetImages().Count);
                foreach (Match match in ImageLink().Matches(markdown))
                {
                    if (PartOf(match.Groups[1].Value) is not { } part)
                    {
                        continue;
                    }

                    Interlocked.Increment(ref links);
                    if (!document.TryGetImage(part, out PptxImage? image))
                    {
                        failures.Add($"{path}: the link {part} is not an image of the list");
                        continue;
                    }

                    using var output = new MemoryStream();
                    try
                    {
                        long written = document.CopyImageTo(image, output, maxBytes: long.MaxValue);
                        if (written != image.Length || output.Length != image.Length)
                        {
                            failures.Add($"{path}: {part} copied {written} bytes, declared {image.Length}");
                        }
                    }
                    catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
                    {
                        // An entry whose bytes do not match its zip directory is a damaged deck, and the copy reports it as such. The
                        // corpus holds a few; check each with another zip reader.
                        damaged.Add($"{path}: {part}: {ex.Message}");
                    }
                }

                Interlocked.Increment(ref checkedDecks);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                failures.Add($"{path}: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
            }
        });

        string summary = string.Create(CultureInfo.InvariantCulture, $"Image links: {checkedDecks} decks checked, {skipped} not converted in full, {links} part links, {images} listed images, {damaged.Count} damaged entries, {failures.Count} failed.");
        TestContext.Current.SendDiagnosticMessage(summary);
        if (Environment.GetEnvironmentVariable("PPTSIGHT_PROPERTY_REPORT") is { Length: > 0 } report)
        {
            File.WriteAllLines(report, [summary, .. failures.Order(StringComparer.Ordinal), .. damaged.Order(StringComparer.Ordinal).Select(static line => "damaged: " + line)]);
        }

        Assert.True(failures.IsEmpty, string.Join('\n', failures.Order(StringComparer.Ordinal)));
    }

    // The part text of a destination that has the base URL (an internal part), in the form that TryGetImage takes, or null for an external target.
    private static string? PartOf(string destination)
    {
        bool wrapped = destination.StartsWith('<');
        string inner = wrapped ? destination[1..^1] : destination;
        if (!inner.StartsWith(BaseUrl, StringComparison.Ordinal))
        {
            return null;
        }

        string part = inner[BaseUrl.Length..];
        return wrapped ? "<" + part + ">" : part;
    }
}
