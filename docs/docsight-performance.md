# DocSight performance

Measured on 2026-12-07 on an Intel Core i9-14900K (32 logical cores, 64 GB) running Linux, using
Release builds with .NET 10.0.15 (SDK 10.0.115) and BenchmarkDotNet 0.15.8. The measured tree is
`0b24046` plus the M1 work in progress (the sections up to the stream kinds; the section on text boxes and notes names its own tree). Peak RSS (resident set size) is the most physical memory
the process held at one time. The other benchmarks in the repository measure XLSight; see
[Performance](performance.md) for that methodology.

The real documents come from the local corpus, not from the repository: the five documents with
the largest `word/document.xml` parts from Zenodo and GOV.UK. Three of the Zenodo files are
HBM4EU questionnaires (70, 55 and 22 MB of XML); the fourth is a 24 MB thesis with little
redundancy; the GOV.UK file is 9 MB of collated minutes. All numbers keep the package in memory
(or in the page cache for files), so they show CPU cost, not disk speed.

## Lex and drive versus inflate

Each document is converted three ways: inflate the part and discard it (the floor), inflate and
run `XmlLexer` over it, and run `DocxMarkdown.Convert` into a discarding `IBufferWriter<byte>`.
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

- On typical documents the lexer costs about 0.8 times inflate on top of inflate, and the full
  conversion about 2 times inflate on top of it. Conversion runs at 420 to 590 MB/s of XML.
- The thesis XML compresses only 1.5 to 1 (inflate runs at 376 MB/s), so every level is bound by
  inflate. The GOV.UK XML compresses about 34 to 1, which makes inflate nearly free and
  exposes the cost of lexing and conversion; its ratio is the worst case, not the typical one.
- Convert allocates 0.1 to 0.5 MB per document of any size, against 5 to 70 MB of lexed XML.

## Allocation per warm conversion

One synthetic document grown by 5,000 times: 100, 10,000 and 500,000 two-run paragraphs, with a
small table every 500 paragraphs. The source is 17 KB, 1.7 MB and 85 MB of XML. The benchmark
converts from a `MemoryStream` into a discarding writer after three warmup iterations.

| Body | Mean | Allocated |
|---|---:|---:|
| 100 paragraphs | 101 μs | 36.15 KB |
| 10 k paragraphs | 9.27 ms | 36.15 KB |
| 500 k paragraphs | 470 ms | 36.15 KB |

Allocated is the same to the hundredth of a kilobyte. Buffers come from the pool, and nothing
scales with the body. The 36 KB is the fixed cost of opening the package.

## Peak RSS under 64 concurrent conversions

`--rss` mode of the benchmark program starts 64 dedicated threads, releases them together from a
barrier, and has each convert large files from disk with `DocxMarkdown.Convert(path, writer)`.
Worker `i` converts file `(i + round) % n`, for 10 rounds: 640 conversions. The output goes to a
discarding writer. A sampler thread records `VmRSS` every 20 ms, and the report prints `VmHWM`
from `/proc/self/status`, which is the kernel's peak RSS.

The runs happened inside a cgroup scope with a hard limit and no swap, so exceeding the limit
would have killed the process:

```bash
export DOCSIGHT_BENCH_DOCX="/path/a.docx:/path/b.docx"          # real documents
export DOCSIGHT_BENCH_ABUSE="/path/imagebomb.docx:/path/zipbomb.docx:/path/deepxml.docx"
systemd-run --user --scope -p MemoryMax=256M -p MemorySwapMax=0 \
  --setenv=DOCSIGHT_BENCH_DOCX="$DOCSIGHT_BENCH_DOCX" \
  --setenv=DOCSIGHT_BENCH_ABUSE="$DOCSIGHT_BENCH_ABUSE" \
  dotnet benchmarks/DocSight.Benchmarks/bin/Release/net10.0/DocSight.Benchmarks.dll \
  --rss --set real --parallel 64 --rounds 10
```

| Set | Limits | Peak RSS | Conversions | Unexpected failures | Throughput |
|---|---|---:|---:|---:|---|
| real, 5 files (172 MB of XML per round) | cgroup 256 MB | 129 MB | 640 | 0 | 119 conversions/s, 4.3 GB/s of XML |
| real | cgroup 256 MB and `GCHeapHardLimit` 256 MB | 128 MB | 640 | 0 | 131 conversions/s, 4.7 GB/s |
| real | `GCHeapHardLimit` 256 MB only | 122 MB | 640 | 0 | 152 conversions/s, 5.5 GB/s |
| real | none | 110 MB (3 rounds) | 192 | 0 | 74 conversions/s |
| abuse, 3 fixtures | cgroup 256 MB and `GCHeapHardLimit` 256 MB | 127 MB | 640 | 0 | 65 conversions/s |
| real and abuse mixed | cgroup 256 MB and `GCHeapHardLimit` 256 MB | 139 MB | 640 | 0 | 77 conversions/s |

The abuse fixtures are `imagebomb` (a 192 MB PNG in `word/media`), `zipbomb` (a 201 MB
`document.xml` that compresses 1000 to 1) and `deepxml` (280 KB of deeply nested elements).
`zipbomb` and `deepxml` fail with `DocSightException` of kind `LimitExceeded` (426 of 640
conversions in the abuse run). `imagebomb` converts without error, because DocSight never
inflates a media part, and it adds no memory. Peak RSS stays within 139 MB in every run.

## Text boxes and notes (M2a)

M2a adds the content of text boxes and footnotes and endnotes to the output. The measured tree is
`585386d`. The baseline is `47ae781`, the commit before any M2a feature, which writes neither. The
build of the baseline came from a separate `git worktree` that was removed afterwards. Both builds
ran the same console harness (a reference to each `DocSight.dll`, `DocxMarkdown.Convert` from a
`MemoryStream` into a discarding writer, 3 warmup conversions, then 40 timed ones, 150 for the two
text box files). Each fixture ran in ABAB order, four runs per build. The table gives the median of
the run medians. Allocated is `GC.GetAllocatedBytesForCurrentThread()` over the last conversion.
The spread of the four A runs is under 4% for every fixture (under 1.5% for all but the footnotes file), so a difference above that is real.

| Fixture | Part sizes | Baseline | M2a | Change | Allocated, baseline | Allocated, M2a |
|---|---|---:|---:|---:|---:|---:|
| Text boxes, 500 markers (voa.va.gov form) | 2.9 MB body | 8.86 ms | 9.84 ms | +11% | 277 KB | 253 KB |
| Text boxes, 310 markers (`CEAS_2025_Melone`) | 0.9 MB body | 1.39 ms | 1.65 ms | +19% | 159 KB | 132 KB |
| Footnotes, 584 KB notes part (AJIL article) | 1.2 MB body, 584 KB notes | 5.09 ms | 11.50 ms | +126% | 193 KB | 167 KB |
| Endnotes, 504 KB notes part, 38 boxes | 9.2 MB body, 504 KB notes | 30.0 ms | 34.0 ms | +13% | 265 KB | 244 KB |
| Plain prose (GOV.UK minutes) | 9.4 MB body | 22.57 ms | 22.91 ms | +1.5% | 579 KB | 549 KB |

- The baseline does less work: it leaves out the text in the boxes and every note, so the time is
  not the cost of a regression but the cost of the new content. A document without boxes or notes
  is within 2% of the baseline.
- A notes part is read twice, once to find the notes that show something (MD-NOTE-02) and once to
  write the definitions. The 584 KB footnotes file therefore reads 2.3 MB of XML instead of 1.2 MB
  and writes the notes as well, and its time goes up by more than twice. Per byte of XML read, the
  speed is 203 MB/s against 231 MB/s for the baseline. A note-heavy document is the worst case. All notes parts of the corpus together are 1.3% of all
  main parts together.
- Skipping to the end of a note at the byte level, after its first visible text, was measured in M2b
  and gave at most 2 to 4% on the corpus and 0 to 2% for each fixture above. The cost of a notes part
  is inflating it and moving its bytes, not lexing it, so the skip was not kept.
- The allocation is lower than the baseline in every row, because the probe and the writer share one
  reader. Peak RSS of the process, measured as `VmHWM` of the harness, is the same as the baseline within
  3%: 61 MB (boxes), 70 to 72 MB (footnotes), 91 to 93 MB (endnotes and boxes), 93 MB (plain).

The warm allocation of a conversion with notes does not grow with the notes. Two unit tests check
this on every run: `MD_LIM_01_NotesPartsAddLessThan32KiBToAWarmConversion` (20 footnotes and 20
endnotes add less than 32 KiB over the same document without notes parts) and
`MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfNotesAfterWarmUp` (5,000 notes against 20 differ by
less than 16 KiB), with the note and text box abuse tests for a 10 MiB note and 10,000 boxes in one
paragraph.

Peak RSS under 64 concurrent conversions was measured again at `585386d`, with the command of the
section above, inside a cgroup of 256 MB without swap (640 conversions, 0 unexpected failures):

| Set | Peak RSS | Throughput |
|---|---:|---|
| the five largest real documents (172 MB of XML per round) | 124 MB | 135 conversions/s, 5.1 GB/s of XML |
| text box and note heavy: two form files, the AJIL article, the endnotes article, a 7.9 MB book | 117 MB | 143 conversions/s |

The earlier run of the same first set gave 129 MB, so the notes and text boxes add nothing to the
peak.

## Images, quotes, code, escaping, anchors and emphasis (M2b)

M2b adds the alt text of images and the embedded object line, block quotes, code blocks, escaping that
looks for a partner, anchors only for bookmarks that a link names, and a flanking check of the emphasis
markers that are written. The measured tree is `f857af9`. The baseline is `80c2bb6`, the exit of M2a. The
build of the baseline came from a separate `git worktree` that was removed afterwards. Both sides ran
the same console harness as in the section on text boxes and notes (a reference to each `DocSight.dll`,
`DocxMarkdown.Convert` from a `MemoryStream` into a discarding writer, 20 warmup conversions, then 60 to
300 timed ones), built in Release by the same command. Each fixture ran four times for each side, with the
order swapped in every second round, and the table gives the median of the four run medians. The text box file
`CEAS_2025_Melone` is small (1.7 ms), so it ran again with 1,500 timed conversions in each run. Allocated is
`GC.GetAllocatedBytesForCurrentThread()` over the last conversion, and peak RSS is `VmHWM` of the harness.

| Fixture | Baseline | M2b | Change | Spread of the baseline runs | Allocated, baseline | Allocated, M2b | Peak RSS, baseline | Peak RSS, M2b |
|---|---:|---:|---:|---|---:|---:|---:|---:|
| Text boxes, 500 markers (voa.va.gov form) | 10.07 ms | 9.31 ms | -7.6% | 9.59 to 10.31 ms | 189 KB | 184 KB | 56 MB | 58 MB |
| Text boxes, 310 markers (`CEAS_2025_Melone`) | 1.70 ms | 1.79 ms | +5.0% | 1.69 to 1.73 ms | 65 KB | 66 KB | 60 MB | 61 MB |
| Footnotes, 584 KB notes part (AJIL article) | 9.04 ms | 9.28 ms | +2.7% | 8.95 to 9.20 ms | 99 KB | 99 KB | 57 MB | 57 MB |
| Endnotes, 504 KB notes part, 38 boxes | 33.85 ms | 33.70 ms | -0.4% | 33.75 to 34.06 ms | 174 KB | 175 KB | 96 MB | 96 MB |
| Plain prose (GOV.UK minutes) | 22.94 ms | 23.10 ms | +0.7% | 22.73 to 23.32 ms | 472 KB | 473 KB | 57 MB | 59 MB |

- No fixture is more than 10% slower. The 2.7% of the AJIL file is inside its spread: the minimum of
  the run minima is 8.32 ms against 8.28 ms, and one M2b run of the four had a single slow outlier
  (10.98 ms). The 5% of the small text box file is the largest change that holds up. The voa form
  is 7.6% faster. The baseline runs of that file spread by 7%, and the change was not investigated, so read it as a
  tie.
- These documents hold few of the new features, so what they show is the cost on the paths that every
  paragraph takes: the escaping, which now searches for a partner, and the flanking check of the emphasis
  markers. That cost was not profiled.
- The corpus driver (4,321 files, `--no-recorder`, one process) converts the corpus in 6.59 s of summed
  conversion time at the baseline (6.54 to 6.61 s in three runs) and in 6.99 s at M2b (6.89 to 7.17 s): +6%.
  Wall time is 6.8 to 6.9 s and 7.2 to 7.4 s, and the peak RSS of the driver is 295 MB in both, since
  it converts many files in parallel. The Markdown of the corpus is byte for byte the same with and without
  a recorder.
- The allocation of a warm conversion does not grow: the tests
  `MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfImagesAfterWarmUp` and
  `MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfNotesAfterWarmUp` run on every build.

Peak RSS under 64 concurrent conversions was measured again at `f857af9` and at `80c2bb6` with the
command of the section above, inside a cgroup of 256 MB without swap (640 conversions in every run, 0
unexpected failures):

| Set | Baseline | M2b |
|---|---:|---:|
| the five largest real documents (172 MB of XML per round), three runs | 122, 122 MB | 125, 124, 122 MB |
| text box and note heavy: two form files, the AJIL article, the endnotes article, a 7.9 MB book, three runs | 118, 115 MB | 130, 131, 129 MB |
| the 7.9 MB book alone (2,743 bookmarks) | 116 MB | 137 MB |
| the voa form alone (785 bookmarks) | 116 MB | 123 MB |
| the AJIL article alone (27 bookmarks) | 113 MB | 108 MB |

- The first set is where M2a left it (124 MB). The second set rises by about 13 MB. The rise follows the
  number of bookmarks: it is 21 MB for the book with 2,743 bookmarks, 7 MB for the form with 785 and none
  for the article with 27. The link target table of a conversion grows with the number of names, in rented
  arrays ([MD-LNK-04](docsight-markdown.md#md-lnk-04)), and 64 conversions hold 64 tables. One conversion of the book
  allocates the same bytes as at the baseline (2.2 MB) and its single-thread peak RSS is 1.4 MB higher.
  The largest peak, 137 MB, is within the 256 MB budget.

The cause was isolated afterwards. The table is the source of the rise: synthetic documents with 2,743 bookmarks and links peak at
about 8 to 10 MB more than the same text without a table (110 against 97 MB in a first series, 102 to 111 against 91 to 93 MB in a second one), whether the
bookmarks get an anchor, the links name no bookmark, or the links come after the bookmarks. The live table is at most 144 KiB for
2,743 names, 4.7 MB for 64 conversions, so the table itself does not explain the whole rise. The hash arrays of the table came from
`ArrayPool<ulong>.Shared`, which keeps every outgrown array of the chain from 2 KiB to 64 KiB in per-thread caches, and nothing else rents
that type, so the arrays were never reused. They are now ordinary arrays. The same 64-way command at the tree of this change and at
`b25e794` (three runs each, alternating):

| Set | `b25e794` | Without the rented hash arrays |
|---|---:|---:|
| text box and note heavy: the voa form, `CEAS_2025_Melone`, the AJIL article, the endnotes article, the 7.9 MB book | 131, 131, 135 MB | 124, 125, 123 MB |
| the 7.9 MB book alone (2,743 bookmarks) | 138, 138, 138 MB | 136, 136, 141 MB |
| synthetic, 2,743 bookmarks and links | 103, 101, 102 MB | 111, 103, 102 MB |
| synthetic, the same text without bookmarks or links | 91, 92, 92 MB | 93, 92, 92 MB |

The set of five files drops by about 8 MB, so the retained arrays are a verified part of the rise. The book alone and the synthetic document do not change within the spread
of the runs (the sets differ by 1 to 5 MB between runs), so the retained arrays are not the whole cause, and the rest of the rise
(the table and the other state that a conversion with many bookmarks holds) was not isolated. The first row of the left column agrees with the 129 to 131 MB that the table above gives for the tree before this change. The rise of the set of five files over the baseline of the exit of M2a (115 to 118 MB) is therefore about 6 MB smaller now, and is still above it. The price is that a conversion with many bookmarks now allocates its hash arrays on the heap: at most 256 KiB in all for a table that grows to the cap of 8,192 names, once per conversion, and none for a document without internal links.

## Equations, charts and SmartArt (M2c)

M2c adds equations, chart tables and SmartArt lists. The measured tree is the head of the M2c work.
A document with none of them rents no new buffer. An equation rents one 16 KiB arena for the conversion.
A chart or diagram opens a second reader, with a 64 KiB lexer buffer, while its part is open.

**Corpus driver.** `DocSight.Corpus --fresh` converted 4,290 of the 4,321 documents (31 are typed errors).
The whole run took 9.4 s of wall time. The conversion time summed over all files was 8.1 s, 8.1 s, 8.4 s and 6.5 s
in four runs, and the median file took 0.4 ms. Each file is converted once, so the times include JIT warm-up. The
three slowest documents with equations or charts:

| Document | Feature | Size | Time |
|---|---|---:|---:|
| `zenodo/23397046/CGD Rojas Gallardo.docx` | equations (128 files have them) | 46 MB | 65.8 ms |
| `zenodo/7929737/AzerbaijanEconomy_Book_AZ_Designed.docx` | charts (113 files have them) | 2.3 MB | 45.6 ms |
| `govuk/assets.publishing.service.gov.uk/6b6afd05909f-Collated_Review_Board_Minutes.docx` | charts and SmartArt | 0.7 MB | 35.6 ms |

The slowest document of the corpus has no equation or chart (`bug65649`, 356 ms).

**Peak RSS under 64 concurrent conversions**, with the command of the section above (`--rss --set real --parallel 64 --rounds 10`,
cgroup limit 256 MB, no swap). Every run converted 640 documents with no unexpected failure.

| Set | Peak RSS | Throughput |
|---|---:|---|
| equation build, development run | 114 MB | |
| SmartArt build, development run | 119 MB | |
| chart build, development run | 119 MB | |
| 4 documents with equations (46, 18, 18 and 0.5 MB) | 126 MB | 320 conversions/s |
| 5 documents with charts or SmartArt (24, 2.3, 2.1, 1.0 and 0.7 MB) | 152 MB | 157 conversions/s |
| the five real documents of the M2b table | 133 MB | 150 conversions/s |

The five real documents measured 129 MB before M2c. The 4 MB difference is inside the spread between runs. The chart and SmartArt set has the highest peak. It holds a 24 MB package. Each set stays below the 256 MB limit.

## Input stream kind: `MemoryStream` and `FileStream`

64 concurrent conversions on the thread pool of one real document (`Task.Run` per conversion),
output to `Stream.Null`, five iterations. "Async" is `ConvertAsync`. The package overloads read
their input synchronously: `ConvertAsync` is asynchronous only for opening the package and
for writing the output. `AsyncFileStream` opens the file with `FileOptions.Asynchronous`.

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
when `DOCSIGHT_BENCH_DOCX` is unset. `AllocationBenchmarks` builds its documents in memory and needs no variable. Run the
BenchmarkDotNet commands from the project directory: BenchmarkDotNet looks for the project file
under the working directory.

To compare two commits, as in the section on text boxes and notes, build `src/DocSight` in Release in a
`git worktree` of each commit and reference each `DocSight.dll` from the same small harness. Run the two
builds in the order ABAB, four runs each, and compare the medians. A difference inside the spread of the
A runs is no change. Do not reuse one `obj` directory for both builds: an incremental build then keeps
the first `DocSight.dll`.
