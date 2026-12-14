using System.Buffers;
using System.Text;
using DocSight.Tests.TestSupport;
using Xunit;

namespace DocSight.Tests.Markdown;

/// <summary>
/// Converts every file of a local corpus. The corpus is not part of the repository, so this test skips
/// unless the <c>SIGHT_CORPUS</c> environment variable is <c>1</c> and the directory exists. A file may fail with a typed
/// error that reports a document defect. An <see cref="DocSightErrorKind.InternalError"/> is a converter defect and fails the test.
/// </summary>
public sealed class CorpusMarkdownTests
{
    private static readonly string s_corpusRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "sight-corpus", "docx");

    [Fact]
    public void Convert_EveryCorpusFileGivesValidMarkdownOrATypedError()
    {
        Assert.SkipUnless(
            string.Equals(Environment.GetEnvironmentVariable("SIGHT_CORPUS"), "1", StringComparison.Ordinal) && Directory.Exists(s_corpusRoot),
            "Set SIGHT_CORPUS=1 and provide ~/.cache/sight-corpus/docx to run corpus tests.");

        var untyped = new List<string>();
        var invalid = new List<string>();
        int converted = 0;
        int typed = 0;
        foreach (string path in Directory.EnumerateFiles(s_corpusRoot, "*.*", SearchOption.AllDirectories)
                     .Where(static p => p.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)))
        {
            var writer = new ArrayBufferWriter<byte>();
            try
            {
                DocxConvert.Convert(path, writer);
                converted++;
            }
            catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InternalError)
            {
                untyped.Add($"{path}: {ex.Kind}: {ex.InnerException?.GetType().Name}: {ex.Message}");
                continue;
            }
            catch (DocSightException)
            {
                typed++;
                continue;
            }
            catch (Exception ex)
            {
                untyped.Add($"{path}: {ex.GetType().Name}: {ex.Message}");
                continue;
            }

            string problem = Check(writer.WrittenSpan);
            if (problem.Length > 0)
            {
                invalid.Add($"{path}: {problem}");
            }
        }

        Assert.Empty(untyped);
        Assert.Empty(invalid);
        Assert.True(converted > 0);
        TestContext.Current.SendDiagnosticMessage($"Corpus: {converted} converted, {typed} typed errors.");
    }

    // The contract for any output: valid UTF-8, no CR, no BOM, no two blank lines in a row outside a fenced code block, and a single final newline when not empty.
    private static string Check(ReadOnlySpan<byte> output)
    {
        if (output.IsEmpty)
        {
            return string.Empty;
        }

        if (!System.Text.Unicode.Utf8.IsValid(output))
        {
            return "invalid UTF-8";
        }

        string text = Encoding.UTF8.GetString(output);
        return text switch
        {
            _ when text.StartsWith('﻿') => "byte order mark",
            _ when text.Contains('\r', StringComparison.Ordinal) => "carriage return",
            _ when HasTwoBlankLinesOutsideCode(text) => "two blank lines in a row",
            _ when !text.EndsWith('\n') || text.EndsWith("\n\n", StringComparison.Ordinal) => "does not end with exactly one newline",
            _ => string.Empty,
        };
    }

    // A fenced code block keeps its blank lines. The fence closes at a line of the same character, at least as long as the opening one.
    private static bool HasTwoBlankLinesOutsideCode(string text)
    {
        string? fence = null;
        int blanks = 0;
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            string trimmed = line.TrimStart(' ');
            if (fence is null)
            {
                if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
                {
                    fence = new string(trimmed[0], trimmed.TakeWhile(c => c == trimmed[0]).Count());
                    blanks = 0;
                    continue;
                }

                blanks = trimmed.Length == 0 ? blanks + 1 : 0;
                if (blanks >= 2 && i < lines.Length - 1)
                {
                    return true;
                }
            }
            else if (trimmed.TrimEnd().Length >= fence.Length && trimmed.TrimEnd().All(c => c == fence[0]))
            {
                fence = null;
            }
        }

        return false;
    }
}
