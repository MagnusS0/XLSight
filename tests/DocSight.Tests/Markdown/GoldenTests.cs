using System.Text;
using DocSight.Internal.Package;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

/// <summary>
/// Converts the anydoc fixtures in <c>Golden/Fixtures</c> and compares the output with the files in
/// <c>Golden/Expected</c>. <c>Golden/README.md</c> says for each fixture whether DocSight equals anydoc or deviates.
/// </summary>
public sealed class GoldenTests
{
    private static readonly string s_directory = Path.Combine(AppContext.BaseDirectory, "Golden");

    // Fixtures where the output of DocSight equals the output of anydoc. The others deviate by documented rules.
    private static readonly HashSet<string> s_equalToAnydoc = new(StringComparer.Ordinal)
    {
        "handmade-altpath",
        "handmade-blockstyle",
        "handmade-manyrefs",
        "handmade-math",
        "handmade-ole",
        "handmade-outline",
        "handmade-rich",
        "handmade-strict",
        "handmade-tables",
        "mismatched--recovers",
        "unclosed--recovers",
    };

    public static TheoryData<string> Fixtures()
    {
        var data = new TheoryData<string>();
        foreach (string path in Directory.EnumerateFiles(Path.Combine(s_directory, "Fixtures"), "*.docx").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileNameWithoutExtension(path));
        }

        return data;
    }

    private static string Read(string folder, string name, string extension) =>
        File.ReadAllText(Path.Combine(s_directory, folder, name + extension), Encoding.UTF8);

    private static string ConvertFixture(string name, DocxLimits? limits = null)
    {
        byte[] docx = File.ReadAllBytes(Path.Combine(s_directory, "Fixtures", name + ".docx"));
        return Convert(docx, Options(limits));
    }

    [Fact]
    public void Fixtures_AreFound()
    {
        Assert.NotEmpty(Fixtures());
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Convert_FixtureGivesTheExpectedMarkdown(string name)
    {
        Assert.Equal(Read("Expected", name, ".md"), ConvertFixture(name));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void MD_ORD_03_FixtureGivesTheSameMarkdownAtEveryInputChunkSize(string name)
    {
        string expected = Read("Expected", name, ".md");

        foreach (int readSize in new[] { 1, 16, 64, 257 })
        {
            Assert.Equal(expected, ConvertFixture(name, new DocxLimits { LexerReadSize = readSize }));
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Convert_FixtureEqualsAnydocExactlyWhenTheReadmeSaysSo(string name)
    {
        string expected = Read("Expected", name, ".md");
        string anydoc = Read("Anydoc", name, ".md");

        if (s_equalToAnydoc.Contains(name))
        {
            Assert.Equal(anydoc, expected);
        }
        else
        {
            Assert.NotEqual(anydoc, expected);
        }
    }
}
