// Converts a corpus of .docx files with DocSight for the parity report.
//
//   dotnet run -c Release --project benchmarks/DocSight.Corpus -- [--sample FILE] [--corpus DIR] [--out DIR] [--fresh]
//
// --sample FILE  Convert the files listed in FILE, one path per line relative to the corpus. Default: the whole corpus.
// --corpus DIR   The corpus root. Default: ~/.cache/sight-corpus/docx
// --out DIR      Where to write <rel>.md, <rel>.deviations.jsonl and results.jsonl. Default: ~/.cache/sight-corpus/out/docsight
// --fresh        Start results.jsonl again. Without it the tool appends, and the report reads the last line of each path.
// --no-recorder  Convert without a deviation recorder. The sidecars are empty. Compare the Markdown with a normal run to check that the recorder changes nothing.
//
// Stress options, to compare two builds under non-default internal limits:
// --limits LIST          Comma-separated key=value with the keys lexer, pbytes, pitems, trows, tbytes and flush
//                        (LexerReadSize, ParagraphBufferBytes, ParagraphBufferItems, TableBufferRows, TableBufferBytes,
//                        OutputFlushBytes). The environment variable DOCSIGHT_CORPUS_LIMITS gives the default.
// --max-output N         Set MaxOutputBytes to N bytes.
// --max-output-percent P Set MaxOutputBytes to P percent of the size of the same file converted without a limit (same limits).
//
// The tool writes results.jsonl in the schema of the anydoc oracle: {"path","exit","ms","bytes_out","error"}, and "truncated" and
// "notes_without_output" (the definitions that got the bare line of the safety net; it must be 0 on the corpus), and
// "dropped_relationships", "dropped_styles" and "dropped_link_targets" (entries that a cap of the relationship, style or link target table dropped, MD-LIM-01).
// Exit 0 is a converted file, 1 a typed DocSightException, 2 any other exception (a bug).

using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using DocSight;
using DocSight.Internal.Conversion;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;

string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
string corpus = Path.Combine(home, ".cache", "sight-corpus", "docx");
string outDir = Path.Combine(home, ".cache", "sight-corpus", "out", "docsight");
string? sample = null;
bool fresh = false;
bool noRecorder = false;
string? limitsSpec = Environment.GetEnvironmentVariable("DOCSIGHT_CORPUS_LIMITS");
long? maxOutput = null;
int? maxOutputPercent = null;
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
        case "--no-recorder":
            noRecorder = true;
            break;
        case "--limits" when i + 1 < args.Length:
            limitsSpec = args[++i];
            break;
        case "--max-output" when i + 1 < args.Length:
            maxOutput = long.Parse(args[++i], CultureInfo.InvariantCulture);
            break;
        case "--max-output-percent" when i + 1 < args.Length:
            maxOutputPercent = int.Parse(args[++i], CultureInfo.InvariantCulture);
            break;
        default:
            Console.Error.WriteLine($"Unknown or incomplete argument: {args[i]}");
            return 64;
    }
}

DocxLimits? limits = ParseLimits(limitsSpec);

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
int totalNotesWithoutOutput = 0;
int totalCapped = 0;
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
    bool truncated = false;
    int notesWithoutOutput = 0;
    int droppedRelationships = 0;
    int droppedStyles = 0;
    int droppedLinkTargets = 0;
    var stopwatch = new Stopwatch();
    using (var sidecar = new FileStream(target + ".deviations.jsonl", FileMode.Create, FileAccess.Write))
    {
        // The stats line of the sidecar counts what the recorder sees, so a run without a recorder has none.
        using var recorder = new DeviationRecorder(sidecar, writeStats: !noRecorder);
        try
        {
            long limit = maxOutput ?? long.MaxValue;
            if (maxOutputPercent is { } percent)
            {
                var probe = new ArrayBufferWriter<byte>();
                DocxMarkdown.Convert(source, probe, new DocxMarkdownOptions { Limits = limits });
                limit = probe.WrittenCount * percent / 100;
            }

            stopwatch.Start();
            var options = new DocxMarkdownOptions { Deviations = noRecorder ? null : recorder, Limits = limits, MaxOutputBytes = limit };
            using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(source, limits), options);
            while (conversion.Pump(output) == ConversionStatus.MoreOutput)
            {
            }

            stopwatch.Stop();
            truncated = conversion.Result.IsTruncated;
            notesWithoutOutput = conversion.NotesWithoutOutput;
            droppedRelationships = conversion.DroppedRelationships;
            droppedStyles = conversion.DroppedStyles;
            droppedLinkTargets = conversion.DroppedLinkTargets;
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
        ["truncated"] = truncated,
        ["notes_without_output"] = notesWithoutOutput,
        ["dropped_relationships"] = droppedRelationships,
        ["dropped_styles"] = droppedStyles,
        ["dropped_link_targets"] = droppedLinkTargets,
    };
    totalNotesWithoutOutput += notesWithoutOutput;
    totalCapped += droppedRelationships > 0 || droppedStyles > 0 || droppedLinkTargets > 0 ? 1 : 0;
    results.WriteLine(JsonSerializer.Serialize(line));
}

Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Converted {converted}, typed errors {typed}, unexpected errors {untyped}, notes without output {totalNotesWithoutOutput}, files at a relationship, style or link target cap {totalCapped}. Output: {outDir}"));
return untyped == 0 ? 0 : 1;

static DocxLimits? ParseLimits(string? spec)
{
    if (string.IsNullOrWhiteSpace(spec))
    {
        return null;
    }

    DocxLimits d = DocxLimits.Default;
    int lexer = d.LexerReadSize;
    int pbytes = d.ParagraphBufferBytes;
    int pitems = d.ParagraphBufferItems;
    int trows = d.TableBufferRows;
    int tbytes = d.TableBufferBytes;
    int flush = d.OutputFlushBytes;
    foreach (string pair in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        string[] kv = pair.Split('=');
        int value = int.Parse(kv[1], CultureInfo.InvariantCulture);
        switch (kv[0])
        {
            case "lexer":
                lexer = value;
                break;
            case "pbytes":
                pbytes = value;
                break;
            case "pitems":
                pitems = value;
                break;
            case "trows":
                trows = value;
                break;
            case "tbytes":
                tbytes = value;
                break;
            case "flush":
                flush = value;
                break;
            default:
                throw new ArgumentException($"Unknown limit key: {kv[0]}", nameof(spec));
        }
    }

    return new DocxLimits
    {
        LexerReadSize = lexer,
        ParagraphBufferBytes = pbytes,
        ParagraphBufferItems = pitems,
        TableBufferRows = trows,
        TableBufferBytes = tbytes,
        OutputFlushBytes = flush,
    };
}
