using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using Xunit;

namespace DocSight.Tests.Styles;

/// <summary>
/// Builds the style table for every file of a local corpus. The corpus is not part of the repository, so
/// this test skips unless the <c>SIGHT_CORPUS</c> environment variable is <c>1</c> and the directory exists.
/// </summary>
public sealed class CorpusStyleTests
{
    private static readonly string s_corpusRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "sight-corpus", "docx");

    [Fact]
    public async Task ReadStyles_EveryCorpusFileGivesATableOrATypedError()
    {
        Assert.SkipUnless(
            string.Equals(Environment.GetEnvironmentVariable("SIGHT_CORPUS"), "1", StringComparison.Ordinal) && Directory.Exists(s_corpusRoot),
            "Set SIGHT_CORPUS=1 and provide ~/.cache/sight-corpus/docx to run corpus tests.");

        var outcomes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var unexpected = new List<string>();
        int tables = 0;
        int withStyles = 0;
        int incomplete = 0;
        int withCycles = 0;
        int withOverlongChains = 0;
        int withHeadingStyles = 0;
        int withDefaultParagraphStyle = 0;
        int maxStyles = 0;
        int headingStyles = 0;
        int cyclicStyles = 0;

        foreach (string path in Directory.EnumerateFiles(s_corpusRoot, "*.*", SearchOption.AllDirectories)
                     .Where(static p => p.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)))
        {
            string outcome;
            try
            {
                await using DocxPackage package = await DocxPackage.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken);
                StyleTable table = package.ReadStyles(package.ReadMainRelationships());
                tables++;
                withStyles += table.Count > 0 ? 1 : 0;
                incomplete += table.IsIncomplete ? 1 : 0;
                withCycles += table.CyclicStyleCount > 0 ? 1 : 0;
                withOverlongChains += table.OverlongChainCount > 0 ? 1 : 0;
                withHeadingStyles += table.HeadingStyleCount > 0 ? 1 : 0;
                withDefaultParagraphStyle += table.DefaultParagraphStyle >= 0 ? 1 : 0;
                maxStyles = Math.Max(maxStyles, table.Count);
                headingStyles += table.HeadingStyleCount;
                cyclicStyles += table.CyclicStyleCount;
                outcome = "Read";
            }
            catch (DocSightException ex)
            {
                outcome = ex.Kind.ToString();
            }
            catch (Exception ex)
            {
                outcome = "Unexpected";
                unexpected.Add($"{path}: {ex.GetType().Name}: {ex.Message}");
            }

            outcomes[outcome] = outcomes.GetValueOrDefault(outcome) + 1;
        }

        TestContext.Current.SendDiagnosticMessage("Corpus outcomes: " + string.Join(", ", outcomes.Select(o => $"{o.Key}={o.Value}")));
        TestContext.Current.SendDiagnosticMessage(
            $"Corpus style tables: tables={tables}, withStyles={withStyles}, incomplete={incomplete}, withCycles={withCycles} ({cyclicStyles} styles), "
            + $"withOverlongChains={withOverlongChains}, withHeadingStyles={withHeadingStyles} ({headingStyles} styles), "
            + $"withDefaultParagraphStyle={withDefaultParagraphStyle}, maxStyles={maxStyles}");
        Assert.True(unexpected.Count == 0, string.Join(Environment.NewLine, unexpected));
        Assert.True(tables > 0);
    }
}
