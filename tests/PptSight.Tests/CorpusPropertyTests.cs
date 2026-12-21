using System.Collections.Concurrent;
using System.Globalization;
using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

/// <summary>
/// The properties of <see cref="DeckProperties"/> over a list of decks. The test runs only when <c>PPTSIGHT_PROPERTY_LIST</c> names a text file
/// with one deck path per line, relative to <c>PPTSIGHT_PROPERTY_ROOT</c> (default <c>~/.cache/sight-corpus/pptx</c>). <c>PPTSIGHT_PROPERTY_REPORT</c> names a file for the summary and the failures. CI sets none of them, so the test skips.
/// </summary>
public sealed class CorpusPropertyTests
{
    private const long SmallDeckBytes = 1024 * 1024;

    [Fact]
    public void Corpus_DecksHaveTheSliceReadSizeAndConcurrencyProperties()
    {
        string? list = Environment.GetEnvironmentVariable("PPTSIGHT_PROPERTY_LIST");
        Assert.SkipWhen(string.IsNullOrEmpty(list), "Set PPTSIGHT_PROPERTY_LIST to run the corpus properties.");
        string root = Environment.GetEnvironmentVariable("PPTSIGHT_PROPERTY_ROOT")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "sight-corpus", "pptx");
        string[] paths = [.. File.ReadAllLines(list!).Where(static line => line.Length > 0).Select(line => Path.Combine(root, line))];
        var failures = new ConcurrentBag<string>();
        int checkedDecks = 0;
        int skipped = 0;

        Parallel.ForEach(paths, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, path =>
        {
            byte[] bytes;
            string? full;
            try
            {
                bytes = File.ReadAllBytes(path);
                full = Convert(bytes);
            }
            catch (PptSightException)
            {
                // A deck that does not convert in full has no properties to check: the slice property needs a full output.
                Interlocked.Increment(ref skipped);
                return;
            }

            try
            {
                DeckProperties.AssertSlicesAreSlicesOfTheFullOutput(bytes);
                DeckProperties.AssertOutlineMatchesTheHeadings(bytes, full);
                DeckProperties.AssertReadSizeDoesNotChangeTheOutput(bytes, includeOneByteReads: bytes.Length <= SmallDeckBytes);
                DeckProperties.AssertLayoutCacheSizeDoesNotChangeTheOutput(bytes);
                DeckProperties.AssertParallelConversionsAgree(path, parallel: 4);
                Interlocked.Increment(ref checkedDecks);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                failures.Add($"{path}: {ex.GetType().Name}: {FirstLine(ex.Message)} (full output {full.Length} chars)");
            }
        });

        string summary = string.Create(CultureInfo.InvariantCulture, $"Corpus properties: {checkedDecks} decks checked, {skipped} not converted in full, {failures.Count} failed.");
        TestContext.Current.SendDiagnosticMessage(summary);
        if (Environment.GetEnvironmentVariable("PPTSIGHT_PROPERTY_REPORT") is { Length: > 0 } report)
        {
            File.WriteAllLines(report, [summary, .. failures.Order(StringComparer.Ordinal)]);
        }

        Assert.True(failures.IsEmpty, string.Join('\n', failures.Order(StringComparer.Ordinal)));
    }

    private static string Convert(byte[] bytes)
    {
        using PptxDocument document = PptxDocument.Open(new MemoryStream(bytes));
        return document.ConvertToString();
    }

    private static string FirstLine(string text) => text.Split('\n')[0];
}
