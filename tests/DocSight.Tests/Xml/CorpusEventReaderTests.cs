using DocSight.Internal.Package;
using DocSight.Internal.Xml;
using Xunit;

namespace DocSight.Tests.Xml;

/// <summary>
/// Reads the main document of every file in a local corpus. The corpus is not part of the
/// repository, so the test skips unless <c>SIGHT_CORPUS</c> is <c>1</c> and the directory exists.
/// </summary>
public sealed class CorpusEventReaderTests
{
    private static readonly string s_corpusRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "sight-corpus", "docx");

    [Fact]
    public async Task EventReader_ReadsEveryCorpusMainPartWithOnlyTypedErrors()
    {
        Assert.SkipUnless(
            string.Equals(Environment.GetEnvironmentVariable("SIGHT_CORPUS"), "1", StringComparison.Ordinal) && Directory.Exists(s_corpusRoot),
            "Set SIGHT_CORPUS=1 and provide ~/.cache/sight-corpus/docx to run corpus tests.");

        var outcomes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var unexpected = new List<string>();
        var tally = new Tally();

        foreach (string path in Directory.EnumerateFiles(s_corpusRoot, "*.*", SearchOption.AllDirectories)
                     .Where(static p => p.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)))
        {
            string outcome = "Read";
            try
            {
                await using DocxPackage package = await DocxPackage.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken);
                using XmlPart part = package.OpenMainPart();
                tally.ReadAll(new OoxmlReader(part), Path.GetFileName(path));
            }
            catch (DocSightException ex)
            {
                outcome = ex.Kind.ToString();
                TestContext.Current.TestOutputHelper?.WriteLine($"{outcome}: {path}: {ex.Message}");
            }
            catch (Exception ex)
            {
                outcome = "Unexpected";
                unexpected.Add($"{path}: {ex.GetType().Name}: {ex.Message}");
            }

            outcomes[outcome] = outcomes.GetValueOrDefault(outcome) + 1;
        }

        TestContext.Current.SendDiagnosticMessage("Event reader outcomes: " + string.Join(", ", outcomes.Select(o => $"{o.Key}={o.Value}")));
        tally.Report();
        Assert.True(unexpected.Count == 0, string.Join(Environment.NewLine, unexpected));
        Assert.NotEmpty(outcomes);
    }

    private sealed class Tally
    {
        private readonly SortedDictionary<string, long> _totals = new(StringComparer.Ordinal);
        private readonly SortedDictionary<string, int> _files = new(StringComparer.Ordinal);
        private readonly List<string> _reboundFiles = [];
        private long _events;

        public void ReadAll(OoxmlReader reader, string fileName)
        {
            try
            {
                while (reader.Read())
                {
                    _events++;
                }
            }
            finally
            {
                Add("strayEndTags", reader.StrayEndTagCount);
                Add("mismatchedEndTags", reader.MismatchedEndTagCount);
                Add("autoClosedElements", reader.AutoClosedElementCount);
                Add("unclosedAtEnd", reader.UnclosedAtEndCount);
                Add("skippedUnknownNamespaceElements", reader.SkippedUnknownNamespaceCount);
                Add("skippedAlternateContentBranches", reader.SkippedAlternateContentBranchCount);
                Add("oversizedStartTags", reader.OversizedStartTagCount);
                Add("prefixRebindings", reader.PrefixRebindingCount);
                if (reader.PrefixRebindingCount > 0)
                {
                    _reboundFiles.Add(fileName);
                }
            }
        }

        public void Report()
        {
            TestContext.Current.SendDiagnosticMessage($"Event reader events={_events}; totals: " + string.Join(", ", _totals.Select(t => $"{t.Key}={t.Value}")));
            TestContext.Current.SendDiagnosticMessage("Event reader files with: " + string.Join(", ", _files.Select(t => $"{t.Key}={t.Value}")));
            TestContext.Current.SendDiagnosticMessage("Files that rebind a prefix: " + string.Join(", ", _reboundFiles));
        }

        private void Add(string name, int count)
        {
            _totals[name] = _totals.GetValueOrDefault(name) + count;
            if (count > 0)
            {
                _files[name] = _files.GetValueOrDefault(name) + 1;
            }
        }
    }
}
