# DocSight performance

Measured on an Intel Core i9-14900K (32 logical cores, 64 GB) running Linux, using Release builds
with .NET 10.0.15 (SDK 10.0.115) and BenchmarkDotNet 0.15.8. Each section names the date of its
measurements. Memory sizes use MiB. The sizes of documents and their XML are rounded and written as MB.
Peak RSS (resident set size) is the most physical memory the process held at one time. The other
benchmarks in the repository measure XLSight; see [Performance](performance.md) for that methodology.

The real documents are five large Word documents, not in the repository: three questionnaires (70,
55 and 22 MB of XML in the main part), a 24 MB thesis with little redundancy, and 9 MB of collated
minutes. All numbers keep the package in memory or in the page cache, so they show CPU cost, not
disk speed.

## Comparison with other converters

Measured on 2026-12-13. The benchmark converts 4,318 `.docx` files with DocSight and two Rust
converters, [anydoc](https://github.com/firecrawl/anydoc) 0.2.5 and
[office_oxide](https://github.com/yfedoseev/office_oxide) 0.1.17. Each library takes a file path and
returns the whole Markdown. The method follows office_oxide's own benchmark: one thread, a warm file
cache, and the median of three timed passes for each file. Peak RSS is for the whole process.

| Library | Mean | p50 | p99 | Peak RSS | 8 threads: files/s | 8 threads: peak RSS |
|---|---:|---:|---:|---:|---:|---:|
| DocSight, Native AOT | 1.10 ms | 0.26 ms | 12.9 ms | 59 MiB | 5,915 | 112 MiB |
| DocSight, JIT | 0.85 ms | 0.22 ms | 9.6 ms | 92 MiB | 5,630 | 145 MiB |
| office_oxide `to_markdown()` | 2.29 ms | 0.84 ms | 21.3 ms | 504 MiB | 2,689 | 1,174 MiB |
| anydoc | 3.44 ms | 0.82 ms | 40.8 ms | 1,255 MiB | 1,624 | 2,412 MiB |

On the 3,904 files that all three converted, office_oxide took 2.0 times and anydoc 3.1 times the
total time of DocSight with Native AOT. Native AOT is listed first because it is the baseline for these
ratios and has the lower peak RSS. JIT has the better mean and p99 here, so the ratios against JIT would be
about 30 percent larger. The page does not investigate why. Read the numbers with these limits:

- About half the files are test files of open-source projects, such as LibreOffice and Apache POI.
  The other half are public documents from US government websites, GOV.UK and Zenodo. Two thirds of
  the files are under 50 KB, and 60 are over 5 MB.
- The libraries do not write the same output. office_oxide writes headers, footers and comments,
  which DocSight writes only when you ask for them
  ([MD-DOC-05](docsight-markdown.md#md-doc-05)), so it does more work on some files.
- anydoc and office_oxide read the whole file into memory. DocSight streams from the file.
- The benchmark measures speed and memory only. It does not compare the quality of the output, and it does not
  break down which files each library failed to convert. The 414 files that are not in the 3,904 are files that
  at least one library did not convert.

For the full benchmark, see
[the benchmark gist](https://gist.github.com/MagnusS0/3b9c645fe234a955f0aefe95d6903166).

## Throughput on large documents

Measured on 2026-12-07. Each document is converted with `DocxDocument.ConvertToMarkdown` into a discarding
`IBufferWriter<byte>`. "XML MB/s" is the uncompressed size of `word/document.xml` divided by the
mean time.

| Document (XML size) | Mean | XML MB/s |
|---|---:|---:|
| Questionnaire (70 MB) | 118.9 ms | 588 |
| Questionnaire (55 MB) | 99.1 ms | 558 |
| Questionnaire (22 MB) | 36.9 ms | 592 |
| Thesis (24 MB) | 64.5 ms | 368 |
| Minutes (9 MB) | 22.4 ms | 422 |

Conversion runs at 368 to 592 MB/s of XML, and at 422 to 592 MB/s on every document except the thesis. On
typical documents it takes about three times as long as inflating the part alone. The thesis XML compresses
only 1.5 to 1, so inflating it takes almost all the time, and that is the slow row. Each iteration opens the
document and converts it. It allocates 0.1 to 0.5 MB for these real documents, and the next section shows that
the size of the body does not change the allocation.

## Allocation per warm conversion

Measured on 2026-12-07.

The benchmark grows one synthetic document by 5,000 times: 100, 10,000 and 500,000 two-run
paragraphs, with a small table every 500 paragraphs. The source is 17 KB, 1.7 MB and 85 MB of XML. The benchmark
converts from a `MemoryStream` into a discarding writer after three warmup iterations.

| Body | Mean | Allocated |
|---|---:|---:|
| 100 paragraphs | 101 μs | 36.15 KB |
| 10 k paragraphs | 9.27 ms | 36.15 KB |
| 500 k paragraphs | 470 ms | 36.15 KB |

Allocated is the same to the hundredth of a kilobyte. Buffers come from the pool, and nothing
scales with the body. The 36 KB is the cost of one `Open` plus one conversion of this synthetic document.
The real documents above are more varied, and they allocate 0.1 to 0.5 MB for the same two calls.

## Peak RSS under 64 concurrent conversions

The `--rss` mode of the benchmark program starts 64 threads, releases them together, and has each
convert large files from disk with `DocxDocument.Open(path)` and `ConvertToMarkdown(writer)`. Worker `i` converts file
`(i + round) % n`, for 10 rounds: 640 conversions. The output goes to a discarding writer. A
sampler thread records `VmRSS` every 20 ms, and the report prints `VmHWM` from
`/proc/self/status`, which is the kernel's peak RSS.

The runs happened inside a cgroup scope with a hard limit of 256 MiB and no swap, so exceeding the
limit would have killed the process. [Reproduce](#reproduce) has the command.

| Set | Peak RSS (median of 3) | Range | Conversions | Unexpected failures |
|---|---:|---|---:|---:|
| 5 real documents | 135 MiB | 133 to 138 MiB | 640 | 0 |
| 4 documents with equations (46, 18, 18 and 0.5 MB) | 118 MiB | 117 to 118 MiB | 640 | 0 |
| 5 documents with charts or SmartArt (24, 2.3, 2.1, 1.0 and 0.7 MB) | 146 MiB | 144 to 164 MiB | 640 | 0 |
| 3 abuse documents[^1] | 116 MiB | 114 to 118 MiB | 640 | 0 |
| real and abuse documents mixed[^1] | 139 MiB | 137 to 140 MiB | 640 | 0 |

[^1]: These runs used a `GCHeapHardLimit` of 256 MiB in addition to the cgroup limit.

Measured on 2026-12-09, three runs for each set. The chart set is the least
stable: one run peaked at 164 MiB, and the other two at 144 and 146 MiB. Throughput is not measured
in this table.

The abuse documents are `imagebomb` (a 192 MB PNG in `word/media`), `zipbomb` (a 201 MB main part
that compresses 1000 to 1) and `deepxml` (280 KB of deeply nested elements). `zipbomb` and
`deepxml` fail with a `DocSightException` of kind `LimitExceeded` (426 of 640 conversions in the
abuse run). `imagebomb` converts without error, because DocSight never inflates a media part, and
it adds no memory. Every set stays below the 256 MiB limit.

## Input stream kind

Measured on 2026-12-07 with 64 concurrent conversions of one real document. `ConvertToMarkdown` and
`ConvertToMarkdownAsync`, on a document opened from a `MemoryStream`, a `FileStream` or a path, all took between
466 and 662 ms for 64 conversions. The differences are inside the noise of a shared machine.

- A `FileStream` costs the same as a `MemoryStream` when the file is in the page cache, and it
  does not hold the package in memory. Use it, or the path overloads, for large files.
- `ConvertToMarkdownAsync` gives no throughput gain because it reads its input synchronously. It frees the
  calling thread only while the output stream is slow. `OpenAsync` awaits only the end record of the zip
  directory and, for a stream that cannot seek, the copy of the stream.

## How DocSight keeps memory flat

DocSight reads the main part once, from start to end, and writes Markdown as it goes. A few
fixed limits bound what it holds. See [MD-LIM-01](docsight-markdown.md#md-lim-01) for the effect
of each limit on the output.

| Memory | Bound | Reason |
|---|---|---|
| Paragraph buffer | One paragraph, in pooled buffers | DocSight writes a paragraph as soon as it ends. A longer paragraph goes out in pieces. |
| Table buffer | 256 rows and 256 KiB for one table | A larger table continues row by row. One conversion holds about 2 MiB at most for a table. |
| Notes | 16,384 notes, about 12 bytes each | DocSight finds the notes that show text before it reads the body, and it writes the definitions after the body. |
| Chart and SmartArt parts | 64 MiB of inflated parts for one conversion | A part is read when its drawing ends. After the budget ends, later drawings write nothing. |
| Style table | 4,096 styles and 256 KiB of style ids | DocSight reads it before the body. It drops the styles after the limit, and the conversion goes on. |
| Numbering table | Fixed counts, at most about 0.8 MiB | DocSight reads it before the body. A numbering part that passes a limit fails the conversion with a `LimitExceeded` error ([MD-LIM-07](docsight-markdown.md#md-lim-07)). |
| Header and footer parts | 64 MiB of inflated parts for one conversion, only with `IncludeHeadersAndFooters` | A part that passes the budget writes nothing, and later parts are left out ([MD-LIM-09](docsight-markdown.md#md-lim-09)). |
| Input parts | 128 MiB for the main part, the notes parts and the comments part, 32 MiB for other parts, 512 to 1 inflate ratio above 8 MiB | A part that passes a limit fails with a `LimitExceeded` error. |

Buffers come from `ArrayPool<byte>` and return to it when the conversion ends. Memory does not
depend on the number of tables, paragraphs or images. Use `MaxOutputBytes` to bound the output
as well ([Converting Word documents](docsight-converting.md#options)).

## Reproduce

The commands run from a clone of the repository.

```bash
dotnet build benchmarks/DocSight.Benchmarks -c Release
export DOCSIGHT_BENCH_DOCX="/path/a.docx:/path/b.docx"
cd benchmarks/DocSight.Benchmarks
dotnet bin/Release/net10.0/DocSight.Benchmarks.dll --filter "*LexerBenchmarks*"
dotnet bin/Release/net10.0/DocSight.Benchmarks.dll --filter "*AllocationBenchmarks*"
dotnet bin/Release/net10.0/DocSight.Benchmarks.dll --filter "*ConcurrentInputBenchmarks*"
```

`LexerBenchmarks` and `ConcurrentInputBenchmarks` have no cases, and BenchmarkDotNet skips them,
when `DOCSIGHT_BENCH_DOCX` is unset. `AllocationBenchmarks` builds its documents in memory and
needs no variable. Run the BenchmarkDotNet commands from the project directory: BenchmarkDotNet
looks for the project file under the working directory.

The peak RSS runs:

```bash
dotnet build benchmarks/DocSight.Benchmarks -c Release
export DOCSIGHT_BENCH_DOCX="/path/a.docx:/path/b.docx"          # real documents
export DOCSIGHT_BENCH_ABUSE="/path/imagebomb.docx:/path/zipbomb.docx:/path/deepxml.docx"
systemd-run --user --scope -p MemoryMax=256M -p MemorySwapMax=0 \
  --setenv=DOCSIGHT_BENCH_DOCX="$DOCSIGHT_BENCH_DOCX" \
  --setenv=DOCSIGHT_BENCH_ABUSE="$DOCSIGHT_BENCH_ABUSE" \
  dotnet benchmarks/DocSight.Benchmarks/bin/Release/net10.0/DocSight.Benchmarks.dll \
  --rss --set real --parallel 64 --rounds 10
```

The comparison with other converters uses a separate harness. It is in
[the benchmark gist](https://gist.github.com/MagnusS0/3b9c645fe234a955f0aefe95d6903166).
