using Xunit;

namespace DocSight.Tests;

public sealed class PackagingTests
{
    private static string SourceFile(string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string path = Path.Combine(directory.FullName, "src", "DocSight", name);
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new FileNotFoundException(name);
    }

    [Fact]
    public void Package_ContainsTheThirdPartyNotices()
    {
        string project = File.ReadAllText(SourceFile("DocSight.csproj"));

        Assert.Contains("<None Include=\"THIRD-PARTY-NOTICES.txt\" Pack=\"true\"", project, StringComparison.Ordinal);
    }

    [Fact]
    public void ThirdPartyNotices_NameTheSourceCommitTheLicenseAndEveryDerivedFile()
    {
        string notices = File.ReadAllText(SourceFile("THIRD-PARTY-NOTICES.txt"));

        Assert.Contains("0a6a4fd", notices, StringComparison.Ordinal);
        Assert.Contains("MIT License", notices, StringComparison.Ordinal);
        foreach (string file in new[] { "OmmlLatexWriter.cs", "OmmlKind.cs", "MathMode.cs", "LatexSymbols.cs", "MathVariant.cs" })
        {
            Assert.Contains(file, notices, StringComparison.Ordinal);
            string source = File.ReadAllText(SourceFile(Path.Combine("Internal", "Equations", file)));
            Assert.Contains("THIRD-PARTY-NOTICES.txt", source, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ThirdPartyNotices_NameTheRuntimeTagAndEveryPortedHashingFile()
    {
        string notices = File.ReadAllText(SourceFile("THIRD-PARTY-NOTICES.txt"));

        Assert.Contains("https://github.com/dotnet/runtime, tag v10.0.16", notices, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) .NET Foundation and Contributors", notices, StringComparison.Ordinal);
        foreach (string file in new[] { "Crc32.cs", "Crc32.Arm.cs", "Crc32.Table.cs", "Crc32.Vectorized.cs", "VectorHelper.cs" })
        {
            Assert.Contains($"System/IO/Hashing/{file}", notices, StringComparison.Ordinal);
            Assert.Contains($"Internal/Hashing/{file}", notices, StringComparison.Ordinal);
            string source = File.ReadAllText(SourceFile(Path.Combine("Internal", "Hashing", file)));
            Assert.Contains($"/v10.0.16/src/libraries/System.IO.Hashing/src/System/IO/Hashing/{file}", source, StringComparison.Ordinal);
            Assert.Contains("THIRD-PARTY-NOTICES.txt", source, StringComparison.Ordinal);
        }
    }
}
