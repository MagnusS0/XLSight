namespace DocSight.Benchmarks;

/// <summary>Names the environment variables that point the benchmarks at documents outside the repository.</summary>
internal static class BenchEnvironment
{
    /// <summary>Paths of large real-world .docx files, separated by <see cref="Path.PathSeparator"/>.</summary>
    public const string RealDocuments = "DOCSIGHT_BENCH_DOCX";

    /// <summary>Paths of abuse fixtures (image bomb, zip bomb, deep XML), separated by <see cref="Path.PathSeparator"/>.</summary>
    public const string AbuseDocuments = "DOCSIGHT_BENCH_ABUSE";

    public static string[] Paths(string variable) =>
        Environment.GetEnvironmentVariable(variable)
            ?.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        ?? [];
}
