using System.Text.RegularExpressions;
using Xunit;

namespace DocSight.Tests;

// The sample output in the package README is the start of the output for the text.docx fixture, so the page cannot drift from the converter.
public sealed partial class ReadmeSampleTests
{
    [GeneratedRegex("```markdown\\n(?<sample>.*?)```", RegexOptions.Singleline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 5000)]
    private static partial Regex SampleBlock();

    private static string ReadmePath()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string path = Path.Combine(directory.FullName, "src", "DocSight", "README.md");
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new FileNotFoundException("src/DocSight/README.md");
    }

    [Fact]
    public void ReadmeSampleIsTheStartOfTheOutputOfTheTextFixture()
    {
        using DocxDocument document = DocxDocument.Open(Path.Combine(AppContext.BaseDirectory, "Golden", "Fixtures", "text.docx"));
        string output = document.ConvertToString();

        Match block = SampleBlock().Match(File.ReadAllText(ReadmePath()));

        Assert.True(block.Success, "The README has no markdown sample block.");
        Assert.StartsWith(block.Groups["sample"].Value, output, StringComparison.Ordinal);
    }
}
