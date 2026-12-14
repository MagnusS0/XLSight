# PptSight performance

The numbers below come from a Release build of commit 6a55844 on an Intel Core i9-14900K (32 logical cores, 64 GB) running Linux 7.0
(`7.0.0-44-generic`), with .NET SDK 10.0.116, runtime 10.0.16, BenchmarkDotNet 0.15.8 and rustc 1.98.0, measured on 2026-12-14. Peak RSS
(resident set size) is the most physical memory that the process held at one time, from `/usr/bin/time -v` or `VmHWM`. All numbers keep
the package in the page cache, so they show CPU cost, not disk speed. The machine had no other load that mattered: the harness waits while the one-minute load average is 4 or
more, and the average stayed between 2 and 3.5. They are one run on one machine: read differences of a few percent as noise.

The real decks are not in the repository. The sets are:

| Set | Files | Content |
|---|---:|---|
| Library sample | 1,189 | Test files of open-source projects (LibreOffice, Apache POI, Open XML SDK, python-pptx and others), including 9 damaged or hostile files |
| pptxboss-equivalent subset | 888 | Test files from the same kind of sources that pptxboss uses for its own benchmark |
| Real-world sample | 200 | Public decks from Zenodo, GOV.UK and US government sites, drawn by size and producer |
| Large stratum | 10 | Public decks of 55 to 239 MB, mostly media |

The library sample and the subset overlap. The library sample is mostly tiny files, so process start, tiering and fixed costs weigh most
there.

## Comparison with other converters

The benchmark converts each file with PptSight and three Rust libraries:
[anydoc](https://github.com/firecrawl/anydoc) 0.2.5, [office_oxide](https://github.com/yfedoseev/office_oxide)
0.1.17 (`Document::open` and `to_markdown()`, default features) and [pptxboss](https://github.com/4thel00z/pptxboss) 2.4.0 (`pptxboss-core`,
commit `c22230cb`, `Document::open(path).with_threads(1)` and `markdown()` with speaker notes on, as PptSight writes them by default).
Each library takes a file path and returns the whole Markdown. The method follows
[the DocSight comparison](docsight-performance.md#comparison-with-other-converters): one process for each library and set, one thread,
one untimed pass that records the status of each file, then timed passes, and the median of the passes for each file. A file that runs for
more than 30 s ends the run. "Files/s" and "MB/s" divide the number of files and the size of the files by the total time. Peak RSS is for
the whole process, with the runtime and the file list, and it covers many conversions: for .NET it includes the heap that the garbage
collector keeps between conversions, and a Rust process returns memory as it drops it. The column is therefore not the memory of one
conversion and not like for like between PptSight and the Rust libraries; [One deck per process](#one-deck-per-process-all-four-converters)
measures that. The Rust libraries use their own release profiles.

- PptSight with Native AOT (speed, `linux-x64`), pptxboss, office_oxide and anydoc run pinned to one core (`taskset -c 4`) with 5 timed
  passes (3 for office_oxide and anydoc).
- PptSight with JIT is the self-contained build with tiered compilation. It runs without pinning, because the tiered JIT compiles hot
  methods on a background thread, and one pinned core makes that thread compete with the conversion. Pinned, the JIT row was 4 to 5 times
  slower on the small files.
- "Empty" means no error and no visible output. "Error" means a typed error or an exception.

**Real-world sample (200 files)**

| Library | OK files | Mean | p50 | p99 | Files/s | MB/s | Peak RSS |
|---|---:|---:|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 200 | 2.68 ms | 1.27 ms | 13.7 ms | 373 | 2,721 | 28 MiB |
| PptSight, JIT | 200 | 2.46 ms | 1.25 ms | 12.2 ms | 407 | 2,972 | 71 MiB |
| pptxboss | 200 | 2.06 ms | 1.00 ms | 10.3 ms | 485 | 3,543 | 40 MiB |
| office_oxide `to_markdown()` | 199 | 8.77 ms | 3.45 ms | 83.9 ms | 114 | 832 | 495 MiB |
| anydoc | 196 | 14.49 ms | 5.15 ms | 113.7 ms | 69 | 504 | 335 MiB |

**Library sample (1,189 files)**

| Library | OK files | Mean | p50 | p99 | Files/s | MB/s | Peak RSS |
|---|---:|---:|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 1,168 | 0.22 ms | 0.11 ms | 2.2 ms | 4,574 | 348 | 28 MiB |
| PptSight, JIT | 1,168 | 0.26 ms | 0.14 ms | 2.7 ms | 3,814 | 290 | 72 MiB |
| pptxboss | 1,169 | 0.14 ms | 0.06 ms | 1.7 ms | 6,942 | 529 | 11 MiB |
| office_oxide `to_markdown()` | 1,166 | 0.57 ms | 0.43 ms | 4.0 ms | 1,759 | 134 | 16 MiB |
| anydoc | 930 | 0.75 ms | 0.42 ms | 7.2 ms | 1,343 | 102 | 53 MiB |

**pptxboss-equivalent subset (888 files)**

| Library | OK files | Mean | p50 | p99 | Files/s | MB/s | Peak RSS |
|---|---:|---:|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 870 | 0.22 ms | 0.12 ms | 2.2 ms | 4,512 | 375 | 28 MiB |
| PptSight, JIT | 870 | 0.34 ms | 0.19 ms | 3.3 ms | 2,905 | 242 | 66 MiB |
| pptxboss | 871 | 0.14 ms | 0.06 ms | 1.6 ms | 6,935 | 577 | 11 MiB |
| office_oxide `to_markdown()` | 868 | 0.58 ms | 0.43 ms | 3.8 ms | 1,727 | 144 | 20 MiB |
| anydoc | 691 | 0.78 ms | 0.42 ms | 7.2 ms | 1,290 | 107 | 53 MiB |

**Large stratum (10 files, 5 timed passes)**

| Library | OK files | Mean | p50 | p99 | Peak RSS |
|---|---:|---:|---:|---:|---:|
| PptSight, Native AOT | 10 | 4.53 ms | 4.64 ms | 7.9 ms | 24 MiB |
| PptSight, JIT | 10 | 22.49 ms | 22.97 ms | 41.3 ms | 60 MiB |
| pptxboss | 10 | 3.67 ms | 3.46 ms | 6.7 ms | 6 MiB |
| office_oxide `to_markdown()` | 10 | 41.20 ms | 43.23 ms | 76.9 ms | 304 MiB |
| anydoc | 8 | 80.61 ms | 63.39 ms | 164.9 ms | 640 MiB |

Total time on the files that all five libraries converted, as a multiple of PptSight with Native AOT (1.00):

| Set | Files | pptxboss | PptSight JIT | office_oxide | anydoc |
|---|---:|---:|---:|---:|---:|
| Real-world sample | 195 | 0.77 | 0.91 | 2.80 | 5.15 |
| Library sample | 930 | 0.66 | 1.20 | 2.44 | 3.34 |
| pptxboss-equivalent subset | 691 | 0.65 | 1.56 | 2.46 | 3.44 |
| Large stratum | 8 | 0.81 | 4.99 | 7.36 | 12.78 |

Read the numbers with these limits:

- **pptxboss is faster than PptSight on every set**, by 1.2 to 1.5 times in total time, and its median is lower on every set (1.00 against
  1.27 ms on the real-world sample, 0.06 against 0.11 ms on the library sample). pptxboss reads each part whole, on one thread here, and it
  does not read the layouts and masters that PptSight reads to resolve placeholders and bullets. PptSight pays a cost for each part that it
  opens with `ZipArchive` and the BCL inflater, for several parts of each slide. On the real-world sample the mean also carries the large
  slides that the heading scan inflates twice ([Heading scan](#heading-scan)). pptxboss uses more memory than PptSight on the real-world
  sample (40 against 28 MiB) and less on the small files and on the large stratum (6 against 24 MiB). With one deck per process, pptxboss
  is lower than PptSight on nearly every deck (4.1 against 5.3 MiB on the large stratum), and higher only on decks with several MB of
  slide XML ([one deck per process](#one-deck-per-process-all-four-converters)).
- PptSight is faster than office_oxide (2.4 to 7.4 times in total time) and anydoc (3.3 to 12.8 times), and its peak RSS is a fraction of
  theirs on the real-world sample and the large stratum.
- The libraries do not write the same output. pptxboss does not resolve placeholders from layouts and masters and does not write sections.
  anydoc and office_oxide differ again. The comparison measures time, not quality. The files that a library did not convert are left out of
  the like-for-like totals.
- The JIT row of the large stratum includes tiering time, because 10 files with 5 passes do not warm the JIT. On the real-world sample, the
  JIT build is as fast as the Native AOT build, and on the small files it is slower.
- Pass rates: the library sample holds 9 files that are damaged or hostile, and every library must reject them. PptSight returns a typed
  error for 9 files of the library sample (8 `InvalidPackage`, 1 `Encrypted`) and writes no visible text for 12 more. pptxboss returns 5
  errors and 15 empty results, office_oxide 11 and 12, anydoc 24 and 235. anydoc rejects two files of the large stratum and one real-world
  file for its limit on embedded assets.
- The sets are small, so the MB/s of the large stratum is not shown: most of its bytes are media, which no library reads.

## Throughput and allocation

Measured with BenchmarkDotNet (`ConvertBenchmarks`, 3 warmups and 8 iterations, `MemoryDiagnoser`). A deck is converted from a `MemoryStream` with
`PptxDocument.ConvertToMarkdown` into a discarding `IBufferWriter<byte>`, or with `ConvertToString`.
The synthetic decks have a title and five two-run paragraphs on every slide and a small table on every
tenth slide.

| Deck | Mean (writer) | Allocated (writer) | Mean (`ConvertToString`) | Allocated (`ConvertToString`) |
|---|---:|---:|---:|---:|
| Fixture of 2 slides | 163 μs | 89.9 KB | 163 μs | 90.6 KB |
| Synthetic, 10 slides | 165 μs | 105 KB | 165 μs | 110 KB |
| Synthetic, 100 slides | 1.51 ms | 581 KB | 1.52 ms | 629 KB |
| Synthetic, 1,000 slides | 15.5 ms | 5.2 MB | 16.1 ms | 5.6 MB |
| Real deck, 24 slides, 1.0 MB file | 1.16 ms | 261 KB | 1.17 ms | 278 KB |
| Real deck, 691 slides, 0.9 MB file | 11.0 ms | 4.1 MB | 11.8 ms | 5.0 MB |

The time is about 15 μs for each synthetic slide. Allocation grows with the number of slides, at about 5 KB
for each slide, because PptSight opens each slide part and inflates it through a pooled stream. It does not
grow with the size of a slide, and the garbage collector reclaims it, as the next section shows.

## Peak RSS and deck size

Each deck of the large stratum was converted by itself from its path, with Native AOT and `/usr/bin/time -v`. A process that converts a
5-slide deck peaks at 5.5 MB.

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

Peak RSS follows the slide XML (correlation 0.88 with the number of slides and with the size of the slide XML) and not the size of the file
(0.22). A deck 4 times as large, because of its media, adds no memory. PptSight does not read a media part.

### One deck per process, all four converters

The comparison tables report the peak RSS of one process that converts a whole set, several times. That figure holds the runtime, the
file list, and for .NET the heap that the garbage collector keeps after many conversions, while a Rust process returns memory to the
allocator as it drops it. It is not the memory that one conversion needs, and it is not like for like between a .NET and a Rust process. This
section measures the same thing for each library: a minimal single-file driver per library opens one deck from its path, converts it,
discards the Markdown and exits. `/usr/bin/time -v` (`Maximum resident set size`) gives the peak, three runs for each deck, the
median of the three is shown, and the driver ran pinned to one core (`taskset -c 4`). The drivers make the calls of the comparison:

- PptSight, Native AOT (`linux-x64`, speed, self-contained): `PptxDocument.Open(path)` and `ConvertToMarkdown(Stream.Null)`.
- pptxboss 2.4.0 (`c22230cb`): `Document::open(path)`, `with_threads(1)`, `markdown()` with notes on.
- office_oxide 0.1.17: `Document::open(path)` and `to_markdown()`, default features.
- anydoc 0.2.5: `to_markdown(path)`.

The Rust drivers use the release profile of each library. "Floor" is the same binary started without an input, so it shows the fixed cost
of the runtime. The real-world rows are the 20 decks of the real-world sample with the most slide XML (0.8 to 34.4 MB, 75 MB in all),
not a random draw. An asterisk marks a deck that anydoc rejected (its limit on total bytes), so its peak is for a failed conversion. All
decks converted with the other three libraries. Peak RSS in MiB.

| | PptSight, Native AOT | pptxboss | office_oxide | anydoc |
|---|---:|---:|---:|---:|
| Floor (no input) | 4.0 | 2.0 | 2.0 | 3.1 |
| Large stratum, median of 10 decks | 5.3 | 4.1 | 118 | 202 |
| Large stratum, range | 4.8 to 6.1 | 2.7 to 5.5 | 6.9 to 256 | 92 to 495 |
| Real-world 20, median of 20 decks | 5.5 | 4.7 | 18.0 | 43.5 |
| Real-world 20, range | 4.7 to 9.0 | 4.0 to 36.2 | 6.8 to 363 | 10.8 to 309 |

**Large stratum**

| File | Slides | Slide XML | PptSight | pptxboss | office_oxide | anydoc |
|---:|---:|---:|---:|---:|---:|---:|
| 55 MB | 58 | 0.48 MB | 5.4 | 3.4 | 62.1 | 167.4 |
| 64 MB | 89 | 1.76 MB | 5.9 | 5.0 | 71.6 | 191.7 |
| 69 MB | 36 | 1.43 MB | 5.2 | 4.2 | 91.5 | 211.2 |
| 86 MB | 20 | 0.73 MB | 5.0 | 3.7 | 6.9 | 91.8 |
| 138 MB | 55 | 0.80 MB | 5.2 | 4.0 | 145.5 | 169.5 |
| 143 MB | 23 | 0.19 MB | 4.8 | 3.0 | 21.1 | 167.6 |
| 202 MB | 88 | 1.96 MB | 5.7 | 5.5 | 204.5 | 285.5 |
| 223 MB | 70 | 1.48 MB | 6.1 | 5.0 | 221.6 | 309.3 |
| 226 MB | 5 | 0.12 MB | 4.8 | 2.7 | 255.7 | 495.0* |
| 239 MB | 38 | 1.32 MB | 5.5 | 4.4 | 168.3 | 493.6* |

**Real-world sample, the 20 decks with the most slide XML**

| File | Slides | Slide XML | PptSight | pptxboss | office_oxide | anydoc |
|---:|---:|---:|---:|---:|---:|---:|
| 31 MB | 28 | 34.44 MB | 5.2 | 36.2 | 65.6 | 243.2 |
| 3 MB | 9 | 12.39 MB | 4.8 | 14.5 | 16.8 | 46.5 |
| 4 MB | 41 | 3.90 MB | 5.7 | 6.7 | 12.9 | 31.4 |
| 11 MB | 60 | 3.16 MB | 5.5 | 6.0 | 19.4 | 70.6 |
| 6 MB | 58 | 1.94 MB | 5.4 | 4.7 | 11.4 | 21.3 |
| 35 MB | 38 | 1.76 MB | 5.1 | 4.5 | 43.6 | 110.5 |
| 1 MB | 18 | 1.58 MB | 4.7 | 4.2 | 6.8 | 16.3 |
| 17 MB | 36 | 1.56 MB | 5.3 | 4.5 | 27.1 | 61.3 |
| 5 MB | 39 | 1.51 MB | 5.3 | 4.5 | 11.1 | 26.1 |
| 40 MB | 87 | 1.41 MB | 5.9 | 4.7 | 362.9 | 308.6* |
| 1 MB | 720 | 1.33 MB | 9.0 | 7.0 | 9.4 | 10.8 |
| 35 MB | 110 | 1.30 MB | 5.7 | 5.0 | 41.5 | 106.6 |
| 1 MB | 691 | 1.29 MB | 8.8 | 7.0 | 9.3 | 10.5 |
| 5 MB | 91 | 1.28 MB | 5.6 | 4.8 | 11.4 | 27.4 |
| 17 MB | 95 | 1.23 MB | 5.9 | 4.8 | 23.3 | 56.1 |
| 5 MB | 59 | 1.14 MB | 5.2 | 4.5 | 11.3 | 22.1 |
| 12 MB | 61 | 0.90 MB | 5.2 | 4.0 | 18.6 | 42.3 |
| 11 MB | 78 | 0.88 MB | 5.6 | 4.0 | 17.3 | 38.8 |
| 14 MB | 40 | 0.84 MB | 5.7 | 4.2 | 19.8 | 44.8 |
| 17 MB | 41 | 0.80 MB | 5.8 | 4.0 | 18.7 | 73.5 |

What the one-deck-per-process figures show:

- **pptxboss needs less memory than PptSight on every large deck and on 16 of the 20 real-world decks**, by 0.2 to 2.1 MiB, and 2 MiB
  of that is the lower floor (2.0 against 4.0 MiB). Above the floor the two are close: PptSight adds 0.8 to 2.1 MiB on the large
  stratum, pptxboss 0.7 to 3.5 MiB.
- pptxboss is higher on two decks with a lot of slide XML: 36.2 against 5.2 MiB on the deck with 34 MB of slide XML, and 14.5 against 4.8 MiB on
  the deck with 12 MB. It reads each part whole, so its memory follows the largest part. PptSight reads a part through a buffer and stays near 5 MiB.
  The two other decks where pptxboss is higher (6.7 against 5.7 and 6.0 against 5.5 MiB) have 3 to 4 MB of slide XML.
- PptSight peaks at 4.7 to 9.0 MiB on all 30 decks. The two highest are decks with 691 and 720 slides, so the peak follows the number of slides, as in
  the section above, and not the size of a slide or of the file.
- office_oxide and anydoc vary widely with the deck: 6.8 to 363 MiB and 10.8 to 495 MiB. On the large stratum office_oxide peaks at 1.4 to 53
  times and anydoc at 18 to 103 times the memory of PptSight. On the two decks with about 700 slides, office_oxide is within 0.6 MiB of
  PptSight (9.4 against 9.0 and 9.3 against 8.8 MiB) and anydoc within 2 MiB.
- The PptSight figures here are 0.6 to 2.2 MiB lower than the large-stratum table above, which came from a different driver. The floor is
  part of every PptSight figure: 4.0 of about 5.5 MiB.
- Against the comparison tables: the large stratum, whole process, was 24 MiB for PptSight and 6 MiB for pptxboss, and one conversion per process
  is 5.3 and 4.1 MiB. The 24 MiB includes the heap that the .NET garbage collector keeps after 10 decks and 5 passes, with the runtime
  and the file list. The real-world sample, whole process, was 28 MiB for PptSight and 40 MiB for pptxboss, and one conversion per process
  is 5.5 and 4.7 MiB, except for the few decks above where pptxboss goes higher. So the whole-process column compares the memory behavior of
  a .NET and a Rust process as much as the converters. For the memory that a conversion needs, read this section.

### Scaling with media, slide XML held

One real deck (24 slides, 0.33 MB of slide XML and relationships, 0.96 MB of media in 14 files) was rewritten with each media file replaced
by random bytes, stored without compression, at 1, 10, 100 and 400 times its size. The slide XML is the same in every file. Each file was
converted from its path with Native AOT in its own process (`/usr/bin/time -v`, three runs each):

| Media | File | Peak RSS (three runs) |
|---:|---:|---:|
| 1x | 1.1 MB | 6.3, 6.3, 6.1 MiB |
| 10x | 9.7 MB | 6.2, 6.2, 6.2 MiB |
| 100x | 96 MB | 6.0, 6.3, 6.0 MiB |
| 400x | 385 MB | 6.4, 6.2, 6.2 MiB |

The peak does not grow with the media: the spread between runs (0.4 MiB) is larger than any trend, and the limit of the plan, 5 MB growth
from 1x to 10x, is met by a wide margin.

### 64 concurrent conversions in 256 MB

The `--rss` mode of the benchmark program starts 64 threads, releases them together, and has worker `i` convert deck `(i + round) % 10`
from the large stratum for 10 rounds (640 conversions), with `PptxDocument.Open(path)` and a discarding writer. The run happened in a
cgroup scope with a hard limit of 256 MB and no swap, so exceeding the limit would have killed the process. Three runs gave a peak RSS of
187, 184 and 187 MB (`VmHWM`, with the JIT runtime and the benchmark host), 640 conversions each, 0 typed errors and 0 failures, in 1.6 to
1.7 s. Most of that peak is the zip directories of the 64 open archives ([Zip directory memory](#zip-directory-memory)) and the runtime.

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
| Development sample | 60 | 707 | 129 | 17.6% | 78% (untitled slides: 100%) |
| Real-world sample | 200 | 6,536 | 3,327 | 26.4% | 96% (untitled slides: 100%) |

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
an untitled heading in the scan as before, and the render pass reports it. The scan of such a slide does not report a nesting, namespace or group limit (`LimitExceeded`). The render pass hits the same limit when it
reads the whole part. When the output limit ends the slide before that, the scan reads the part for its limits at that point, so the conversion
fails. The bytes that a failed conversion wrote before the error can include the heading and the first shapes of that one slide.

### Skipped content

The reader hides the children of a shape that the caller skips, and elements of namespaces that it does not read.
70% to 87% of the start tags of a slide are in such content. One loop in `OoxmlReader` now handles the tags of hidden content:
it pushes a frame for each start tag that has content, matches each end tag by name as before, and returns to the general path when an end tag
closes an element that is shown. Unmatched end tags, outer end tags, elements still open at the end of the part and the nesting limit behave as they did.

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
[DocSight benchmark harness](https://gist.github.com/MagnusS0/3b9c645fe234a955f0aefe95d6903166). It reads a file with one path on each line
and writes one row for each file (path, size, status, out bytes, median time):

```bash
dotnet publish benchmarks/PptSight.Harness -c Release -p:AotBuild=true -o build/aot   # Native AOT
dotnet publish benchmarks/PptSight.Harness -c Release -o build/jit                    # JIT, self-contained
/usr/bin/time -v taskset -c 4 build/aot/PptSight.Harness --files list.txt --out result.tsv --passes 5
/usr/bin/time -v build/jit/PptSight.Harness --files list.txt --out result.tsv --passes 5
```

`--mode string` times `ConvertToString` instead of a counting stream. The harness for the other libraries is the Rust code of the gist,
which keeps the same protocol, with one binary for each library. The pptxboss binary calls `Document::open(path)`, `with_threads(1)` and
`markdown(&MarkdownOptions { notes: true, ..Default::default() })` and drops the result inside the timed call.

The one-deck-per-process run uses a driver of a few lines for each library (the calls listed in
[One deck per process](#one-deck-per-process-all-four-converters)), started once for each deck with
`/usr/bin/time -v taskset -c 4 driver path.pptx`, three times, and once without a path for the floor. The Rust drivers are release builds with
the profile of each library. The 20 real-world decks are the 20 with the most slide XML in the real-world sample.

The scaling run rewrites one deck with `zipfile` in Python (every `ppt/media/` entry replaced by random bytes of 1, 10, 100 and 400 times
its size, stored), keeps all other entries, and converts each result in its own process.
