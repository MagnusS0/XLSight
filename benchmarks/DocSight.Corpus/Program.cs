// Converts a corpus of .docx files with DocSight for the parity report.
//
//   dotnet run -c Release --project benchmarks/DocSight.Corpus -- [--sample FILE] [--corpus DIR] [--out DIR] [--fresh]
//
// --sample FILE  Convert the files listed in FILE, one path per line relative to the corpus. Default: the whole corpus.
// --corpus DIR   The corpus root. Default: ~/.cache/sight-corpus/docx
// --out DIR      Where to write <rel>.md, <rel>.deviations.jsonl and results.jsonl. Default: ~/.cache/sight-corpus/out/docsight
// --fresh        Start results.jsonl again. Without it the tool appends, and the report reads the last line of each path.
//
// The tool writes results.jsonl in the schema of the anydoc oracle: {"path","exit","ms","bytes_out","error"}.
// Exit 0 is a converted file, 1 a typed DocSightException, 2 any other exception (a bug).

using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using DocSight;
using DocSight.Internal.Diagnostics;

string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
string corpus = Path.Combine(home, ".cache", "sight-corpus", "docx");
string outDir = Path.Combine(home, ".cache", "sight-corpus", "out", "docsight");
string? sample = null;
bool fresh = false;
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--sample" when i + 1 < args.Length:
            sample = args[++i];
            break;
        case "--corpus" when i + 1 < args.Length:
            corpus = args[++i];
            break;
        case "--out" when i + 1 < args.Length:
            outDir = args[++i];
            break;
        case "--fresh":
            fresh = true;
            break;
        default:
            Console.Error.WriteLine($"Unknown or incomplete argument: {args[i]}");
            return 64;
    }
}

IEnumerable<string> relatives = sample is null
    ? Directory.EnumerateFiles(corpus, "*.docx", new EnumerationOptions { RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseInsensitive })
        .Select(path => Path.GetRelativePath(corpus, path))
        .OrderBy(path => path, StringComparer.Ordinal)
    : File.ReadLines(sample).Select(line => line.Trim()).Where(line => line.Length > 0);

Directory.CreateDirectory(outDir);
string resultsPath = Path.Combine(outDir, "results.jsonl");
if (fresh && File.Exists(resultsPath))
{
    File.Delete(resultsPath);
}

int converted = 0;
int typed = 0;
int untyped = 0;
using var results = new StreamWriter(resultsPath, append: true, new UTF8Encoding(false)) { NewLine = "\n" };
foreach (string rel in relatives)
{
    string source = Path.Combine(corpus, rel);
    string target = Path.Combine(outDir, rel);
    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
    File.Delete(target + ".md");
    File.Delete(target + ".deviations.jsonl");

    var output = new ArrayBufferWriter<byte>();
    int exit = 0;
    string? error = null;
    var stopwatch = new Stopwatch();
    using (var sidecar = new FileStream(target + ".deviations.jsonl", FileMode.Create, FileAccess.Write))
    {
        using var recorder = new DeviationRecorder(sidecar);
        try
        {
            stopwatch.Start();
            DocxMarkdown.Convert(source, output, new DocxMarkdownOptions { Deviations = recorder });
            stopwatch.Stop();
            converted++;
        }
        catch (DocSightException ex)
        {
            stopwatch.Stop();
            exit = 1;
            error = $"error: {ex.Kind}: {ex.Message}";
            typed++;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            exit = 2;
            error = $"error: unexpected {ex.GetType().Name}: {ex.Message}";
            untyped++;
        }
    }

    if (exit == 0)
    {
        File.WriteAllBytes(target + ".md", output.WrittenSpan);
    }
    else
    {
        // A failed conversion has no output and no sidecar, so the report sees an error and not a partial file.
        File.Delete(target + ".deviations.jsonl");
    }

    var line = new Dictionary<string, object?>(StringComparer.Ordinal)
    {
        ["path"] = rel,
        ["exit"] = exit,
        ["ms"] = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1),
        ["bytes_out"] = exit == 0 ? output.WrittenCount : 0,
        ["error"] = error,
    };
    results.WriteLine(JsonSerializer.Serialize(line));
}

Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Converted {converted}, typed errors {typed}, unexpected errors {untyped}. Output: {outDir}"));
return untyped == 0 ? 0 : 1;
