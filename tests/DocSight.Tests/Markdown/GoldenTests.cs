using System.Text;
using DocSight.Internal.Package;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

/// <summary>
/// Converts the fixtures in <c>Golden/Fixtures</c> and compares the output with the files in <c>Golden/Expected</c>.
/// </summary>
public sealed class GoldenTests
{
    private static readonly string s_directory = Path.Combine(AppContext.BaseDirectory, "Golden");

    public static TheoryData<string> Fixtures()
    {
        var data = new TheoryData<string>();
        foreach (string path in Directory.EnumerateFiles(Path.Combine(s_directory, "Fixtures"), "*.docx").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileNameWithoutExtension(path));
        }

        return data;
    }

    private static string ReadExpected(string name) =>
        File.ReadAllText(Path.Combine(s_directory, "Expected", name + ".md"), Encoding.UTF8);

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
        Assert.Equal(ReadExpected(name), ConvertFixture(name));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void MD_ORD_03_FixtureGivesTheSameMarkdownAtEveryInputChunkSize(string name)
    {
        string expected = ReadExpected(name);

        foreach (int readSize in new[] { 1, 16, 64, 257 })
        {
            Assert.Equal(expected, ConvertFixture(name, new DocxLimits { LexerReadSize = readSize }));
        }
    }
}
