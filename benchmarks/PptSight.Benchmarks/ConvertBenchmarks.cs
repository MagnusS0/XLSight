using BenchmarkDotNet.Attributes;

namespace PptSight.Benchmarks;

/// <summary>
/// Warm conversion of a small, a medium and a large synthetic deck, a committed fixture and any decks named by
/// <c>PPTSIGHT_BENCH_PPTX</c>. The input is a <see cref="MemoryStream"/>, so the numbers show CPU cost, not disk speed.
/// </summary>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 3, iterationCount: 8, launchCount: 1)]
public class ConvertBenchmarks
{
    private DiscardingBufferWriter _writer = null!;

    [ParamsSource(nameof(Fixtures))]
    public DeckFixture Fixture { get; set; } = null!;

    public static IEnumerable<DeckFixture> Fixtures() =>
    [
        DeckFixture.Committed("pres.pptx"),
        DeckFixture.Synthetic("small 10 slides", 10),
        DeckFixture.Synthetic("medium 100 slides", 100),
        DeckFixture.Synthetic("large 1000 slides", 1000),
        .. DeckFixture.RealDecks(),
    ];

    [GlobalSetup]
    public void Setup() => _writer = new DiscardingBufferWriter();

    [Benchmark(Baseline = true)]
    public long ToBufferWriter()
    {
        using var input = new MemoryStream(Fixture.Package);
        using PptxDocument document = PptxDocument.Open(input);
        return document.ConvertToMarkdown(_writer).BytesWritten;
    }

    [Benchmark]
    public int ToStringResult()
    {
        using var input = new MemoryStream(Fixture.Package);
        using PptxDocument document = PptxDocument.Open(input);
        return document.ConvertToString().Length;
    }
}
