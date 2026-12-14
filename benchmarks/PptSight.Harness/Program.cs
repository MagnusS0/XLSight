using System.Diagnostics;
using System.Globalization;
using System.Text;
using PptSight;
using PptSight.Harness;

// One process, one library, one file list. Usage:
//   PptSight.Harness --files LIST --out TSV [--passes 3] [--max-load 4] [--mode stream|string]
// One untimed pass records the status of each file. Then the timed passes follow, and the median of the passes is the time of a file.
// A file that runs for more than 30 s ends the process with exit code 124.
// --dump-dir D --root R also writes the Markdown of each file to D/<path relative to R>.md during the untimed pass (for the quality gate).
// --mode stream writes to a counting stream. --mode string returns the whole Markdown as a string.
CultureInfo inv = CultureInfo.InvariantCulture;
string filesPath = Option("--files", ""), outPath = Option("--out", ""), mode = Option("--mode", "stream");
int passes = int.Parse(Option("--passes", "3"), inv);
double maxLoad = double.Parse(Option("--max-load", "4"), inv);
string dumpDir = Option("--dump-dir", ""), root = Option("--root", "");
string[] files = [.. File.ReadAllLines(filesPath).Where(l => l.Length > 0)];
string[] status = new string[files.Length], detail = new string[files.Length];
long[] outBytes = new long[files.Length];
double[][] times = [.. Enumerable.Range(0, passes).Select(_ => new double[files.Length])];

long current = 0;
string? currentFile = null;
new Thread(() =>
{
    while (true)
    {
        Thread.Sleep(500);
        long start = Volatile.Read(ref current);
        if (start != 0 && Stopwatch.GetElapsedTime(start).TotalSeconds > 30)
        {
            Console.Error.WriteLine("TIMEOUT");
            Environment.Exit(124);
        }
    }
}) { IsBackground = true }.Start();

var counter = new CountingStream();
var dumped = new HashSet<string>(StringComparer.Ordinal);
for (int pass = 0; pass <= passes; pass++)
{
    if (pass > 0)
    {
        while (double.Parse(File.ReadAllText("/proc/loadavg").Split(' ')[0], inv) >= maxLoad)
        {
            Thread.Sleep(5000);
        }
    }

    long wall = Stopwatch.GetTimestamp();
    for (int i = 0; i < files.Length; i++)
    {
        currentFile = files[i];
        Volatile.Write(ref current, Stopwatch.GetTimestamp());
        (string st, string det, long bytes, double ms) = Convert(files[i]);
        Volatile.Write(ref current, 0);
        if (pass == 0)
        {
            status[i] = st;
            detail[i] = det;
            outBytes[i] = bytes;
        }
        else
        {
            times[pass - 1][i] = ms;
        }
    }

    Console.Error.WriteLine(string.Create(inv, $"pass {pass}: wall {Stopwatch.GetElapsedTime(wall).TotalSeconds:F2}s"));
}

using (var w = new StreamWriter(outPath, false, new UTF8Encoding(false)))
{
    w.WriteLine("path\tsize\tstatus\tdetail\tout_bytes\tms_median");
    for (int i = 0; i < files.Length; i++)
    {
        double[] sorted = [.. times.Select(t => t[i]).Order()];
        double median = sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[(sorted.Length / 2) - 1] + sorted[sorted.Length / 2]) / 2;
        w.WriteLine(string.Join('\t', files[i], new FileInfo(files[i]).Length, status[i], detail[i], outBytes[i], median.ToString("F4", inv)));
    }
}

return 0;

(string, string, long, double) Convert(string path)
{
    counter.Reset();
    string st = "ok", det = string.Empty;
    string? markdown = null;
    long t0 = Stopwatch.GetTimestamp();
    try
    {
        using PptxDocument document = PptxDocument.Open(path);
        if (dumpDir.Length > 0 && !dumped.Contains(path))
        {
            dumped.Add(path);
            string target = Path.Combine(dumpDir, Path.GetRelativePath(root, path) + ".md");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using (FileStream file = File.Create(target))
            {
                document.ConvertToMarkdown(file);
            }

            counter.Write(File.ReadAllBytes(target));
        }
        else if (string.Equals(mode, "string", StringComparison.Ordinal))
        {
            markdown = document.ConvertToString();
        }
        else
        {
            document.ConvertToMarkdown(counter);
        }
    }
    catch (PptSightException e)
    {
        st = "error";
        det = e.Kind.ToString();
    }
    catch (Exception e)
    {
        st = "exception";
        det = e.GetType().Name + ": " + e.Message.Replace('\t', ' ').Replace('\n', ' ');
    }

    double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    long bytes = counter.Count;
    bool visible = counter.NonWhitespace;
    if (markdown is not null)
    {
        bytes = Encoding.UTF8.GetByteCount(markdown);
        visible = markdown.AsSpan().IndexOfAnyExceptInRange('\0', ' ') >= 0;
    }

    if (string.Equals(st, "ok", StringComparison.Ordinal) && !visible)
    {
        st = "empty";
    }

    return (st, det, bytes, ms);
}

static string Option(string name, string fallback)
{
    string[] args = Environment.GetCommandLineArgs();
    int index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
}
