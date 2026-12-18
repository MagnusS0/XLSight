namespace PptSight.Benchmarks;

/// <summary>Names the environment variable that points the benchmarks at decks outside the repository.</summary>
internal static class BenchEnvironment
{
    /// <summary>Paths of real .pptx files, separated by <see cref="Path.PathSeparator"/>.</summary>
    public const string RealDecks = "PPTSIGHT_BENCH_PPTX";

    public static string[] Paths(string variable) =>
        Environment.GetEnvironmentVariable(variable)
            ?.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        ?? [];
}
