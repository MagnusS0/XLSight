# Converting PowerPoint presentations with PptSight

PptSight converts a `.pptx`, `.pptm`, `.potx`, `.potm`, `.ppsx` or `.ppsm` file to Markdown in one streaming pass. The public API
is the class `PptxDocument`, which opens a presentation, converts it and gives the images that the Markdown links to; the options class
`PptxMarkdownOptions`; the result class `PptxMarkdownResult`; the range struct `SlideRange`; the image class `PptxImage`; and the error
types `PptSightException` and `PptSightErrorKind`. It mirrors the API of [DocSight](docsight-converting.md). The Markdown follows the
[output contract](pptsight-markdown.md).

Each slide becomes a `# Slide N: Title` section with its shapes in z-order (the order in which the author stacked them, not a visual
reading order), and its speaker notes under `## Notes`.

## Convert a file

```csharp
using PptSight;

using PptxDocument deck = PptxDocument.Open("deck.pptx");
string markdown = deck.ConvertToString();
```

`ConvertToString` holds the whole output in memory. To avoid that, write to a stream or to an `IBufferWriter<byte>`. Memory use then
stays bounded by fixed buffers and does not grow with the size of the presentation ([Performance](pptsight-performance.md)). The output is
UTF-8 without a byte order mark, with `\n` line endings ([PS-DOC-01](pptsight-markdown.md#ps-doc-01)).

```csharp
using PptSight;

using PptxDocument deck = PptxDocument.Open("deck.pptx");
using FileStream output = File.Create("deck.md");

PptxMarkdownResult result = deck.ConvertToMarkdown(output, new PptxMarkdownOptions { Slides = SlideRange.From(12) });
Console.WriteLine($"{result.SlidesWritten} slides, {result.BytesWritten} bytes");
```

The asynchronous method awaits the writes to the output stream:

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

- Opening reads the zip directory, the presentation part and its relationships: the slide list, the sections and the
  number of the first slide. It checks that the presentation part is PresentationML. The slide parts are read by the conversions, so a
  damaged slide surfaces at the conversion call, not at `Open`.
- Each conversion takes its own options, so one presentation can be converted more than once with different options. Dispose the
  presentation when you are done.
- The presentation leaves the streams you pass open. A conversion does not flush the output stream.
- A zip archive is read from its end, so `Open(Stream)` needs a seekable stream. It throws `InvalidOperationException` for any other stream.
- `OpenAsync(Stream)` copies a stream that cannot seek into memory first. The copy costs memory in proportion to the file, stops at
  64 MiB (a larger stream fails with a `LimitExceeded` error), and stays in memory until you dispose the presentation. Pass a file path
  or a seekable stream for a larger file.
- The cancellation token of `OpenAsync` stops the copy of a stream that cannot seek and the read of the end record of the zip
  directory. .NET then reads the entries of the directory synchronously, and the check of the presentation part is synchronous too:
  the token cannot interrupt those steps.
- Reading the slide parts is synchronous in every method. `ConvertToMarkdownAsync` is asynchronous when it writes the output. Its token is
  checked before the conversion, before each slide and before each chunk of output, and passed to each write. It does not interrupt the
  read of one slide part.
- A conversion reads only the slides that `Slides` selects, and it reads each of them to its end: a damaged slide has its notice
  wherever its title is.
- Conversions of different presentations share no state and are safe to run on several threads. For several operations on one
  presentation at once, see [Concurrency and lifetime](#concurrency-and-lifetime).

## Options

`PptxMarkdownOptions` has these settings.

| Property | Default | Meaning |
|----------|---------|---------|
| `MaxOutputBytes` | `null` (no limit) | The most bytes of Markdown, including the truncation notice. A value must not be negative. |
| `ImageBaseUrl` | `null` | Text that is written before the part name of each picture and each media file, such as `https://host/deck-42/`. End it with `/`: PptSight adds nothing and encodes nothing. External pictures and links do not use it. A value with the scheme `javascript`, `vbscript` or `data` throws `ArgumentException`. See [Pictures](#pictures). |
| `IncludeNotes` | `true` | Write the speaker notes of each slide under `## Notes`, after its shapes. `false` does not read the notes pages. See [Notes](#notes). |
| `IncludeHiddenSlides` | `true` | Write hidden slides and flag them. `false` skips them without renumbering the other slides. |
| `IncludeComments` | `false` | Write the comments of each slide under `## Comments`, after its notes. `false` does not read the comments parts. See [Comments](#comments). |
| `Slides` | `null` (every slide) | A `SlideRange` of slides to convert. |

## Slide ranges

`SlideRange` is a struct with 1-based, inclusive slide numbers. `new SlideRange(3, 5)` selects the slides 3 to 5, and
`SlideRange.From(12)` selects slide 12 and every slide after it. A start below 1, or an end before the start, throws
`ArgumentOutOfRangeException`. A range that starts after the last slide selects no slides, and the output is empty.

The numbers are positions in the slide list, not the numbers that PowerPoint shows ([PS-SLD-04](pptsight-markdown.md#ps-sld-04)).
A hidden slide that `IncludeHiddenSlides = false` skips keeps its number. The slides of a range are written as they are in a full
conversion, so the output of `Slides = new SlideRange(n, n)` is the section of slide n in the full output
([PS-SLD-08](pptsight-markdown.md#ps-sld-08)). PptSight does not read the slide parts outside a range.

```csharp
using PptSight;

using PptxDocument deck = PptxDocument.Open("deck.pptx");
string slideFive = deck.ConvertToString(new PptxMarkdownOptions { Slides = new SlideRange(5, 5) });
```

To read a long deck in pieces, convert with `MaxOutputBytes`. After a truncation, `NextSlide` of the result is the slide to pass to
`SlideRange.From` (it is the slide that the truncation notice names), and it is 0 when nothing was cut. The slide that was cut is written
again from its heading. `LastCompleteSlide` is not the right number for this: a range that starts at slide 12 and cuts slide 12 has a
`LastCompleteSlide` of 0 and a `NextSlide` of 12.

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

## Notes

The speaker notes of a slide follow its shapes under a `## Notes` heading. They are written as the text of the slide is: paragraphs, lists (with the bullets of the notes master), links, tables and pictures. The slide image, the slide number, the header, the footer and the
date of the notes page are not written, and notes without text write no heading. The rules are [PS-NOT-01](pptsight-markdown.md#ps-not-01) to [PS-NOT-04](pptsight-markdown.md#ps-not-04). Notes belong to their slide: a range of slides, the truncation notice and `LastCompleteSlide` treat a slide with its notes as one piece.

## Comments

With `IncludeComments = true`, the comments of a slide follow its notes under a `## Comments` heading. Each comment is a list item `- Author: text`, and a reply is an item one level down, under the comment that starts its thread. PptSight reads the modern comments of PowerPoint
and the legacy comments of older files, and a slide that has both gets the modern ones. A slide writes at most 256 comments, and a line counts the others. A comment whose author is not in the authors part has no name, and a comments part that is damaged gives the slide the damage notice ([Damaged slides](#damaged-slides)).
The rules are [PS-CMT-01](pptsight-markdown.md#ps-cmt-01) to [PS-CMT-05](pptsight-markdown.md#ps-cmt-05). Comments belong to their slide, as notes do.

## Embedded objects

An embedded or linked object (OLE), such as a worksheet or a document that PowerPoint shows as a picture, is written as its alt text and one line that names its program identifier: `> **[PptSight: embedded object (Excel.Sheet.12) not read]**`. PptSight never reads the object. The preview picture of the object is written as an image link after the line, as any picture is ([PS-OBJ-02](pptsight-markdown.md#ps-obj-02)).
The rule is [PS-OBJ-01](pptsight-markdown.md#ps-obj-01).

## Damaged slides

A slide part, a notes page or a comments part that is damaged does not stop the conversion. The slide has its heading, the text that PptSight read before the damage, and the notice `> **[PptSight: slide 7 could not be read completely]**`, and the conversion goes on with the next slide.
`DamagedSlideCount` counts these slides. Damage is a truncated or malformed part, a part with a DOCTYPE declaration, a part with another root element, and a zip entry that cannot be inflated. A limit, an encrypted file and a defect of PptSight still stop the conversion. The rules are
[PS-ERR-02](pptsight-markdown.md#ps-err-02) and [PS-ERR-03](pptsight-markdown.md#ps-err-03).

PptSight does not check the CRC-32 of a zip entry. A slide whose compressed data is damaged therefore has one of three outcomes: the notice above, text that is wrong with no notice (the damage is not visible in the output or in the result), or a failure with `LimitExceeded` when the damaged bytes exceed a limit. If you need to know that a file is intact, check it before you convert it, for example with a checksum.

## Charts

A chart is written as its title in bold and a table of the values that the chart part caches: a column for each series, a row for each category, and the category axis title and the series names in the header row. Values are placed by the `idx` of the point, so a gap leaves a row empty and never moves a value. PptSight does not read the workbook behind a chart. Numbers are written by their format code for the common codes (`General`, fixed decimals, thousands, percent, quoted text), and as stored for any other. A category axis with several levels has a column for each level, the outermost first. A chart whose series have values but no categories has an empty first column. The series of a scatter or bubble chart are a second table, `Series | x | y` and `size`, with a row for each point. Charts of the extended types (waterfall, funnel, treemap and others) are written the same way when their part holds the data inline; otherwise they have one line that says they are not read. Series, rows and category levels past the limits, and the hidden series of a filtered list, are counted in a line each (the order is in [PS-CHT-13](pptsight-markdown.md#ps-cht-13)), and a chart part that is damaged writes nothing and gives the slide the damage notice. The rules are [PS-CHT-01](pptsight-markdown.md#ps-cht-01) to [PS-CHT-13](pptsight-markdown.md#ps-cht-13).

## SmartArt diagrams

A SmartArt diagram is written as a nested bullet list of the text of its nodes, in the order of its data model: a node comes before its children, and the children follow the order of their connections. PptSight reads only the data part of the diagram. It does not read the drawing, layout, style and colour parts, so the list does not show the shapes or the arrows of the diagram. A damaged connection list cannot lose or repeat a node: a node that no connection places is written at the top level, and a cycle is cut at its first node. Nodes past the limit are counted in a line, and a data part that is damaged writes nothing and gives the slide the damage notice. The rules are [PS-SMA-01](pptsight-markdown.md#ps-sma-01) to [PS-SMA-06](pptsight-markdown.md#ps-sma-06).

## Equations

An equation (`a14:m`) is written as LaTeX: `$...$` inside a line of text, in a list item, in a table cell and in the node of a SmartArt diagram, and a `$$` block when it is the only content of a paragraph. It is the same LaTeX as DocSight writes, and PptSight never writes the fallback text or picture that PowerPoint keeps beside an equation. An equation that is too large or nested too deep is written as the text of its runs. A title that holds an equation is not the heading of its slide, and its shape is written in place. The rules are [PS-MTH-01](pptsight-markdown.md#ps-mth-01) to [PS-MTH-06](pptsight-markdown.md#ps-mth-06).

## Pictures

A picture is written as `![alt](ppt/media/image1.png)`: the alt text of the shape, and the name of the picture in the zip archive of the file. PptSight never reads a picture, so pictures do not change the memory of a conversion.
`ImageBaseUrl` puts text before the name, so `https://host/deck-42/` gives `![alt](https://host/deck-42/ppt/media/image1.png)`. A host that serves the pictures of the file under that address fetches them
from the package. The name is the name of the zip entry, so it can hold a space, `#` or `%` that a URL does not allow after a plain prefix, and a host that stores the pictures under other names maps the name instead of prefixing it.
An alt text that is data (a `data:` URI, a `cid:`, `blob:` or `mk:@MSITStore:` reference, or a long base64 or hex run) is written as `[embedded data]` ([PS-IMG-09](pptsight-markdown.md#ps-img-09)). A picture without alt text is `![](ppt/media/image1.png)`, a decorative picture is not written, and a picture that is linked from the web is `![alt](https://example.com/pic.png)` without the base URL.
Video and audio are written as a link to the media part, such as `[Two mice](ppt/media/media1.mp4)`. The rules are [PS-IMG-01](pptsight-markdown.md#ps-img-01) to [PS-IMG-08](pptsight-markdown.md#ps-img-08).
The alt text and the part names are content of the file: treat them as untrusted input, as the text of the slides.
Every part that such a picture link names is an image of `GetImages`, and `TryGetImage` finds it ([Extract images](#extract-images)).

## Extract images

`PptxDocument.GetImages` lists the image parts that the slides of the presentation and their notes pages reference. `TryGetImage` finds an image by the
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

A `PptxImage` has `PartName` (the zip entry name with `/`, which is the destination that the conversion writes without a base URL) and `ContentType` (from the
extension, so a claim of the file: check the first bytes before you trust it). An image belongs to the presentation that listed it, and works only with it.

- **What the list holds.** An image is listed when an internal image relationship of a slide, or of its notes page, names a part that the package has, and
  the part is not an XML or relationships part, has no `:` in its name and fits the destination limit. This is the rule of the destination of a picture
  ([PS-IMG-03](pptsight-markdown.md#ps-img-03)), so every `![alt](part)` that a conversion writes (a picture, a picture fill, the preview of an object) is in the list.
  The slides come in presentation order, each followed by its notes page, and a part is listed once, at its first relationship.
- **More than one output shows.** The list is a superset of any one output: it also has pictures of hidden slides, of slides that `Slides` leaves out,
  of notes when `IncludeNotes` is off, the poster of a media file, decorative pictures and unused ones. It has no media files (video and audio), no
  external pictures, and no picture of a slide layout or master, which a conversion never writes.
- **Lookup rules.** `TryGetImage` accepts the part name, such as `ppt/media/my image.png`, and the destination text that the Markdown writes for it, such as
  `<ppt/media/my image.png>`. The comparison is ordinal. It does not decode escapes, resolve `..` or remove a leading `/`, and it refuses every name that is
  not an image of the list, so a path that a model sends cannot reach `ppt/presentation.xml`. A name that two images share, and every name of an image
  whose part name two zip entries share (such as `ppt/media/x.png` and `ppt\media\x.png`), gives `false`; the image stays in the list. Remove `ImageBaseUrl`
  from a destination first and pass the rest unchanged.
- **Copy.** `maxBytes` defaults to 16 MiB and must be positive. An image whose declared size is larger fails with `LimitExceeded` before a byte is written.
  After the last byte the copy compares the count and the CRC-32 with the zip directory and throws `InvalidPackage` when they differ or the entry is
  damaged, so a corrupted entry never passes as an image. The bytes before such an error stay in the destination: copy to a staging location first.
  The copy checks the token before each read and passes it to each read and write.
- **Threads.** The list is built once, on the first call of `GetImages` or `TryGetImage`, from the relationships parts only, never from the slide text; the
  built list is read without any lock. A presentation opened from a path or a `FileStream` builds and copies at the same time on any number of threads.
  A presentation over another stream runs one operation at a time: building the list or a copy that starts while another operation runs throws
  `InvalidOperationException`.
- **Errors.** `GetImages` and `TryGetImage` do not throw for a damaged relationships part: a slide or notes page whose relationships part passes a reading limit
  or the inflate budget is left out of the list. Argument errors, `ObjectDisposedException` and `IOException` (a changed file) keep their own types.

The bytes of an image are untrusted content. Serve SVG with a content-type allowlist and `Content-Disposition: attachment`, check the magic bytes before a
model gets an image (models take no EMF or WMF), never use `PartName` as a file system path, and authorise the presentation before a tool returns its images.
[Extract images](docsight-converting.md#extract-images) in the DocSight page has the full checklist; it applies unchanged.

## Tables

A table is written as a GFM pipe table, with the header row of its `firstRow` flag, merged cells that write their text once and leave the covered cells empty, and a cell that is one line (paragraphs joined with `<br>`).
The rules are [PS-TBL-01](pptsight-markdown.md#ps-tbl-01) to [PS-TBL-04](pptsight-markdown.md#ps-tbl-04). A table with more than 1,000 rows or 4,096 cells fails the conversion ([Limits](#limits)).

A shape with a click link (`a:hlinkClick` on the shape, such as a button or a linked picture) is followed by a line `[Link](https://example.com/)` ([PS-TXT-11](pptsight-markdown.md#ps-txt-11)), unless a run of the same shape already wrote a link to the same destination.

## Result

`PptxMarkdownResult` has these properties:

| Property | Meaning |
|----------|---------|
| `SlideCount` | The slides in the presentation. It does not depend on `Slides` or on `IncludeHiddenSlides`. |
| `SlidesWritten` | The slides whose heading was written. A skipped hidden slide is not written. |
| `LastCompleteSlide` | The number of the last slide written in full, with its notes. 0 if no slide was. A slide that is only a heading is complete, and so is a damaged slide with its notice. A cut leaves the slide that the truncation notice names incomplete. |
| `NextSlide` | After a truncation, the slide to continue from: the slide that the truncation notice names. 0 when the output was not truncated. |
| `DamagedSlideCount` | The written slides that carry the damage notice ([Damaged slides](#damaged-slides)). After a truncation, the slide that the cut names is not counted. |
| `BytesWritten` | The bytes written, including a truncation notice. |
| `BlockCount` | The blocks written. Each slide heading, paragraph, picture line, link line, notes heading, comments heading, comment, notice and table is one block. |
| `IsTruncated` | `true` when `MaxOutputBytes` stopped the output. |

After a truncation, continue with `Slides = SlideRange.From(result.NextSlide)` ([Slide ranges](#slide-ranges)). The rules are [PS-RES-01](pptsight-markdown.md#ps-res-01).

## Errors

PptSight reports a presentation that it cannot read as a `PptSightException`. Its `Kind` property
tells the causes apart. The conditions are listed in [PS-ERR-01](pptsight-markdown.md#ps-err-01). A damaged slide part is not an error ([Damaged slides](#damaged-slides)).

| `PptSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable PowerPoint package: it is not a zip archive, the zip directory is damaged, the presentation part is missing, has another root element or is damaged. A damaged slide part or notes page is not a cause. A copy of an image throws it when the entry is damaged or does not match its size or CRC-32. |
| `Encrypted` | The file is encrypted or protected with a password. |
| `LimitExceeded` | The file passes a reading limit, or an image is larger than the `maxBytes` of a copy. |
| `InternalError` | A defect in PptSight. The `InnerException` holds the original. |

### Which exceptions you see

Every conversion, `GetImages`, `TryGetImage` and the image copies throw `PptSightException` for every failure that comes from the
presentation. This includes a defect in PptSight itself: these members wrap any unexpected exception in a `PptSightException` of
kind `InternalError` and keep the original as the inner exception. `Open` and `OpenAsync` are the exception: they throw
`PptSightException` for a file that is not a readable PowerPoint package, but do not wrap other failures, which come from the file or
the stream before PptSight reads a part. A host that catches `PptSightException` therefore never sees an untyped failure from an
untrusted file. These exceptions keep their own type:

- argument errors;
- misuse: `ObjectDisposedException` after `Dispose`, also for an operation that was running when the presentation was disposed, and
  `InvalidOperationException` for a second concurrent operation on a stream-backed presentation, or for a stream that cannot seek
  passed to `Open`;
- `OperationCanceledException`;
- I/O errors on your own stream or file, including `IOException` for a file that changed after it was opened
  ([Concurrency and lifetime](#concurrency-and-lifetime) says which changes PptSight detects);
- exceptions that your own output stream, `IBufferWriter<byte>` or copy destination throws, as the same instance, even when it
  disposed the presentation first.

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

- Set `MaxOutputBytes` to fit the context window of the model. A small file can expand to a very large output, and one slide can hold a
  large table or chart.
- Check `IsTruncated`, and tell the agent where the text ends. `NextSlide` names the slide to continue from.
- Read a long deck in pieces with `Slides`, so that the agent asks for the slides it needs.
- Set `IncludeComments` when the agent reviews the deck, so it sees what the reviewers asked. Comments, notes, alt text and hidden
  slides are untrusted content too. Set `IncludeHiddenSlides` to `false` when the agent must see only what an audience sees.
- Catch `IOException` for a file that does not exist or cannot be read: `Open` does not wrap it ([Which exceptions you see](#which-exceptions-you-see)).
- Catch `PptSightException` and switch on `Kind`. Do not show an `InternalError` as a problem with the presentation: log the inner
  exception and report it as a PptSight bug.
- Image destinations are part names in the package, such as `ppt/media/image1.png`. The host can give the agent the image when it asks,
  with `PptxDocument.TryGetImage` and `CopyImageToAsync` ([Extract images](#extract-images)), or map the name to a URL with `ImageBaseUrl`.
- Treat the Markdown as untrusted content. A presentation can contain text that tries to give the model instructions (prompt
  injection). Such text can be in a hidden slide, in notes, in alt text, in image part names, in link text, or in text that the slide
  shows in white or very small type. Keep the Markdown apart from your own instructions.

## Concurrency and lifetime

A `PptxDocument` is file-backed when it reads a seekable stream whose type is exactly `FileStream`: a presentation opened from a path, or
from such a stream that you pass. A file-backed presentation allows concurrent operations of any kind, including several conversions and
copies at once. Each operation reads the file through its own zip archive with positional reads of the same handle. The first operation
reuses the archive that `Open` read, so opening and converting once reads the zip directory once. The presentation never opens the file
again by its path, so a `FileStream` opened with `FileShare.None` works.

Any other presentation is stream-backed, including one over a subclass of `FileStream`, which can show a view of its file that positional
reads would bypass. A stream-backed presentation runs one operation at a time: a conversion, a copy, or the first `GetImages` or
`TryGetImage` call, which builds the image list. A second operation while one runs throws `InvalidOperationException`. Once built, the
image list does not change, so later `GetImages` and `TryGetImage` calls work at any time, beside any operation.

An open presentation has these costs:

- A presentation opened from a path holds one file handle, opened with `FileShare.Read`. On Windows this blocks writers and deletes of
  the file until you dispose the presentation. On Linux, replacing the file by a rename leaves the presentation reading the old file.
  PptSight detects two changes and reports them with `IOException`: a length that differs from the length at open, which every operation
  checks when it starts, and a zip directory that differs from the one read at open, which an operation checks when it opens a new
  archive. A rewrite in place that keeps the length is not detected up front: an operation that reads the changed bytes fails with
  `InvalidPackage`, or a copy fails its CRC-32 check.
- A presentation opened with `OpenAsync` from a stream that cannot seek holds its copy, up to 64 MiB, until you dispose it.

Open a presentation per request, or per batch of tool calls on one presentation, rather than one per idle user. `Dispose` does not wait for
operations that run on other threads. Those operations then fail with `ObjectDisposedException`, or complete when they read a stream of
yours that is still open: dispose the presentation after its operations end. It disposes a file that it opened, and leaves a stream that
you passed open.

## Limits

The limits are sized from measurements of real presentations, and they bound the memory of a conversion whatever the input.
The size of a part, its inflate ratio and the inflate budget are checked against the size in the zip directory before a part is read, so the result depends on the file only. A presentation that passes one fails with `PptSightErrorKind.LimitExceeded`, except where the table says otherwise.

| Limit | Value | Applies to |
|-------|-------|------------|
| Zip entries | 4,096 | the open. A slide takes about 5.5 entries (6.2 with notes), so the practical ceiling is about 650 slides with notes. The slide limit below is separate. |
| Central directory | 512 KiB | the open |
| Slides in the slide list | 1,000 | the open |
| Presentation part, relationships parts | 4 MiB each | the open |
| Relationships of the presentation part | 4,096 and 256 KiB of ids and targets | the open fails |
| Start tag with readable attributes | 64 KiB | the presentation part fails the open; a larger tag in a slide has no attributes |
| Slide, layout, notes page, master, chart part, diagram part and comments part | 32 MiB each | a conversion |
| XML inflated by one conversion, all parts together | 128 MiB | a conversion. Media is never inflated. A slide whose placeholder comes after the first 64 KiB is inflated three times, and all three are charged ([PS-LIM-01](pptsight-markdown.md#ps-lim-01)). |
| Inflate ratio | 512 times the compressed size, checked above 8 MiB | each XML part |
| Element nesting | 256 levels | each XML part |
| Group nesting | 32 levels | each slide |
| Relationships kept per slide part | 4,096 and 256 KiB of ids and targets | later ones are dropped |
| Sections read | 1,024 | later sections give no section |
| Layouts in the placeholder cache | 256 | not an error. The cache is cleared when it is full, and a layout is read again when a slide needs it. The output does not depend on the size. |
| Masters in the text style cache | 128 | not an error. The same rule as for layouts, for the masters that the layouts name. |
| Placeholders read per layout | 64 | later ones are ignored |
| Rows of one table | 1,000 | a conversion fails with `LimitExceeded` |
| Cells of one table, covered cells included | 4,096 | a conversion fails with `LimitExceeded` |
| Table buffer | 256 rows or 256 KiB | not an error. A larger table is written row by row, and the header is decided on the rows in the buffer. |
| Chart and diagram parts of one conversion, all together | 64 MiB, and at least 4 KiB for each frame | not an error. A chart or diagram that does not fit in what is left writes nothing, and the slide has the damage notice ([PS-CHT-05](pptsight-markdown.md#ps-cht-05), [PS-SMA-05](pptsight-markdown.md#ps-sma-05)). |
| Series of one chart (category and scatter series, each kind counted for itself) | 64 | later series are not columns, and a line counts them ([PS-CHT-01](pptsight-markdown.md#ps-cht-01)) |
| Rows of one chart table | 512, shared by all scatter series of a chart | later rows are not written, and a line counts the points left out; the category table and the scatter table have a line each ([PS-CHT-02](pptsight-markdown.md#ps-cht-02), [PS-CHT-07](pptsight-markdown.md#ps-cht-07)) |
| Text of the cells of one chart | 256 KiB, and 256 bytes for each cell | the text is cut at a code point |
| Category levels of one chart | 8, not configurable | later levels are not columns, and a line counts them ([PS-CHT-08](pptsight-markdown.md#ps-cht-08)) |
| Format code of a chart number | 128 bytes, not configurable | a longer code is not applied, and the stored text stays ([PS-CHT-09](pptsight-markdown.md#ps-cht-09)) |
| Nodes of one SmartArt diagram | 1,024 | later nodes are not written, and a line counts them ([PS-SMA-04](pptsight-markdown.md#ps-sma-04)) |
| Text of one SmartArt node | 1 KiB | the text is cut at a code point; an equation that the cut would split is not written |
| One equation | 16 KiB of conversion buffer, 64 nested levels, 8 KiB of LaTeX | not an error. The equation is written as the text of its runs ([PS-MTH-04](pptsight-markdown.md#ps-mth-04)). |
| Comments of one slide, replies included | 256, and 256 KiB of text | later comments are not written, and a line counts them ([PS-CMT-03](pptsight-markdown.md#ps-cmt-03)) |
| Text of one comment | 8 KiB | the text is cut at a code point and `…` follows |
| Comment authors of the deck | 1,024, and 128 bytes for a name | later authors have no name, and a line says so ([PS-CMT-04](pptsight-markdown.md#ps-cmt-04)); the name is cut at a code point |
| Alt text | 4,096 bytes for the description and 4,096 for the title | the text is cut at a code point |
| Paragraph buffer | 64 KiB of text, 4,096 items | not an error. A longer paragraph is written in pieces that form one block. |
| Heading text | 1 KiB | the text is cut and `…` follows |
| Section name | 256 bytes | the name is cut |
| Input that cannot seek | 64 MiB | `OpenAsync` |

A zip archive keeps about 440 bytes per entry in memory. The entry limit keeps 64 conversions of a file at the same time within
120 MB for the directories. The slide list and the part-name map cost about 100 bytes per slide.

`ZipArchive` reads the zip directory when it opens a file, so the memory of an open grows with the entries, up to the limit. It does not
grow with the size of a slide, the size of a picture or the output. [PptSight performance](pptsight-performance.md) has the measured speed, peak RSS and
directory memory.

## See also

- [Output contract](pptsight-markdown.md)
- [Performance](pptsight-performance.md)
- [PptSight package README](../src/PptSight/README.md)
