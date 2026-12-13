using DocSight.Internal.Package;
using Xunit;

namespace DocSight.Tests.Package;

/// <summary>
/// Opens real files from a local corpus. The corpus is not part of the repository, so these tests
/// skip unless the <c>SIGHT_CORPUS</c> environment variable is <c>1</c> and the directory exists.
/// </summary>
public sealed class CorpusPackageTests
{
    private static readonly string s_corpusRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "sight-corpus", "docx");

    private static string AbuseFixture(string name) =>
        Path.Combine(s_corpusRoot, "anydoc", "tests", "fixtures", "abuse", name);

    private static void RequireCorpus() =>
        Assert.SkipUnless(
            string.Equals(Environment.GetEnvironmentVariable("SIGHT_CORPUS"), "1", StringComparison.Ordinal) && Directory.Exists(s_corpusRoot),
            "Set SIGHT_CORPUS=1 and provide ~/.cache/sight-corpus/docx to run corpus tests.");

    [Fact]
    public async Task Open_EveryCorpusFileEitherOpensOrFailsWithATypedError()
    {
        RequireCorpus();

        var outcomes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var unexpected = new List<string>();
        foreach (string path in Directory.EnumerateFiles(s_corpusRoot, "*.*", SearchOption.AllDirectories)
                     .Where(static p => p.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)))
        {
            string outcome;
            try
            {
                await using DocxPackage package = await DocxPackage.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken);
                using XmlPart part = package.OpenMainPart();
                while (part.Read())
                {
                }

                _ = package.ReadMainRelationships();
                outcome = "Opened";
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
        Assert.True(unexpected.Count == 0, string.Join(Environment.NewLine, unexpected));
        Assert.NotEmpty(outcomes);
    }

    [Fact]
    public void ZipBombFixture_OpensAndFailsWithLimitExceededOnceTheMainPartIsRead()
    {
        RequireCorpus();

        using var package = DocxPackage.Open(AbuseFixture("zipbomb--errors.docx"));
        using XmlPart part = package.OpenMainPart();
        DocSightException ex = Assert.Throws<DocSightException>(() =>
        {
            while (part.Read())
            {
            }
        });

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
    }

    [Fact]
    public void ImageBombFixture_OpensAndReadsItsDocumentWithoutTouchingTheMedia()
    {
        RequireCorpus();

        using var package = DocxPackage.Open(AbuseFixture("imagebomb--errors.docx"));
        using XmlPart part = package.OpenMainPart();
        while (part.Read())
        {
        }

        Assert.False(package.ReadMainRelationships().IsIncomplete);
    }

    [Fact]
    public void DeepXmlFixture_OpensAtPackageLevelBecauseTheDepthLimitBelongsToTheBodyReader()
    {
        RequireCorpus();

        using var package = DocxPackage.Open(AbuseFixture("deepxml--errors.docx"));
        using XmlPart part = package.OpenMainPart();
        while (part.Read())
        {
        }
    }
}
