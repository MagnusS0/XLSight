# DocSight performance

Measured on an Intel Core i9-14900K (32 logical cores, 64 GB) running Linux, using Release builds
with .NET 10.0.15 (SDK 10.0.115) and BenchmarkDotNet 0.15.8. Each section names the date and the
revision of its measurements. Peak RSS (resident set size) is the most physical memory the process
held at one time. The other benchmarks in the repository measure XLSight; see
[Performance](performance.md) for that methodology.

The real documents are not in the repository. They are the five Word documents with the largest
main part in a public corpus: three questionnaires (70, 55 and 22 MB of XML), a 24 MB thesis with
little redundancy, and 9 MB of collated minutes. All numbers keep the package in memory or in the
page cache, so they show CPU cost, not disk speed.

## Throughput

Measured on 2026-12-07 at revision `0b24046`.

Each document is converted three ways: inflate the part and discard it (the floor), inflate and
run the internal XML lexer over it, and run `DocxMarkdown.Convert` into a discarding `IBufferWriter<byte>`.
"XML MB/s" is the uncompressed size of `word/document.xml` divided by the mean time. The ratio is
to inflate. Allocated includes the `ZipArchive` that every run opens.

| Document (XML size) | Level | Mean | XML MB/s | Ratio | Allocated |
|---|---|---:|---:|---:|---:|
| HBM4EU (70 MB) | inflate | 38.9 ms | 1798 | 1.00 | 86.8 KB |
| | lex | 69.5 ms | 1005 | 1.79 | 22.9 KB |
| | convert | 118.9 ms | 588 | 3.06 | 220 KB |
| HBM4EU (55 MB) | inflate | 32.5 ms | 1701 | 1.00 | 87.9 KB |
| | lex | 57.6 ms | 960 | 1.77 | 24.0 KB |
| | convert | 99.1 ms | 558 | 3.05 | 197 KB |
| HBM4EU (22 MB) | inflate | 12.4 ms | 1765 | 1.00 | 87.4 KB |
| | lex | 21.4 ms | 1020 | 1.73 | 23.5 KB |
| | convert | 36.9 ms | 592 | 2.98 | 191 KB |
| Thesis (24 MB) | inflate | 63.1 ms | 376 | 1.00 | 91.6 KB |
| | lex | 63.7 ms | 373 | 1.01 | 28.8 KB |
| | convert | 64.5 ms | 368 | 1.02 | 116 KB |
| GOV.UK minutes (9 MB) | inflate | 2.0 ms | 4652 | 1.00 | 85.0 KB |
| | lex | 8.9 ms | 1060 | 4.39 | 21.2 KB |
| | convert | 22.4 ms | 422 | 11.03 | 502 KB |

- On typical documents the XML lexer costs about 0.8 times inflate on top of inflate, and the full
  conversion about 2 times inflate on top of it. Conversion runs at 420 to 590 MB/s of XML.
- The thesis XML compresses only 1.5 to 1 (inflate runs at 376 MB/s), so every level is bound by
  inflate. The GOV.UK XML compresses about 34 to 1, which makes inflate nearly free and
  exposes the cost of lexing and conversion; its ratio is the worst case, not the typical one.
- Convert allocates 0.1 to 0.5 MB per document of any size, against 5 to 70 MB of lexed XML.

## Allocation per warm conversion

Measured on 2026-12-07 at revision `0b24046`.

The benchmark grows one synthetic document by 5,000 times: 100, 10,000 and 500,000 two-run
paragraphs, with a small table every 500 paragraphs. The source is 17 KB, 1.7 MB and 85 MB of XML. The benchmark
converts from a `MemoryStream` into a discarding writer after three warmup iterations.

| Body | Mean | Allocated |
|---|---:|---:|
| 100 paragraphs | 101 μs | 36.15 KB |
| 10 k paragraphs | 9.27 ms | 36.15 KB |
| 500 k paragraphs | 470 ms | 36.15 KB |

Allocated is the same to the hundredth of a kilobyte. Buffers come from the pool, and nothing
scales with the body. The 36 KB is the fixed cost of opening the package.

## Peak RSS under 64 concurrent conversions

The `--rss` mode of the benchmark program starts 64 threads, releases them together, and has each
convert large files from disk with `DocxMarkdown.Convert(path, writer)`. Worker `i` converts file
`(i + round) % n`, for 10 rounds: 640 conversions. The output goes to a discarding writer. A
sampler thread records `VmRSS` every 20 ms, and the report prints `VmHWM` from
`/proc/self/status`, which is the kernel's peak RSS.

The runs happened inside a cgroup scope with a hard limit of 256 MB and no swap, so exceeding the
limit would have killed the process:

```bash
export DOCSIGHT_BENCH_DOCX="/path/a.docx:/path/b.docx"          # real documents
export DOCSIGHT_BENCH_ABUSE="/path/imagebomb.docx:/path/zipbomb.docx:/path/deepxml.docx"
systemd-run --user --scope -p MemoryMax=256M -p MemorySwapMax=0 \
  --setenv=DOCSIGHT_BENCH_DOCX="$DOCSIGHT_BENCH_DOCX" \
  --setenv=DOCSIGHT_BENCH_ABUSE="$DOCSIGHT_BENCH_ABUSE" \
  dotnet benchmarks/DocSight.Benchmarks/bin/Release/net10.0/DocSight.Benchmarks.dll \
  --rss --set real --parallel 64 --rounds 10
```

| Set | Peak RSS (median of 3) | Range | Conversions | Unexpected failures |
|---|---:|---|---:|---:|
| 5 real documents | 135 MB | 133 to 138 MB | 640 | 0 |
| 4 documents with equations (46, 18, 18 and 0.5 MB) | 118 MB | 117 to 118 MB | 640 | 0 |
| 5 documents with charts or SmartArt (24, 2.3, 2.1, 1.0 and 0.7 MB) | 146 MB | 144 to 164 MB | 640 | 0 |
| 3 abuse documents[^1] | 116 MB | 114 to 118 MB | 640 | 0 |
| real and abuse documents mixed[^1] | 139 MB | 137 to 140 MB | 640 | 0 |

[^1]: These runs used a `GCHeapHardLimit` of 256 MB in addition to the cgroup limit.

Measured on 2026-12-09 at revision `951a034`, three runs for each set. Compared with the earlier
measurement (2026-12-07 and 2026-12-08), the equation set (126 to 118 MB) and the abuse set (127 to
116 MB) moved down by more than 5%. The real set (133 to 135 MB), the chart set (152 to 146 MB) and
the mixed set (139 to 139 MB) moved by 5% or less. The chart set is the least stable: one run
peaked at 164 MB, and the other two at 144 and 146 MB. Throughput is not measured in this table.

The abuse documents are `imagebomb` (a 192 MB PNG in `word/media`), `zipbomb` (a 201 MB main part
that compresses 1000 to 1) and `deepxml` (280 KB of deeply nested elements). `zipbomb` and
`deepxml` fail with a `DocSightException` of kind `LimitExceeded` (426 of 640 conversions in the
abuse run). `imagebomb` converts without error, because DocSight never inflates a media part, and
it adds no memory. Every set stays below the 256 MB limit.

## Input stream kind

64 concurrent conversions on the thread pool of one real document (`Task.Run` per conversion),
output to `Stream.Null`, five iterations. Measured on 2026-12-07 at revision `0b24046`. Every
method reads its input synchronously: `ConvertAsync` is asynchronous only when it opens the
package and when it writes the output.

| Method | 55 MB XML | 70 MB XML | Allocated (70 MB) |
|---|---:|---:|---:|
| `Convert` from `MemoryStream` (baseline) | 504 ms | 525 ms | 13.8 MB |
| `Convert` from `FileStream` | 516 ms | 528 ms | 14.1 MB |
| `ConvertAsync` from `MemoryStream` | 490 ms | 567 ms | 13.8 MB |
| `ConvertAsync` from `FileStream` | 501 ms | 662 ms | 14.2 MB |
| `ConvertAsync(path, ...)` | 466 ms | 572 ms | 14.2 MB |

The differences are inside the noise (the error bars reach 100 to 460 ms on a shared machine).
The aggregate is 64 documents in about 0.5 s, 8.5 GB/s of XML on 32 logical cores. Each
conversion allocates about 215 KB. The numbers show three things:

- A `FileStream` costs the same as a `MemoryStream` when the file is in the page cache, and it
  does not hold the package in memory. Use it, or the path overloads, for large files.
- `ConvertAsync` gives no throughput gain because its read path is synchronous by design. It
  frees the calling thread only while the output stream is slow. It does not help against slow
  input.
- Every run here reads from the page cache. A cold disk or a network stream would read
  synchronously on a pool thread in all five methods.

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
| Numbering and style tables | Fixed counts, at most about 0.8 MiB for numbering | DocSight reads them before the body. A part that passes a limit fails with a `LimitExceeded` error. |
| Input parts | 128 MiB for the main part, 32 MiB for other parts, 512 to 1 inflate ratio above 8 MiB | A part that passes a limit fails with a `LimitExceeded` error. |

Buffers come from `ArrayPool<byte>` and return to it when the conversion ends. Memory does not
depend on the number of tables, paragraphs or images. Use `MaxOutputBytes` to bound the output
as well ([Converting Word documents](docsight-converting.md#options)).

## Reproduce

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
