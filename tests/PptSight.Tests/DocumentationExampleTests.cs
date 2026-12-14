using System.Text.RegularExpressions;
using Xunit;

namespace PptSight.Tests;

// Each code block of the README and of the converting page must be compiled in DocumentationExamples, line by line.
public sealed partial class DocumentationExampleTests
{
    [GeneratedRegex("```csharp\\n(?<code>.*?)```", RegexOptions.Singleline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 5000)]
    private static partial Regex CodeBlock();

    internal static string RepoFile(params string[] parts)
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

    public static TheoryData<string> Pages => new() { "src/PptSight/README.md", "docs/pptsight-converting.md" };

    [Theory]
    [MemberData(nameof(Pages))]
    public void CodeBlocksOfAPageAreCompiledInTheExamples(string page)
    {
        HashSet<string> compiled = [.. File.ReadAllLines(RepoFile("tests", "PptSight.Tests", "DocumentationExamples.cs")).Select(static l => l.Trim())];
        string text = File.ReadAllText(RepoFile(page.Split('/')));

        MatchCollection blocks = CodeBlock().Matches(text);

        Assert.NotEmpty(blocks);
        foreach (Match block in blocks)
        {
            foreach (string line in block.Groups["code"].Value.Split('\n').Select(static l => l.Trim()).Where(static l => l.Length > 0 && !string.Equals(l, "using PptSight;", StringComparison.Ordinal)))
            {
                Assert.True(compiled.Contains(line), $"{page}: the line is not in DocumentationExamples: {line}");
            }
        }
    }
}
