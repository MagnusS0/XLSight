using System.Reflection;
using Xunit;

namespace PptSight.Tests;

public sealed class PackagingTests
{
    private static readonly Assembly s_pptSight = typeof(PptxMarkdownOptions).Assembly;

    // Walks up to the folder that holds XLSight.slnx and stops there, so a checkout nested in another
    // checkout never reads the files of the outer one.
    private static string RepoFile(params string[] parts)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "XLSight.slnx")))
            {
                return Path.Combine([directory.FullName, .. parts]);
            }
        }

        throw new FileNotFoundException("XLSight.slnx");
    }

    [Fact]
    public void PptSightAssembly_Loads()
    {
        Assert.Equal("PptSight", s_pptSight.GetName().Name);
    }

    [Fact]
    public void PptSightAssembly_ReferencesNeitherDocSightNorXLSight()
    {
        string[] references =
        [
            .. s_pptSight.GetReferencedAssemblies().Select(static name => name.Name ?? string.Empty),
        ];

        Assert.DoesNotContain(references, static name => name.StartsWith("XLSight", StringComparison.Ordinal));
        Assert.DoesNotContain(references, static name => name.StartsWith("DocSight", StringComparison.Ordinal));
    }

    [Fact]
    public void PptSightAssembly_ReferencesOnlyTheFramework()
    {
        string[] references =
        [
            .. s_pptSight.GetReferencedAssemblies().Select(static name => name.Name ?? string.Empty),
        ];

        Assert.All(references, static name =>
            Assert.True(name is "System" or "mscorlib" or "netstandard" || name.StartsWith("System.", StringComparison.Ordinal), name));
    }

    [Fact]
    public void ProjectFile_DeclaresNoPackageAndNoProjectReferences()
    {
        string project = File.ReadAllText(RepoFile("src", "PptSight", "PptSight.csproj"));

        Assert.DoesNotContain("<PackageReference", project, StringComparison.Ordinal);
        Assert.DoesNotContain("<ProjectReference", project, StringComparison.Ordinal);
    }

    [Fact]
    public void Package_ContainsTheReadme()
    {
        string project = File.ReadAllText(RepoFile("src", "PptSight", "PptSight.csproj"));

        Assert.Contains("<None Include=\"README.md\" Pack=\"true\"", project, StringComparison.Ordinal);
    }

    [Fact]
    public void Package_ContainsTheThirdPartyNotices()
    {
        string project = File.ReadAllText(RepoFile("src", "PptSight", "PptSight.csproj"));

        Assert.Contains("<None Include=\"THIRD-PARTY-NOTICES.txt\" Pack=\"true\"", project, StringComparison.Ordinal);
    }

    [Fact]
    public void PackWorkflow_PublishesPptSightFromItsOwnTagAfterCheckingTheVersion()
    {
        string workflow = File.ReadAllText(RepoFile(".github", "workflows", "pack.yml"));

        Assert.Contains("- 'pptsight-v*'", workflow, StringComparison.Ordinal);
        Assert.Contains("startsWith(github.ref_name, 'pptsight-v')", workflow, StringComparison.Ordinal);
        Assert.Contains("dotnet pack src/PptSight/PptSight.csproj", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void PackWorkflow_RunsThePptSightAotSmokeBeforePackingItOnItsTag()
    {
        string workflow = File.ReadAllText(RepoFile(".github", "workflows", "pack.yml"));

        int publish = workflow.IndexOf("dotnet publish tests/PptSight.AotSmoke/PptSight.AotSmoke.csproj", StringComparison.Ordinal);
        int run = workflow.IndexOf("PptSight.AotSmoke\"", StringComparison.Ordinal);
        int pack = workflow.IndexOf("dotnet pack src/PptSight/PptSight.csproj", StringComparison.Ordinal);

        Assert.True(publish >= 0 && run > publish && pack > run);
    }
}
