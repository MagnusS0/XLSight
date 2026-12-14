# PptSight performance

PptSight is in development. The numbers below come from a Release build on an Intel Core i9-14900K
(32 logical cores, 64 GB) running Linux, with .NET SDK 10.0.116, runtime 10.0.16 and
BenchmarkDotNet 0.15.8, measured on 2026-12-14. The PptSight Native AOT and pptxboss rows of the comparison use one pinned core and the median of
five timed passes. Peak RSS (resident set size) is the most physical
memory the process held at one time. All numbers keep the package in the page cache, so they show CPU
cost, not disk speed.

The real decks are not in the repository. The sets are:

| Set | Files | Content |
|---|---:|---|
| Library sample | 1,189 | Test files of open-source projects (LibreOffice, Apache POI, Open XML SDK, python-pptx and others), including 9 damaged or hostile files |
| pptxboss-equivalent subset | 888 | Test files from the same kind of sources that pptxboss uses for its own benchmark |
| Real-world sample | 200 | Public decks from Zenodo, GOV.UK and US government sites, drawn by size and producer |
| Large stratum | 10 | Public decks of 55 to 239 MB, mostly media |

## Comparison with other converters

The benchmark converts each file with PptSight and three Rust libraries:
[anydoc](https://github.com/firecrawl/anydoc) 0.2.5, [office_oxide](https://github.com/yfedoseev/office_oxide)
0.1.17 and [pptxboss](https://github.com/4thel00z/pptxboss) 2.4.0 (`pptxboss-core`, one thread, speaker notes on).
Each library takes a file path and returns the whole Markdown. The method follows
[the DocSight comparison](docsight-performance.md#comparison-with-other-converters): one thread, a
warm file cache, and the median of three timed passes for each file. "Files/s" and "MB/s" divide the
number of files and the size of the files by the total time. Peak RSS is for the whole process.

**Real-world sample (200 files)**

| Library | OK files | Mean | p50 | p99 | Files/s | MB/s | Peak RSS |
|---|---:|---:|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 200 | 2.97 ms | 1.27 ms | 14.3 ms | 336 | 2,455 | 27 MiB |
| PptSight, JIT | 200 | 3.24 ms | 1.52 ms | 22.8 ms | 309 | 2,254 | 64 MiB |
| pptxboss | 200 | 1.96 ms | 0.95 ms | 9.5 ms | 511 | 3,730 | 40 MiB |
| office_oxide `to_markdown()` | 199 | 10.28 ms | 5.13 ms | 86.2 ms | 97 | 710 | 395 MiB |
| anydoc | 196 | 13.75 ms | 5.24 ms | 91.8 ms | 73 | 531 | 319 MiB |

**Library sample (1,189 files)**

| Library | OK files | Mean | p50 | p99 | Files/s | MB/s | Peak RSS |
|---|---:|---:|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 1,168 | 0.20 ms | 0.11 ms | 2.3 ms | 5,026 | 383 | 27 MiB |
| PptSight, JIT | 1,168 | 0.38 ms | 0.20 ms | 5.3 ms | 2,634 | 201 | 61 MiB |
| pptxboss | 1,169 | 0.14 ms | 0.06 ms | 1.6 ms | 7,354 | 560 | 11 MiB |
| office_oxide `to_markdown()` | 1,166 | 0.86 ms | 0.66 ms | 5.2 ms | 1,162 | 88 | 12 MiB |
| anydoc | 930 | 0.74 ms | 0.45 ms | 9.1 ms | 1,356 | 103 | 77 MiB |

**pptxboss-equivalent subset (888 files)**

| Library | OK files | Mean | p50 | p99 | Files/s | MB/s | Peak RSS |
|---|---:|---:|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 870 | 0.20 ms | 0.11 ms | 2.2 ms | 4,903 | 408 | 25 MiB |
| PptSight, JIT | 870 | 0.51 ms | 0.26 ms | 6.3 ms | 1,949 | 162 | 59 MiB |
| pptxboss | 871 | 0.14 ms | 0.06 ms | 1.5 ms | 7,287 | 606 | 11 MiB |
| office_oxide `to_markdown()` | 868 | 0.88 ms | 0.67 ms | 5.0 ms | 1,131 | 94 | 16 MiB |
| anydoc | 691 | 0.77 ms | 0.44 ms | 9.0 ms | 1,302 | 108 | 77 MiB |

**Large stratum (10 files, 3 timed passes)**

| Library | OK files | Mean | p50 | p99 | Peak RSS |
|---|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 10 | 4.67 ms | 5.54 ms | 7.8 ms | 24 MiB |
| PptSight, JIT | 10 | 31.18 ms | 30.09 ms | 53.9 ms | 58 MiB |
| pptxboss | 10 | 3.47 ms | 3.60 ms | 5.5 ms | 6 MiB |
| office_oxide `to_markdown()` | 10 | 47.09 ms | 51.34 ms | 84.7 ms | 281 MiB |
| anydoc | 8 | 84.41 ms | 56.89 ms | 98.0 ms | 725 MiB |

On the 200 real-world files, pptxboss took 0.66 times the total time of PptSight with Native AOT, and on
the 10 large files 0.74 times. The PptSight JIT, office_oxide and anydoc rows were not measured again. On the 195 real-world
files that all five libraries converted in the first run, office_oxide took 2.5 times and anydoc 3.6 times the total time of
PptSight with Native AOT of that run.
The two files that anydoc rejected exceed its limit for embedded assets. Read the numbers with these limits:

- The libraries do not write the same output. pptxboss does not resolve placeholders from layouts and
  masters and does not write sections. anydoc and office_oxide differ again. The comparison measures time,
  not quality.
- pptxboss reads each part whole and runs on one thread here. It is faster than PptSight on every set. The
  gap on small files is the cost of opening a part with `ZipArchive` and the BCL inflater, which PptSight pays
  for several parts of each slide, and of the layout and master that PptSight reads for inheritance and
  pptxboss does not. On the real-world sample the mean also carries the large slides that the heading scan
  inflates twice ([Heading scan](#heading-scan)).
- The library sample is mostly tiny files. Process start, tiering and fixed costs dominate there, and the
  JIT row of the large stratum includes tiering time, because 10 files with 3 passes do not warm it.
- The sets are small. The MB/s of the large stratum is not shown: most of those bytes are media, which no
  library reads.
- 9 files of the library sample are damaged or hostile, and every library must reject them.
  PptSight returns a typed error for 9 of them (8 `InvalidPackage`, 1 `Encrypted`), and 12 more files give
  no visible text.

## Throughput and allocation

Measured with BenchmarkDotNet (`ConvertBenchmarks`). A deck is converted from a `MemoryStream` with
`PptxDocument.ConvertToMarkdown` into a discarding `IBufferWriter<byte>`, or with `ConvertToString`.
The synthetic decks have a title and five two-run paragraphs on every slide and a small table on every
tenth slide.

| Deck | Mean (writer) | Allocated (writer) | Mean (`ConvertToString`) | Allocated (`ConvertToString`) |
|---|---:|---:|---:|---:|
| Fixture of 2 slides | 176 μs | 89.6 KB | 176 μs | 90.3 KB |
| Synthetic, 10 slides | 161 μs | 104 KB | 164 μs | 109 KB |
| Synthetic, 100 slides | 1.47 ms | 581 KB | 1.49 ms | 628 KB |
| Synthetic, 1,000 slides | 15.3 ms | 5.2 MB | 15.0 ms | 5.6 MB |
| Real deck, 24 slides, 1.0 MB file | 1.15 ms | 260 KB | 1.15 ms | 277 KB |
| Real deck, 691 slides, 0.9 MB file | 10.7 ms | 4.1 MB | 11.1 ms | 4.9 MB |

The time is about 15 μs for each synthetic slide. Allocation grows with the number of slides, at about 5 KB
for each slide, because PptSight opens each slide part and inflates it through a pooled stream. It does not
grow with the size of a slide, and the garbage collector reclaims it, as the next section shows.

## Peak RSS and deck size

Each deck of the large stratum was converted by itself from its path, with Native AOT and
`/usr/bin/time -v`. A process that converts a 5-slide deck peaks at 5.5 MB.

| File | Slides | Slide XML | Media | Peak RSS |
|---:|---:|---:|---:|---:|
| 55 MB | 58 | 0.48 MB | 55 MB | 6.2 MB |
| 64 MB | 89 | 1.76 MB | 64 MB | 7.9 MB |
| 69 MB | 36 | 1.43 MB | 73 MB | 6.3 MB |
| 86 MB | 20 | 0.73 MB | 111 MB | 5.9 MB |
| 138 MB | 55 | 0.80 MB | 138 MB | 6.9 MB |
| 143 MB | 23 | 0.19 MB | 143 MB | 5.4 MB |
| 202 MB | 88 | 1.96 MB | 201 MB | 7.9 MB |
| 223 MB | 70 | 1.48 MB | 222 MB | 8.2 MB |
| 226 MB | 5 | 0.12 MB | 226 MB | 5.5 MB |
| 239 MB | 38 | 1.32 MB | 240 MB | 7.1 MB |

Peak RSS follows the slide XML (correlation 0.88 with the number of slides and with the size of the slide
XML) and not the size of the file (0.22). A deck 4 times as large, because of its media, adds no memory.
PptSight does not read a media part.

Peak RSS under concurrency: the `--rss` mode of the benchmark program starts 64 threads, releases them
together, and has worker `i` convert deck `(i + round) % 10` from the large stratum for 10 rounds (640
conversions), with `PptxDocument.Open(path)` and a discarding writer. The run happened in a cgroup scope
with a hard limit of 256 MB and no swap, so exceeding the limit would have killed the process. Three runs
gave a peak RSS of 182, 175 and 173 MB (`VmHWM`, with the JIT runtime and the benchmark host), with 640
conversions and no failure.

## Heading scan

PptSight finds the heading of each slide in a first pass over the slide part, and then converts the slide
in a second pass ([PS-SLD-02](pptsight-markdown.md#ps-sld-02)). The first pass stops at the first title
that has text, so a slide with a title near the top is not read to its end. The lexer keeps the bytes
that it read in its 64 KiB buffer, and the second pass starts again from that buffer. A slide part that fits the
buffer is therefore inflated once. A part that fills the buffer, which is 1.4% of the real-world slides but 56% of
their XML, is inflated again for the second pass when the first pass read past the buffer. The table below
counts the bytes that a scan inflates on its own, and the share of the conversion that the scan takes when the second pass cannot reuse them.

`--heading-scan` of the benchmark program times one whole conversion and one scan of every slide for each
file (median of 7 passes), and counts the bytes that the scan inflates. The package open time is subtracted from
the scan time. The scan time is the most that the second pass could save, because the layout tables that the scan reads
stay in the cache of the conversion.

| Set | Decks | Slides | Slides without a title | Scan time, share of the conversion | Slide XML inflated by the scan |
|---|---:|---:|---:|---:|---:|
| Development sample | 60 | 707 | 129 | 18.9% | 78% (untitled slides: 100%) |
| Real-world sample | 200 | 6,536 | 3,326 | 30.1% | 96% (untitled slides: 100%) |

About half of the real-world slides have no title placeholder with text, and the scan reads those slides
to the end. That is why the scan inflates almost all the slide XML of that sample.

### Slides without a placeholder

A title is a placeholder, and a placeholder is an element named `ph`. After the root element, and before it
walks the shape tree, the scan searches the inflated bytes for `<` or `:`, then `ph`, then a space, `/` or `>`
(a vectorized byte search, with the bytes of a possible match kept across reads). A slide whose bytes hold no such
name is untitled, and the scan does not tokenize it. On the real-world sample, about 7 of every 32 slides have no placeholder at all,
and they carry 65% of the time that the scan took. A match that is not an element, such as a comment, a CDATA section
or an attribute value, only sends the slide to the full scan. A part larger than the lexer buffer is searched as it
inflates; when the name comes after the first 64 KiB, the part opens again for the full scan, and that open is charged
to the inflate budget like the others: such a slide is inflated three times. A conversion that ends at an output cap opens a part once more, uncharged, to check its limits.

The search changes no output, result field or error kind. Damage in a slide without a placeholder gives the slide
an untitled heading in the scan as before, and the render pass reports it. The scan used to hit a nesting, namespace or group limit
(`LimitExceeded`) of such a slide before any output of the slide. The render pass hits the same limit when it reads the whole part. When
the output limit ends the slide before that, the scan reads the part for its limits at that point, so the conversion fails as before.
The bytes that a failed conversion wrote before the error can now include the heading and the first shapes of that one slide.

### Skipped content

The reader hides the children of a shape that the caller skips, and elements of namespaces that it does not read.
70% to 87% of the start tags of a slide are in such content. One loop in `OoxmlReader` now handles the tags of hidden content:
it pushes a frame for each start tag that has content, matches each end tag by name as before, and returns to the general path when an end tag
closes an element that is shown. Unmatched end tags, outer end tags, elements still open at the end of the part and the nesting limit behave as they did.

### Effect

AOT harness (`benchmarks/PptSight.Harness`, one pinned core, 5 timed passes, mean of 3 runs), commit 1daa36a, then the
search, then both changes. Mean and p50 per file in ms, peak RSS of the whole process in MiB:

| Set | 1daa36a | With the search | With both | Peak RSS |
|---|---|---|---|---|
| Real-world (200) | 3.05 / 1.29 | 2.69 / 1.24 | 2.51 / 1.19 | 27 |
| Library sample (1,189) | 0.223 / 0.113 | 0.215 / 0.109 | 0.205 / 0.105 | 26 |
| pptxboss-equivalent (888) | 0.224 / 0.116 | | 0.207 / 0.110 | 27 |
| Large stratum (10) | 4.75 / 4.73 | 4.55 / 4.72 | 4.29 / 4.39 | 25 |

Per stage on the real-world sample (Native AOT, µs per file): heading scan 715 to 282, slide render 1,326 to 1,211, re-inflate of
a part that opened before 94 to 119 (the late `ph` of large slides), the rest unchanged. The whole conversion went from 3.17 to 2.63 ms with the
timers off. The numbers of the comparison tables above are from before these changes.

## Zip directory memory

PptSight bounds the central directory of a package by `MaxPackageEntries`, which is 4,096. `ZipArchive`
keeps about 440 bytes for each entry. Measured with 64 `ZipArchive` instances of one 4,096-entry zip held
open at the same time, on 64 threads:

| Case | Managed memory | Peak RSS |
|---|---:|---:|
| 1 archive | 1.7 MB | 46 MB |
| 64 archives | 108.8 MB (435 bytes for each entry) | 170 MB |
| 64 archives, 256 MB cgroup | 108.8 MB | 163 MB |

The worst case for entries is therefore about 109 MB of managed memory for 64 concurrent conversions. A
real deck has about 5.5 entries for each slide, and 98% of public decks have fewer than 630 entries.

## Reproduce

```bash
dotnet build benchmarks/PptSight.Benchmarks -c Release
export PPTSIGHT_BENCH_PPTX="/path/a.pptx:/path/b.pptx"
cd benchmarks/PptSight.Benchmarks
dotnet bin/Release/net10.0/PptSight.Benchmarks.dll --filter "*ConvertBenchmarks*"
dotnet bin/Release/net10.0/PptSight.Benchmarks.dll --heading-scan list.txt --passes 7
```

`ConvertBenchmarks` always runs the committed fixture and three synthetic decks. It adds one case for each
path in `PPTSIGHT_BENCH_PPTX`. `--heading-scan` reads a file with one path on each line. Run the commands from the
project directory: BenchmarkDotNet looks for the project file under the working directory.

The peak RSS run:

```bash
export PPTSIGHT_BENCH_PPTX="/path/a.pptx:/path/b.pptx"
systemd-run --user --scope -p MemoryMax=256M -p MemorySwapMax=0 \
  --setenv=PPTSIGHT_BENCH_PPTX="$PPTSIGHT_BENCH_PPTX" \
  dotnet benchmarks/PptSight.Benchmarks/bin/Release/net10.0/PptSight.Benchmarks.dll \
  --rss --parallel 64 --rounds 10
```

The comparison with other converters uses `benchmarks/PptSight.Harness`, a port of the
[DocSight benchmark harness](https://gist.github.com/MagnusS0/3b9c645fe234a955f0aefe95d6903166). It reads
a file with one path on each line and writes one row for each file:

```bash
dotnet publish benchmarks/PptSight.Harness -c Release -p:AotBuild=true -o build/aot   # Native AOT
dotnet publish benchmarks/PptSight.Harness -c Release -o build/jit                    # JIT
/usr/bin/time -v build/aot/PptSight.Harness --files list.txt --out result.tsv --passes 3
```

The harness for the other libraries is the Rust code of the gist, with `pptxboss-core` added.
