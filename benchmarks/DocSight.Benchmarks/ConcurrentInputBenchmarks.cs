using BenchmarkDotNet.Attributes;

namespace DocSight.Benchmarks;

/// <summary>
/// 64 concurrent conversions of one real document, by input kind: a seekable <see cref="MemoryStream"/> or a
/// <see cref="FileStream"/>, through the synchronous overload and through <c>ConvertAsync</c>. The
/// asynchronous overloads read their input synchronously; only opening the package and writing the output
/// are asynchronous. Every run discards its output through <see cref="Stream.Null"/>.
/// </summary>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 1, iterationCount: 5, launchCount: 1)]
public class ConcurrentInputBenchmarks
{
    private const int Concurrency = 64;

    [ParamsSource(nameof(Fixtures))]
    public DocFixture Fixture { get; set; } = null!;

    public static IEnumerable<DocFixture> Fixtures() => DocFixture.RealDocuments().Take(2);

    [Benchmark(Baseline = true)]
    public Task<long[]> SyncMemoryStream() =>
        RunAll(() =>
        {
            using var input = new MemoryStream(Fixture.Package);
            return DocxMarkdown.Convert(input, Stream.Null).BytesWritten;
        });

    [Benchmark]
    public Task<long[]> SyncFileStream() =>
        RunAll(() =>
        {
            using var input = new FileStream(Fixture.Path!, FileMode.Open, FileAccess.Read, FileShare.Read);
            return DocxMarkdown.Convert(input, Stream.Null).BytesWritten;
        });

    [Benchmark]
    public Task<long[]> AsyncMemoryStream() =>
        RunAllAsync(async () =>
        {
            using var input = new MemoryStream(Fixture.Package);
            return (await DocxMarkdown.ConvertAsync(input, Stream.Null).ConfigureAwait(false)).BytesWritten;
        });

    [Benchmark]
    public Task<long[]> AsyncFileStream() =>
        RunAllAsync(async () =>
        {
            using var input = new FileStream(Fixture.Path!, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
            return (await DocxMarkdown.ConvertAsync(input, Stream.Null).ConfigureAwait(false)).BytesWritten;
        });

    [Benchmark]
    public Task<long[]> AsyncPath() =>
        RunAllAsync(async () => (await DocxMarkdown.ConvertAsync(Fixture.Path!, Stream.Null).ConfigureAwait(false)).BytesWritten);

    private static Task<long[]> RunAll(Func<long> convert) =>
        Task.WhenAll(Enumerable.Range(0, Concurrency).Select(_ => Task.Run(convert)));

    private static Task<long[]> RunAllAsync(Func<Task<long>> convert) =>
        Task.WhenAll(Enumerable.Range(0, Concurrency).Select(_ => Task.Run(convert)));
}
