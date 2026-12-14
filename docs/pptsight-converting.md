# Converting PowerPoint presentations with PptSight

PptSight converts a `.pptx`, `.pptm`, `.potx`, `.potm`, `.ppsx` or `.ppsm` file to Markdown in one streaming pass. `PptxDocument` is the
whole entry point: it opens a presentation, converts it and gives the images that the Markdown links to. `PptxMarkdownOptions`,
`PptxMarkdownResult`, `SlideRange` and `PptxImage` are its parameters and results, and `PptSightException` reports an unreadable file. The
[package README](../src/PptSight/README.md) has the install line and a sample of the output, and the [output contract](pptsight-markdown.md)
defines the Markdown.

## Convert a file

```csharp
using PptSight;

using PptxDocument deck = PptxDocument.Open("deck.pptx");
string markdown = deck.ConvertToString();
```

`ConvertToString` holds the whole output in memory. To avoid that, write to a stream or to an `IBufferWriter<byte>`: fixed buffers then
bound memory use ([Performance](pptsight-performance.md)). The output is
UTF-8 without a byte order mark, with `\n` line endings ([PS-DOC-01](pptsight-markdown.md#ps-doc-01)).

The asynchronous method awaits the writes to the output stream. A stream or buffer-writer overload returns the result of the conversion:

```csharp
using PptSight;

await using PptxDocument deck = await PptxDocument.OpenAsync("deck.pptx", cancellationToken);
await using FileStream output = File.Create("deck.md");

PptxMarkdownResult result = await deck.ConvertToMarkdownAsync(output, cancellationToken: cancellationToken);
Console.WriteLine($"{result.SlidesWritten} slides, {result.BytesWritten} bytes");
```

## Methods

Open a presentation, then convert it:

| Method | Input |
|--------|-------|
| `PptxDocument.Open(string path)` | file |
| `PptxDocument.Open(Stream stream)` | seekable stream |
| `PptxDocument.OpenAsync(string path, cancellationToken)` | file |
| `PptxDocument.OpenAsync(Stream stream, cancellationToken)` | any stream |

| Method | Output |
|--------|--------|
| `ConvertToMarkdown(IBufferWriter<byte> output, options)` | buffer writer |
| `ConvertToMarkdown(Stream output, options)` | stream |
| `ConvertToMarkdownAsync(Stream output, options, cancellationToken)` | stream |
| `ConvertToString(options)` | `string` |

| Method | Result |
|--------|--------|
| `GetImages()` | the image parts of the slides and notes pages, as `PptxImage` ([Extract images](#extract-images)) |
| `TryGetImage(string path, out PptxImage? image)` | the image that a destination in the Markdown names |
| `CopyImageTo(image, Stream destination, maxBytes)`, `CopyImageToAsync(image, destination, maxBytes, cancellationToken)` | the bytes of an image, checked against the zip directory |

- Opening reads the zip directory, the presentation part and its relationships. The slide parts are read by the conversions, so a damaged
  slide surfaces at the conversion call, not at `Open`.
- Each conversion takes its own options. The presentation leaves the streams you pass open, and a conversion does not flush the output stream.
- `Open(Stream)` needs a seekable stream (a zip archive is read from its end) and throws `InvalidOperationException` for any other.
  `OpenAsync(Stream)` copies a stream that cannot seek into memory first, up to 64 MiB (a larger one fails with `LimitExceeded`), and holds
  the copy until you dispose the presentation.
- `CopyImageTo` and `CopyImageToAsync` return the number of bytes written.
- Cancellation works at block boundaries: the token of `ConvertToMarkdownAsync` is checked before the conversion, before each slide and
  before each chunk of output, and passed to each write. It cannot interrupt the read of one slide part, the zip directory or the check of
  the presentation part in `OpenAsync`, so a timeout alone does not bound a hostile file: also set `MaxOutputBytes`.
- A conversion reads only the slides that `Slides` selects, each to its end. Conversions of different presentations share no state. For
  several operations on one presentation, see [Concurrency and lifetime](#concurrency-and-lifetime).

## Options

`PptxMarkdownOptions` has these settings.

| Property | Default | Meaning |
|----------|---------|---------|
| `MaxOutputBytes` | `null` (no limit) | The most bytes of Markdown, including the truncation notice. A value must not be negative. |
| `ImageBaseUrl` | `null` | Text that is written before the part name of each picture and each media file, such as `https://host/deck-42/`. End it with `/`: PptSight adds nothing and encodes nothing. External pictures do not use it. The schemes `javascript`, `vbscript` and `data` throw `ArgumentException`. See [Output features](#output-features). |
| `IncludeNotes` | `true` | Write the speaker notes of each slide under `## Notes`, after its shapes. `false` does not read the notes pages. |
| `IncludeHiddenSlides` | `true` | Write hidden slides and flag them. `false` skips them without renumbering the other slides. |
| `IncludeComments` | `false` | Write the comments of each slide under `## Comments`, after its notes. `false` does not read the comments parts. |
| `Slides` | `null` (every slide) | A `SlideRange` of slides to convert. |

The properties are `init`-only, so options belong to one call.

## Slide ranges

`SlideRange` is a struct with 1-based, inclusive slide numbers. `new SlideRange(3, 5)` selects the slides 3 to 5, and
`SlideRange.From(12)` selects slide 12 and every slide after it. A start below 1, or an end before the start, throws
`ArgumentOutOfRangeException`. A range that starts after the last slide selects no slides, and the output is empty.

The numbers are positions in the slide list, not the numbers that PowerPoint shows ([PS-SLD-04](pptsight-markdown.md#ps-sld-04)). A skipped hidden
slide keeps its number. A range writes its slides as a full conversion does, so `new SlideRange(n, n)` gives the section of slide n
([PS-SLD-08](pptsight-markdown.md#ps-sld-08)), and PptSight does not read the slide parts outside a range.

```csharp
using PptSight;

using PptxDocument deck = PptxDocument.Open("deck.pptx");
string slideFive = deck.ConvertToString(new PptxMarkdownOptions { Slides = new SlideRange(5, 5) });
```

To read a long deck in pieces, convert with `MaxOutputBytes`. After a truncation, `NextSlide` is the slide to pass to `SlideRange.From`: the slide
that the truncation notice names, written again from its heading. It is 0 when nothing was cut. Do not use the slide after
`LastCompleteSlide`: a range that starts at slide 12 and cuts slide 12 has a `LastCompleteSlide` of 0 and a `NextSlide` of 12.

```csharp
using PptSight;

using PptxDocument deck = PptxDocument.Open("deck.pptx");
int start = 1;
while (start > 0)
{
    using var output = new MemoryStream();
    var options = new PptxMarkdownOptions { Slides = SlideRange.From(start), MaxOutputBytes = 100_000 };
    PptxMarkdownResult result = deck.ConvertToMarkdown(output, options);
    Console.WriteLine($"Slides {start} to {result.LastCompleteSlide} are complete.");

    // A slide that is larger than the limit is named again. Stop, or raise the limit.
    if (result.NextSlide == start)
    {
        throw new InvalidOperationException($"Slide {start} does not fit in {options.MaxOutputBytes} bytes.");
    }

    start = result.NextSlide;
}
```

A slide that is larger than `MaxOutputBytes` on its own is cut every time, so `NextSlide` names it again. A caller that loops must stop,
or raise the limit, when `NextSlide` equals the first slide of the range that it passed.

## Output features

Each feature has a short description here. The [output contract](pptsight-markdown.md) has the rules, and the README has a
[sample slide](../src/PptSight/README.md#what-it-writes).

- **Speaker notes** follow the shapes of their slide under `## Notes`, written like the slide text. A slide and its notes count as one piece in a range and in a truncation ([PS-NOT-01](pptsight-markdown.md#ps-not-01) to [PS-NOT-04](pptsight-markdown.md#ps-not-04)).
- **Comments** (`IncludeComments = true`) follow the notes under `## Comments`, with replies one level down; modern and legacy comments are read ([PS-CMT-01](pptsight-markdown.md#ps-cmt-01) to [PS-CMT-05](pptsight-markdown.md#ps-cmt-05)).
- **Embedded objects** (OLE) are never read: one line names the program, and the preview picture follows as an image ([PS-OBJ-01](pptsight-markdown.md#ps-obj-01), [PS-OBJ-02](pptsight-markdown.md#ps-obj-02)).
- **Charts** are a bold title and a table of the values that the chart caches; PptSight does not read the workbook behind it ([PS-CHT-01](pptsight-markdown.md#ps-cht-01) to [PS-CHT-13](pptsight-markdown.md#ps-cht-13)).
- **SmartArt** is a nested list of the text of its nodes, without the shapes ([PS-SMA-01](pptsight-markdown.md#ps-sma-01) to [PS-SMA-06](pptsight-markdown.md#ps-sma-06)).
- **Equations** are LaTeX between `$` or `$$` ([PS-MTH-01](pptsight-markdown.md#ps-mth-01) to [PS-MTH-06](pptsight-markdown.md#ps-mth-06)).
- **Tables** are GFM pipe tables with the header row, merged cells written once, and one-line cells. One table of more than 1,000 rows or 4,096 cells fails the conversion ([Limits](#limits); [PS-TBL-01](pptsight-markdown.md#ps-tbl-01) to [PS-TBL-04](pptsight-markdown.md#ps-tbl-04)). A shape with a click link is followed by a link line ([PS-TXT-11](pptsight-markdown.md#ps-txt-11)).
- **Pictures** are `![alt](ppt/media/image1.png)`: the alt text and the path of the picture inside the file. PptSight never opens a picture. `ImageBaseUrl` puts text before the path, and a host that serves the pictures can map the path instead (it is a zip entry name, so it can hold a space, `#` or `%`). Alt text that is a data URI or a long base64 run is written as `[embedded data]`. Video and audio are links to the media part ([PS-IMG-01](pptsight-markdown.md#ps-img-01) to [PS-IMG-09](pptsight-markdown.md#ps-img-09)). Alt text and paths are untrusted file content.

## Damaged slides

A slide, notes page, comments part, chart part or diagram part that is damaged does not stop the conversion. The slide has its heading, the text read before the damage, and the notice `> **[PptSight: slide 7 could not be read completely]**`, and `DamagedSlideCount` counts it. Damage is a truncated or malformed part, a DOCTYPE declaration, another root element, or a zip entry that cannot be inflated. A limit, an encrypted file and a defect of PptSight still stop the conversion ([PS-ERR-02](pptsight-markdown.md#ps-err-02), [PS-ERR-03](pptsight-markdown.md#ps-err-03)).

PptSight does not check the CRC-32 of a zip entry when it reads a slide, so a slide with damaged compressed data has one of three outcomes: the notice, wrong text with no notice, or `LimitExceeded` when the damaged bytes pass a limit. To know that a file is intact, check it before you convert it, for example with a checksum. Image copies check the CRC-32.

## Extract images

`GetImages` lists the image parts that the slides and their notes pages reference. `TryGetImage` finds an image by the
destination that the Markdown writes, and `CopyImageTo` or `CopyImageToAsync` copy its bytes to a stream. Convert and extract with one open presentation:

```csharp
using PptxDocument deck = PptxDocument.Open("deck.pptx");
string markdown = deck.ConvertToString(new PptxMarkdownOptions { ImageBaseUrl = "https://files.example.com/deck-42/" });

foreach (PptxImage image in deck.GetImages())
{
    using FileStream file = File.Create(Path.Combine(outputFolder, $"{Guid.NewGuid():N}.bin"));
    deck.CopyImageTo(image, file, maxBytes: 8 * 1024 * 1024);
}

// A tool that returns one picture: path is the destination from the Markdown, without the base URL.
if (deck.TryGetImage("ppt/media/image1.png", out PptxImage? found))
{
    await deck.CopyImageToAsync(found, stream, cancellationToken: cancellationToken);
}
```

A `PptxImage` has `PartName` (the zip entry name, which is the destination that a conversion writes without a base URL) and `ContentType`
(from the extension, so a claim of the file). An image works only with the presentation that listed it.

- **What the list holds.** Every image that a conversion links to ([PS-IMG-03](pptsight-markdown.md#ps-img-03)), and more: pictures of hidden or
  skipped slides, posters of media, decorative and unused pictures. It has no video, audio, external pictures, or pictures of layouts and masters.
- **Lookup.** `TryGetImage` accepts the part name (`ppt/media/my image.png`) or the destination that the Markdown writes
  (`<ppt/media/my image.png>`), without the `ImageBaseUrl`. The comparison is ordinal and a name that is not in the list gives `false`, so a
  name that a model sends cannot reach `ppt/presentation.xml`.
- **Copy.** `maxBytes` defaults to 16 MiB and must be positive. An image whose declared size is larger fails with `LimitExceeded` before a
  byte is written. After the last byte the copy compares the count and the CRC-32 with the zip directory and throws `InvalidPackage` when
  they differ. The bytes before such an error stay in the destination: copy to a staging location first.
- `GetImages` and `TryGetImage` leave out a slide whose relationships part is damaged or passes a limit instead of throwing.

The bytes of an image are untrusted content. Serve SVG with a content-type allowlist and `Content-Disposition: attachment`, check the magic
bytes before a model gets an image (models take no EMF or WMF), never use `PartName` as a file system path, authorise the presentation
before a tool returns its images, and do not decode an image in a process that holds secrets.

## Result

`PptxMarkdownResult` has these properties:

| Property | Meaning |
|----------|---------|
| `SlideCount` | The slides in the presentation, whatever `Slides` and `IncludeHiddenSlides` say. |
| `SlidesWritten` | The slides whose heading was written. A skipped hidden slide is not written. |
| `LastCompleteSlide` | The number of the last slide written in full, with its notes, or 0. A slide that is only a heading is complete, and so is a damaged slide with its notice. |
| `NextSlide` | After a truncation, the slide to continue from: the slide that the truncation notice names. 0 when the output was not truncated. |
| `DamagedSlideCount` | The written slides that carry the damage notice. After a truncation, the cut slide is not counted. |
| `BytesWritten` | The bytes written, including a truncation notice. |
| `BlockCount` | The blocks written: each slide heading, paragraph, picture line, link line, notes heading, comments heading, comment, notice and table. |
| `IsTruncated` | `true` when `MaxOutputBytes` stopped the output. |

After a truncation, continue with `Slides = SlideRange.From(result.NextSlide)` ([Slide ranges](#slide-ranges)). The rules are [PS-RES-01](pptsight-markdown.md#ps-res-01).

## Errors

PptSight reports a presentation that it cannot read as a `PptSightException`. Its `Kind` property
tells the causes apart. The conditions are listed in [PS-ERR-01](pptsight-markdown.md#ps-err-01). A damaged slide part is not an error ([Damaged slides](#damaged-slides)).

| `PptSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable PowerPoint package: it is not a zip archive, the zip directory is damaged, the presentation part is missing, has another root element or is damaged. A damaged slide part or notes page is not a cause. An image copy throws it when the entry is damaged or does not match its size or CRC-32. |
| `Encrypted` | The file is encrypted or protected with a password. |
| `LimitExceeded` | The file passes a reading limit, or an image is larger than the `maxBytes` of a copy. |
| `InternalError` | A defect in PptSight. The `InnerException` holds the original. |

### Which exceptions you see

Every conversion, `GetImages`, `TryGetImage` and image copy throws `PptSightException` for every failure that comes from the presentation,
and wraps an unexpected exception as `InternalError` with the original as the inner exception. `Open` and `OpenAsync` throw
`PptSightException` for a file that is not a readable PowerPoint package, but do not wrap other failures: a missing file throws
`FileNotFoundException` (an `IOException`), so a tool that opens uploaded paths catches `IOException` too. These exceptions keep their own type:
argument errors; `ObjectDisposedException` after `Dispose`; `InvalidOperationException` for a second concurrent operation on a stream-backed
presentation, or for a stream that cannot seek passed to `Open`; `OperationCanceledException`; `IOException` for your own stream or for a file
that changed after it was opened ([Concurrency and lifetime](#concurrency-and-lifetime)); and exceptions that your own output stream, buffer
writer or copy destination throws, as the same instance.

### Output after an error

When an error happens after PptSight has started to write, the output written before the error is valid Markdown that ends at a block
boundary. The overloads that write to a stream or to an `IBufferWriter<byte>` keep that output: they write the completed units before
they rethrow. If that last write fails, you still get the original error. `ConvertToString` throws and returns no partial string. The
caller decides whether to keep or delete a partial file.

A slide whose relationship names no part is not an error: the slide has its number and a heading without a title, and no notice.

## Convert presentations for an AI agent

An agent tool that reads uploaded presentations must handle large and hostile input. This example bounds the output and turns every
failure that comes from the file into a message for the agent:

```csharp
using PptSight;

static string ReadDeck(string path)
{
    var options = new PptxMarkdownOptions { MaxOutputBytes = 256 * 1024 };
    using var output = new MemoryStream();
    try
    {
        using PptxDocument deck = PptxDocument.Open(path);
        PptxMarkdownResult result = deck.ConvertToMarkdown(output, options);
        string markdown = System.Text.Encoding.UTF8.GetString(output.ToArray());
        return result.IsTruncated
            ? markdown + $"\n(The deck has {result.SlideCount} slides. The excerpt ends before slide {result.NextSlide}.)"
            : markdown;
    }
    catch (IOException)
    {
        return "The file does not exist or cannot be read.";
    }
    catch (PptSightException ex)
    {
        return ex.Kind switch
        {
            PptSightErrorKind.Encrypted => "The presentation is protected with a password.",
            PptSightErrorKind.LimitExceeded => "The presentation is too large or too complex to read.",
            PptSightErrorKind.InvalidPackage => "The file is not a readable PowerPoint presentation.",
            PptSightErrorKind.InternalError => ReportBug(ex),
            _ => "PptSight failed to read the presentation.",
        };
    }
}

// An InternalError is a defect in PptSight, not a problem with the presentation.
static string ReportBug(PptSightException ex)
{
    Console.Error.WriteLine(ex.InnerException);
    return "PptSight failed to read the presentation.";
}
```

- Set `MaxOutputBytes` to fit the context window. One slide can hold a large table or chart. Tell the agent where the text ends:
  `NextSlide` names the slide to continue from, and `Slides` lets the agent ask for the slides it needs.
- Catch `IOException` for a file that does not exist or cannot be read: `Open` does not wrap it ([Errors](#errors)). Catch
  `PptSightException` and switch on `Kind`. Log an `InternalError` and report it as a PptSight bug, not as a problem with the presentation.
- Give the agent an image on request with `TryGetImage` and `CopyImageToAsync` ([Extract images](#extract-images)), or map the path to a URL
  with `ImageBaseUrl`.
- Treat the Markdown as untrusted content. Text in hidden slides, notes, comments, alt text, image paths, link text, or white or tiny type
  can try to give the model instructions (prompt injection). Set `IncludeHiddenSlides` to `false` when the agent must see only what an
  audience sees, and keep the Markdown apart from your own instructions.

## Concurrency and lifetime

A `PptxDocument` is file-backed when it reads a seekable stream whose type is exactly `FileStream` (a subclass can show a view of its file that
positional reads would bypass): a presentation opened from a path, or from such a stream that you pass. A file-backed presentation allows
concurrent operations of any kind. Any other presentation is stream-backed and runs one operation at a time: a conversion, a copy, or the
first `GetImages` or `TryGetImage` call. A second operation while one runs throws `InvalidOperationException`. Once built, the image list
does not change, so later `GetImages` and `TryGetImage` calls work at any time.

- A presentation opened from a path holds one file handle, opened with `FileShare.Read`. On Windows this blocks writers and deletes of the
  file until you dispose the presentation. PptSight reports a file whose length changed after the open, or whose zip directory changed, with
  `IOException`. A rewrite in place that keeps the length fails with `InvalidPackage`, or a copy fails its CRC-32 check.
- A presentation opened with `OpenAsync` from a stream that cannot seek holds its copy, up to 64 MiB, until you dispose it.
- Open a presentation per request, not one per idle user. `Dispose` does not wait for operations on other threads: they fail with
  `ObjectDisposedException`, so dispose after the operations end. It disposes a file that it opened and leaves a stream that you passed open.

## Limits

The limits bound the memory of a conversion whatever the input, and they are fixed: only the options above are configurable. They are
checked against the sizes in the zip directory before a part is read, so the result depends on the file only. A file that passes one
fails with `PptSightErrorKind.LimitExceeded`.

| Limit | Value | Fails |
|-------|-------|-------|
| Zip entries | 4,096 | the open. A slide takes about 5.5 entries (6.2 with notes), so the practical ceiling is about 650 slides with notes. |
| Slides in the slide list | 1,000 | the open. The zip entry limit is reached first. |
| Central directory | 512 KiB | the open |
| Presentation part, relationships parts | 4 MiB each | the open |
| Slide, layout, notes page, master, chart part, diagram part and comments part | 32 MiB each | a conversion |
| XML inflated by one conversion, all parts together | 128 MiB | a conversion. Media is never inflated. |
| Inflate ratio | 512 times the compressed size, checked above 8 MiB | a conversion |
| Element nesting, group nesting | 256 and 32 levels | a conversion |
| Rows of one table | 1,000 | the whole conversion |
| Cells of one table, covered cells included | 4,096 | the whole conversion |
| Input that cannot seek | 64 MiB | `OpenAsync` |

Other caps write a line instead of failing, and the contract has their values: series, rows and category levels of a chart
([PS-CHT-01](pptsight-markdown.md#ps-cht-01), [PS-CHT-02](pptsight-markdown.md#ps-cht-02), [PS-CHT-08](pptsight-markdown.md#ps-cht-08)),
nodes of a SmartArt diagram ([PS-SMA-04](pptsight-markdown.md#ps-sma-04)), comments ([PS-CMT-03](pptsight-markdown.md#ps-cmt-03)),
comment authors ([PS-CMT-04](pptsight-markdown.md#ps-cmt-04)), and the size of chart and diagram parts together
([PS-CHT-05](pptsight-markdown.md#ps-cht-05)). Text that is too long (alt text, a heading, a comment) is cut at a code point.

A zip archive keeps about 440 bytes per entry in memory, so an open file costs at most about 1.8 MiB for its directory, and 64
concurrent conversions of files at the entry limit hold about 110 MiB for their directories. Memory does not grow with the size of a slide,
a picture or the output. [PptSight performance](pptsight-performance.md) has the measured speed and memory.

## See also

- [Output contract](pptsight-markdown.md)
- [Performance](pptsight-performance.md)
- [PptSight package README](../src/PptSight/README.md)
