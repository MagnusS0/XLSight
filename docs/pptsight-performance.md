# PptSight performance

Measured on 2026-12-14 on an Intel Core i9-14900K running Linux, using a Release build of commit 6a55844 with .NET
10.0.16 (SDK 10.0.116). Peak RSS (resident set size) is the most physical memory the process held at one time. Files are
in the page cache, so the numbers show CPU cost, not disk speed. The decks are not in the repository:

| Set | Files | Content |
|---|---:|---|
| Real-world sample | 200 | Public decks from Zenodo, GOV.UK and US government sites, drawn by size and producer |
| Library sample | 1,189 | Test files of open-source projects (LibreOffice, Apache POI, Open XML SDK, python-pptx and others), including 9 damaged or hostile files. Mostly tiny files |
| Large stratum | 10 | Public decks of 55 to 239 MB, mostly media |

## Comparison with other converters

Each library converts a file path to the whole Markdown: one process per library and set, one thread pinned to one core
(the JIT build runs unpinned), one untimed pass, then the median of 5 timed passes per file (3 for office_oxide and
anydoc). Process peak RSS covers many conversions; for one conversion see [One deck per process](#one-deck-per-process).

> Rust 1.98.0: [anydoc](https://github.com/firecrawl/anydoc) 0.2.5; [office_oxide](https://github.com/yfedoseev/office_oxide) 0.1.17 (`to_markdown()`, default features); [pptxboss](https://github.com/4thel00z/pptxboss) 2.4.0 (`with_threads(1)`, speaker notes on, as PptSight writes them by default).

**Real-world sample (200 files)**

| Library | OK files[^ok] | Mean | p50 | p99 | Files/s | Process peak RSS |
|---|---:|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 200 | 2.68 ms | 1.27 ms | 13.7 ms | 373 | 28 MiB |
| PptSight, JIT | 200 | 2.46 ms | 1.25 ms | 12.2 ms | 407 | 71 MiB |
| pptxboss | 200 | 2.06 ms | 1.00 ms | 10.3 ms | 485 | 40 MiB |
| office_oxide | 199 | 8.77 ms | 3.45 ms | 83.9 ms | 114 | 495 MiB |
| anydoc | 196 | 14.49 ms | 5.15 ms | 113.7 ms | 69 | 335 MiB |

**Library sample (1,189 files)**

| Library | OK files[^ok] | Mean | p50 | p99 | Files/s | Process peak RSS |
|---|---:|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 1,168 | 0.22 ms | 0.11 ms | 2.2 ms | 4,574 | 28 MiB |
| pptxboss | 1,169 | 0.14 ms | 0.06 ms | 1.7 ms | 6,942 | 11 MiB |
| office_oxide | 1,166 | 0.57 ms | 0.43 ms | 4.0 ms | 1,759 | 16 MiB |
| anydoc | 930 | 0.75 ms | 0.42 ms | 7.2 ms | 1,343 | 53 MiB |

Total time on the files that all libraries converted, as a multiple of PptSight with Native AOT (1.00):

| Set | Files | PptSight JIT | pptxboss | office_oxide | anydoc |
|---|---:|---:|---:|---:|---:|
| Real-world sample | 195 | 0.91 | 0.77 | 2.80 | 5.15 |
| Library sample | 930 | 1.20 | 0.66 | 2.44 | 3.34 |
| Large stratum | 8 | 4.99 | 0.81 | 7.36 | 12.78 |

The comparison measures time, not quality: the outputs differ (PptSight resolves placeholders from layouts and masters
and writes sections; pptxboss does neither). The JIT multiple on the large stratum includes tiering time.

[^ok]: Converted without an error and wrote visible text. On the library sample PptSight returns a typed error for the 9
damaged or hostile files and converts 12 picture-only files without text.

## Memory

### One deck per process

Each driver converts one deck and exits; median peak of three runs, in MiB, PptSight with Native AOT. "Real-world 20" are
the 20 decks of the real-world sample with the most slide XML (0.8 to 34.4 MB). anydoc rejected 3 of the 30 decks.

| | PptSight | pptxboss | office_oxide | anydoc |
|---|---:|---:|---:|---:|
| Floor (no input) | 3.9 | 2.0 | 2.0 | 3.1 |
| Large stratum, median of 10 decks | 5.3 | 4.1 | 118 | 201 |
| Large stratum, range | 4.8 to 6.1 | 2.7 to 5.5 | 6.9 to 256 | 91.8 to 495 |
| Real-world 20, median of 20 decks | 5.5 | 4.7 | 18.0 | 43.5 |
| Real-world 20, range | 4.7 to 9.0 | 4.0 to 36.2 | 6.8 to 363 | 10.5 to 309 |

PptSight streams each part, so its peak follows the slide count (the highest are the decks with 691 and 720
slides). pptxboss reads each part
whole, so its peak follows the largest part (36.2 MiB is the deck with 34 MB of slide XML).

### Memory does not grow with media

One real deck (24 slides) with its media replaced by uncompressed random bytes at 1 to 400 times their size, Native AOT,
one process per run.

| Media | File | Peak RSS (three runs) |
|---:|---:|---|
| 1x | 1.1 MB | 6.3, 6.3, 6.1 MiB |
| 10x | 9.7 MB | 6.2, 6.2, 6.2 MiB |
| 100x | 96 MB | 6.0, 6.3, 6.0 MiB |
| 400x | 385 MB | 6.4, 6.2, 6.2 MiB |

### 64 concurrent conversions in 256 MiB

64 threads convert the 10 decks of the large stratum for 10 rounds (JIT), in a cgroup with a hard 256 MiB limit and no
swap. Three runs: peak RSS 187, 184 and 187 MiB, 640 conversions each, 0 failures, 1.6 to 1.7 s.

## Throughput and allocation

BenchmarkDotNet 0.15.8, 3 warmups and 8 iterations: `ConvertToMarkdown` from a `MemoryStream` into a discarding
`IBufferWriter<byte>`. Synthetic slides have a title and five paragraphs, and every tenth a small table.

| Deck | Mean | Allocated |
|---|---:|---:|
| Synthetic, 10 slides | 165 μs | 105 KB |
| Synthetic, 1,000 slides | 15.5 ms | 5.2 MB |
| Real deck, 24 slides, 1.0 MB file | 1.16 ms | 261 KB |
| Real deck, 691 slides, 0.9 MB file | 11.0 ms | 4.1 MB |

> **Allocated** is total managed allocation (BenchmarkDotNet), not peak RSS. `ConvertToString` allocates 1% to 22% more.

## Contributors: reproduce the measurements

`PPTSIGHT_BENCH_PPTX` adds real decks to `ConvertBenchmarks`. Run it from the project directory.

```bash
dotnet build benchmarks/PptSight.Benchmarks -c Release
export PPTSIGHT_BENCH_PPTX="/path/a.pptx:/path/b.pptx"
cd benchmarks/PptSight.Benchmarks
dotnet bin/Release/net10.0/PptSight.Benchmarks.dll --filter "*ConvertBenchmarks*"
```

The concurrent test:

```bash
systemd-run --user --scope -p MemoryMax=256M -p MemorySwapMax=0 \
  --setenv=PPTSIGHT_BENCH_PPTX="$PPTSIGHT_BENCH_PPTX" \
  dotnet benchmarks/PptSight.Benchmarks/bin/Release/net10.0/PptSight.Benchmarks.dll \
  --rss --parallel 64 --rounds 10
```

The comparison harness reads a list with one path per line and writes one row per file:

```bash
dotnet publish benchmarks/PptSight.Harness -c Release -p:AotBuild=true -o build/aot   # Native AOT
/usr/bin/time -v taskset -c 4 build/aot/PptSight.Harness --files list.txt --out result.tsv --passes 5
```

Publish without `-p:AotBuild=true` for the JIT build. The Rust drivers for the other libraries use the same protocol.
