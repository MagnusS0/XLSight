using BenchmarkDotNet.Attributes;

namespace DocSight.Benchmarks;

/// <summary>
/// Allocation per warm conversion for a small, a medium and a large body. The converter holds one
/// paragraph at a time, so Allocated should stay roughly flat while the body grows by 5000 times.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(ThroughputConfig))]
[SimpleJob(warmupCount: 3, iterationCount: 8, launchCount: 1)]
public class AllocationBenchmarks
{
    private DiscardingBufferWriter _writer = null!;

    [ParamsSource(nameof(Fixtures))]
    public DocFixture Fixture { get; set; } = null!;

    public static IEnumerable<DocFixture> Fixtures() =>
    [
        DocFixture.Synthetic("small 100", 100),
        DocFixture.Synthetic("medium 10k", 10_000),
        DocFixture.Synthetic("large 500k", 500_000),
    ];

    [GlobalSetup]
    public void Setup() => _writer = new DiscardingBufferWriter();

    [Benchmark]
    public long ConvertWarm()
    {
        using var input = new MemoryStream(Fixture.Package);
        using DocxDocument document = DocxDocument.Open(input);
        return document.ConvertToMarkdown(_writer).BytesWritten;
    }
}
