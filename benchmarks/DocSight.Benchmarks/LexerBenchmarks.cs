using System.IO.Compression;
using BenchmarkDotNet.Attributes;
using Sight.Common.Xml;

namespace DocSight.Benchmarks;

/// <summary>
/// Compares three levels on the largest real <c>word/document.xml</c> parts: inflating the part (the floor),
/// lexing it, and running the full <see cref="DocxDocument"/> conversion into a discarding writer.
/// The ratio column is relative to inflate. Set <c>DOCSIGHT_BENCH_DOCX</c> to a list of .docx paths.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(ThroughputConfig))]
[SimpleJob(warmupCount: 2, iterationCount: 8, launchCount: 1)]
public class LexerBenchmarks
{
    private DiscardingBufferWriter _writer = null!;

    [ParamsSource(nameof(Fixtures))]
    public DocFixture Fixture { get; set; } = null!;

    public static IEnumerable<DocFixture> Fixtures() => DocFixture.RealDocuments();

    [GlobalSetup]
    public void Setup() => _writer = new DiscardingBufferWriter();

    [Benchmark(Baseline = true)]
    public long RawInflate()
    {
        using var archive = new ZipArchive(new MemoryStream(Fixture.Package), ZipArchiveMode.Read);
        using Stream entry = archive.GetEntry("word/document.xml")!.Open();
        byte[] buffer = new byte[XmlLexer.DefaultReadSize];
        long total = 0;
        int read;
        while ((read = entry.Read(buffer)) > 0)
        {
            total += read;
        }

        return total;
    }

    [Benchmark]
    public long LexInflatedDocument()
    {
        using var archive = new ZipArchive(new MemoryStream(Fixture.Package), ZipArchiveMode.Read);
        using Stream entry = archive.GetEntry("word/document.xml")!.Open();
        using var lexer = new XmlLexer(entry);
        long tokens = 0;
        while (lexer.Read())
        {
            tokens++;
        }

        return tokens;
    }

    [Benchmark]
    public long ConvertToMarkdown()
    {
        using var input = new MemoryStream(Fixture.Package);
        using DocxDocument document = DocxDocument.Open(input);
        return document.ConvertToMarkdown(_writer).BytesWritten;
    }
}
