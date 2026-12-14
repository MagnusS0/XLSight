# PptSight performance

PptSight converts a typical public deck in about 1 ms and needs about 5 MiB of resident memory for one conversion. That memory grows slowly
with the number of slides and does not grow with the size of the file or with its media. [pptxboss](https://github.com/4thel00z/pptxboss) is 1.2 to 1.5 times faster and
uses less memory on most decks. The sections below give the numbers and the method.

The numbers come from a Release build of commit 6a55844 on an Intel Core i9-14900K (32 logical cores, 64 GB) running Linux 7.0
(`7.0.0-44-generic`), with .NET SDK 10.0.116, runtime 10.0.16, BenchmarkDotNet 0.15.8 and rustc 1.98.0, measured on 2026-12-14. Peak
RSS (resident set size) is the most physical memory that the process held at one time, from `/usr/bin/time -v` or `VmHWM`. The package
is in the page cache, so the numbers show CPU cost, not disk speed. They are one run on one machine: read differences of a few percent
as noise.

The real decks are not in the repository:

| Set | Files | Content |
|---|---:|---|
| Real-world sample | 200 | Public decks from Zenodo, GOV.UK and US government sites, drawn by size and producer |
| Library sample | 1,189 | Test files of open-source projects (LibreOffice, Apache POI, Open XML SDK, python-pptx and others), including 9 damaged or hostile files. Mostly tiny files |
| Large stratum | 10 | Public decks of 55 to 239 MB, mostly media |

## Comparison with other converters

The benchmark converts each file with PptSight and three Rust libraries: [anydoc](https://github.com/firecrawl/anydoc) 0.2.5,
[office_oxide](https://github.com/yfedoseev/office_oxide) 0.1.17 (`to_markdown()`, default features) and pptxboss 2.4.0 (`with_threads(1)`,
speaker notes on, as PptSight writes them by default). Each library takes a file path and returns the whole Markdown. The method follows
[the DocSight comparison](docsight-performance.md#comparison-with-other-converters): one process for each library and set, one thread
(pinned to one core, except the JIT row), one untimed pass, then 5 timed passes (3 for office_oxide and anydoc), and the median for each
file. PptSight with JIT is the self-contained build with tiered compilation. It runs unpinned, because the JIT compiles hot methods on a
background thread. "OK files" counts files that converted without an error and wrote visible text. A file that converts without an error but writes no visible
text (for example a presentation of pictures only) is "empty", not "OK", and a file that fails with an error is not "OK" either.

**Real-world sample (200 files)**

| Library | OK files | Mean | p50 | p99 | Files/s | Process peak RSS |
|---|---:|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 200 | 2.68 ms | 1.27 ms | 13.7 ms | 373 | 28 MiB |
| PptSight, JIT | 200 | 2.46 ms | 1.25 ms | 12.2 ms | 407 | 71 MiB |
| pptxboss | 200 | 2.06 ms | 1.00 ms | 10.3 ms | 485 | 40 MiB |
| office_oxide | 199 | 8.77 ms | 3.45 ms | 83.9 ms | 114 | 495 MiB |
| anydoc | 196 | 14.49 ms | 5.15 ms | 113.7 ms | 69 | 335 MiB |

**Library sample (1,189 files)**

| Library | OK files | Mean | p50 | p99 | Files/s | Process peak RSS |
|---|---:|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 1,168 | 0.22 ms | 0.11 ms | 2.2 ms | 4,574 | 28 MiB |
| pptxboss | 1,169 | 0.14 ms | 0.06 ms | 1.7 ms | 6,942 | 11 MiB |
| office_oxide | 1,166 | 0.57 ms | 0.43 ms | 4.0 ms | 1,759 | 16 MiB |
| anydoc | 930 | 0.75 ms | 0.42 ms | 7.2 ms | 1,343 | 53 MiB |

Total time on the files that all libraries converted, as a multiple of PptSight with Native AOT (1.00):

| Set | Files | pptxboss | PptSight JIT | office_oxide | anydoc |
|---|---:|---:|---:|---:|---:|
| Real-world sample | 195 | 0.77 | 0.91 | 2.80 | 5.15 |
| Library sample | 930 | 0.66 | 1.20 | 2.44 | 3.34 |
| Large stratum | 8 | 0.81 | 4.99 | 7.36 | 12.78 |

- **pptxboss is faster than PptSight on every set**, by 1.2 to 1.5 times in total time. It reads each part whole and does not read the
  layouts and masters that PptSight reads to resolve placeholders and bullets.
- PptSight is faster than office_oxide (2.4 to 7.4 times in total time) and anydoc (3.3 to 12.8 times).
- The libraries do not write the same output. pptxboss does not resolve placeholders from layouts and masters and does not write
  sections. The comparison measures time, not quality, and leaves out the files that a library did not convert.
- The library-sample table has no JIT row. Its files are mostly tiny, and the total-time table gives the JIT multiple (1.20).
- The JIT row of the large stratum includes tiering time, because 10 files with 5 passes do not warm the JIT. On the real-world sample the
  JIT build is as fast as Native AOT.
- On the library sample, PptSight returns a typed error for 9 files (8 `InvalidPackage`, 1 `Encrypted`; they are the damaged or hostile files)
  and converts 12 more without visible text. Those 12 are the "empty" count: they are not misses, because they have no text to write.
  anydoc rejects two files of the large stratum and one real-world file for its limit on embedded assets.
- The process peak RSS column covers the runtime, the file list and many conversions. It is not the memory of one conversion; see the
  next section.

## Memory

### One deck per process

For .NET, the whole-process figures above include the heap that the garbage collector keeps between conversions, and a Rust process
returns memory as it drops it. The like-for-like comparison is therefore one deck per process: a minimal driver per library opens one deck
from its path, converts it, discards the Markdown and exits. The peak is the median of three runs (`/usr/bin/time -v`, pinned to one
core), in MiB. PptSight uses Native AOT. "Floor" is the same binary started without an input. The real-world rows are the 20 decks of the
real-world sample with the most slide XML (0.8 to 34.4 MB), not a random draw. anydoc rejected 3 of the 30 decks for its limit on total
bytes, so those peaks are for a failed conversion.

| | PptSight | pptxboss | office_oxide | anydoc |
|---|---:|---:|---:|---:|
| Floor (no input) | 4.0 | 2.0 | 2.0 | 3.1 |
| Large stratum, median of 10 decks | 5.3 | 4.1 | 118 | 202 |
| Large stratum, range | 4.8 to 6.1 | 2.7 to 5.5 | 6.9 to 256 | 92 to 495 |
| Real-world 20, median of 20 decks | 5.5 | 4.7 | 18.0 | 43.5 |
| Real-world 20, range | 4.7 to 9.0 | 4.0 to 36.2 | 6.8 to 363 | 10.8 to 309 |

- **pptxboss needs less memory than PptSight on every large deck and on 16 of the 20 real-world decks**, by 0.2 to 2.1 MiB. 2 MiB of
  that is the lower floor. Above the floor the two are close.
- pptxboss is higher on decks with a lot of slide XML: 36.2 against 5.2 MiB on the deck with 34 MB of slide XML, and 14.5 against 4.8 MiB
  on the deck with 12 MB. It reads each part whole, so its memory follows the largest part. PptSight reads a part through a buffer and
  stays near 5 MiB.
- PptSight peaks at 4.7 to 9.0 MiB on all 30 decks. The two highest are the decks with 691 and 720 slides: the peak follows the number
  of slides, not the size of a slide or of the file.
- office_oxide and anydoc vary widely with the deck. On the large stratum office_oxide peaks at 1.4 to 53 times and anydoc at 18 to 103
  times the memory of PptSight.

### Memory does not grow with media

One real deck (24 slides, 0.33 MB of slide XML, 0.96 MB of media) was rewritten with each media file replaced by random bytes, stored
without compression, at 1, 10, 100 and 400 times its size. Each file was converted from its path with Native AOT in its own process
(three runs each):

| Media | File | Peak RSS (three runs) |
|---:|---:|---|
| 1x | 1.1 MB | 6.3, 6.3, 6.1 MiB |
| 10x | 9.7 MB | 6.2, 6.2, 6.2 MiB |
| 100x | 96 MB | 6.0, 6.3, 6.0 MiB |
| 400x | 385 MB | 6.4, 6.2, 6.2 MiB |

The spread between runs (0.4 MiB) is larger than any trend, because PptSight does not read a media part. On the large stratum (55 to
239 MB, mostly media) the peak is 5.4 to 8.2 MiB, and it follows the slide XML (correlation 0.88) and not the file size (0.22).

### 64 concurrent conversions in 256 MiB

The `--rss` mode of the benchmark program starts 64 threads and converts the 10 decks of the large stratum for 10 rounds (640
conversions), with `PptxDocument.Open(path)` and a discarding writer. The run happened in a cgroup scope with a hard limit of 256 MiB and
no swap, so exceeding the limit would have killed the process. Three runs gave a peak RSS of 187, 184 and 187 MiB (`VmHWM`, with the JIT
runtime and the benchmark host), with 640 conversions, 0 typed errors and 0 failures in each run, in 1.6 to 1.7 s. Most of that peak is the
runtime and the zip directories of the 64 open archives. `ZipArchive` keeps about 440 bytes for each entry, and PptSight accepts up to
4,096 entries, so the worst case is about 110 MiB of managed memory for the directories of 64 concurrent conversions. A real deck has
about 5.5 entries for each slide.

## Throughput and allocation

BenchmarkDotNet (`ConvertBenchmarks`, 3 warmups and 8 iterations, `MemoryDiagnoser`) converts a deck from a `MemoryStream` with
`PptxDocument.ConvertToMarkdown` into a discarding `IBufferWriter<byte>`. The synthetic decks have a title and five two-run paragraphs on
every slide and a small table on every tenth slide.

| Deck | Mean | Allocated |
|---|---:|---:|
| Synthetic, 10 slides | 165 μs | 105 KB |
| Synthetic, 1,000 slides | 15.5 ms | 5.2 MB |
| Real deck, 24 slides, 1.0 MB file | 1.16 ms | 261 KB |
| Real deck, 691 slides, 0.9 MB file | 11.0 ms | 4.1 MB |

The time is about 15 μs for each synthetic slide, and allocation is about 5 KB for each slide. `ConvertToString` allocates 1% to 22% more
than the writer overload.

## Reproduce

To measure on your own decks, set `PPTSIGHT_BENCH_PPTX` to a list of paths (separated by `:`) and run `ConvertBenchmarks` from `benchmarks/PptSight.Benchmarks`
after a Release build. The commands for the other measurements are in the contributor section below.

## Contributors: reproduce the measurements

```bash
dotnet build benchmarks/PptSight.Benchmarks -c Release
export PPTSIGHT_BENCH_PPTX="/path/a.pptx:/path/b.pptx"
cd benchmarks/PptSight.Benchmarks
dotnet bin/Release/net10.0/PptSight.Benchmarks.dll --filter "*ConvertBenchmarks*"
```

`ConvertBenchmarks` always runs the committed fixture and three synthetic decks, and adds one case for each path in
`PPTSIGHT_BENCH_PPTX`. Run the commands from the project directory: BenchmarkDotNet looks for the project file under the working
directory.

`--rss` runs the concurrent test:

```bash
systemd-run --user --scope -p MemoryMax=256M -p MemorySwapMax=0 \
  --setenv=PPTSIGHT_BENCH_PPTX="$PPTSIGHT_BENCH_PPTX" \
  dotnet benchmarks/PptSight.Benchmarks/bin/Release/net10.0/PptSight.Benchmarks.dll \
  --rss --parallel 64 --rounds 10
```

`--heading-scan list.txt --passes 7` times the heading pass of the conversion for each file in a list with one path on each line. It is a
tool for working on PptSight, and no number on this page comes from it.

The comparison uses `benchmarks/PptSight.Harness`, a port of the
[DocSight benchmark harness](https://gist.github.com/MagnusS0/3b9c645fe234a955f0aefe95d6903166), with Rust drivers of the same protocol
for the other libraries (in the gist). It reads a file with one path on each line and writes one row for each file:

```bash
dotnet publish benchmarks/PptSight.Harness -c Release -p:AotBuild=true -o build/aot   # Native AOT
/usr/bin/time -v taskset -c 4 build/aot/PptSight.Harness --files list.txt --out result.tsv --passes 5
```

Publish without `-p:AotBuild=true` for the JIT build. The one-deck-per-process run starts a driver of a few lines for each library once
for each deck, three times, with `/usr/bin/time -v taskset -c 4 driver path.pptx`.
