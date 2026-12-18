using System.Text;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests.Golden;

/// <summary>
/// Converts the fixtures in <c>Golden/Fixtures</c> and compares the output with the files in <c>Golden/Expected</c>. Every fixture also has the
/// properties of <see cref="DeckProperties"/>.
/// </summary>
public sealed class GoldenTests
{
    private static readonly string s_directory = Path.Combine(AppContext.BaseDirectory, "Golden");

    public static TheoryData<string> Fixtures()
    {
        var data = new TheoryData<string>();
        foreach (string path in Directory.EnumerateFiles(Path.Combine(s_directory, "Fixtures"), "*.pptx").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileNameWithoutExtension(path));
        }

        return data;
    }

    private static string FixturePath(string name) => Path.Combine(s_directory, "Fixtures", name + ".pptx");

    [Fact]
    public void Fixtures_AreFound()
    {
        Assert.NotEmpty(Fixtures());
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Convert_FixtureGivesTheExpectedMarkdown(string name)
    {
        string expected = File.ReadAllText(Path.Combine(s_directory, "Expected", name + ".md"), Encoding.UTF8);

        Assert.Equal(expected, DeckProperties.Convert(File.ReadAllBytes(FixturePath(name))));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void PS_SLD_05_FixtureSlideRangeOfOneSlideIsTheSliceOfTheFullOutput(string name) =>
        DeckProperties.AssertSlicesAreSlicesOfTheFullOutput(File.ReadAllBytes(FixturePath(name)));

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void PS_ERR_02_FixtureGivesTheSameMarkdownAtEveryReadSize(string name) =>
        DeckProperties.AssertReadSizeDoesNotChangeTheOutput(File.ReadAllBytes(FixturePath(name)));

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void PS_LIM_01_FixtureGivesTheSameMarkdownWithALayoutCacheOfOneEntry(string name) =>
        DeckProperties.AssertLayoutCacheSizeDoesNotChangeTheOutput(File.ReadAllBytes(FixturePath(name)));

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Convert_FixtureGivesTheSameMarkdownInParallelConversionsOfOneHandle(string name) =>
        DeckProperties.AssertParallelConversionsAgree(FixturePath(name));
}
