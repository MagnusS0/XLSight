# Converting PowerPoint presentations

Open a `.pptx`, `.pptm`, `.potx`, `.potm`, `.ppsx` or `.ppsm` file with `PptxDocument` and convert it to Markdown in one streaming pass.
The Markdown is defined in the [output contract](pptsight-markdown.md).

## Open and convert

```csharp
using System.Buffers;
using PptSight;

// From a file path (preferred; see Concurrency and lifetime)
using PptxDocument deck = PptxDocument.Open("deck.pptx");

// To a string
string markdown = deck.ConvertToString();

// To a stream (fixed buffers; memory does not grow with the deck)
using FileStream output = File.Create("deck.md");
PptxMarkdownResult result = deck.ConvertToMarkdown(output);
Console.WriteLine($"{result.SlidesWritten} slides, {result.BytesWritten} bytes");

// To an IBufferWriter<byte>
var writer = new ArrayBufferWriter<byte>();
deck.ConvertToMarkdown(writer);
```

Async variants:

```csharp
await using PptxDocument asyncDeck = await PptxDocument.OpenAsync("deck.pptx", cancellationToken);
await using FileStream asyncOutput = File.Create("deck.md");
await asyncDeck.ConvertToMarkdownAsync(asyncOutput, cancellationToken: cancellationToken);
```

- The output is UTF-8 without a byte order mark, with `\n` line endings.
- `Open(Stream)` needs a seekable stream and throws `InvalidOperationException` otherwise. `OpenAsync(Stream)` copies a
  non-seekable stream into memory first (up to 64 MiB).

## Options

Pass a `PptxMarkdownOptions` to any conversion. The properties are `init`-only.

| Property | Default | Meaning |
|----------|---------|---------|
| `Slides` | `null` (all) | A `SlideRange` to convert |
| `MaxOutputBytes` | `null` (no limit) | Most bytes of Markdown, including the truncation notice |
| `IncludeNotes` | `true` | Write speaker notes under `## Notes` |
| `IncludeHiddenSlides` | `true` | Write hidden slides and flag them. `false` skips them without renumbering. |
| `IncludeComments` | `false` | Write comments under `## Comments` |
| `ImageBaseUrl` | `null` | Text written before each picture and media path. End it with `/`. |

`ImageBaseUrl` rejects the schemes `javascript`, `vbscript` and `data` with `ArgumentException`.

## Select slides

```csharp
using PptxDocument deck = PptxDocument.Open("deck.pptx");

// Slides 3 to 5 (1-based, inclusive)
string part = deck.ConvertToString(new PptxMarkdownOptions { Slides = new SlideRange(3, 5) });

// Slide 12 and every slide after it
string tail = deck.ConvertToString(new PptxMarkdownOptions { Slides = SlideRange.From(12) });
```

- Numbers are positions in the slide list, not the numbers PowerPoint shows. A skipped hidden slide keeps its number.
- An invalid range throws `ArgumentOutOfRangeException`. A range past the last slide gives empty output.

## Read the outline

```csharp
using PptxDocument deck = PptxDocument.Open("deck.pptx");
foreach (PptxSlideOutline slide in deck.ReadOutline())
{
    string hidden = slide.IsHidden ? " (hidden)" : "";
    string section = slide.Section is { } name ? $" [{name}]" : "";
    Console.WriteLine($"{slide.Number}. {slide.Title ?? "(no title)"}{hidden}{section}");
}
```

- One entry for each slide, hidden slides included. `Number` is the number that `SlideRange` takes.
- `Title` is the text of the slide's `# Slide N: Title` heading, as plain text without Markdown escapes. It is `null` for a slide without a title.
- `Section` is the name as the heading's flags comment shows it, or `null`.
- The outline stops reading a slide at a title with its own type. A slide without one, or whose title type comes from the layout, is read to its end, and can fail with `LimitExceeded` as a conversion would. The outline does not check the content after the title, so converting a slide can still fail or report damage.

## Truncate and continue

```csharp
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

- The output ends after the last complete block that fits, followed by a notice that names the slide.
- `NextSlide` is the slide to pass to `SlideRange.From`, or 0 when nothing was cut. Do not use `LastCompleteSlide + 1`.
- Set `MaxOutputBytes` for untrusted input: a small file can expand to a large output.

## Read the result

| Property | Meaning |
|----------|---------|
| `SlideCount` | Slides in the presentation |
| `SlidesWritten` | Slides whose heading was written |
| `LastCompleteSlide` | Number of the last slide written in full, or 0 |
| `NextSlide` | After a truncation, the slide to continue from; otherwise 0 |
| `DamagedSlideCount` | Written slides that carry the damage notice |
| `BytesWritten` | Bytes written, including a truncation notice |
| `BlockCount` | Blocks written (headings, paragraphs, tables, notices and so on) |
| `IsTruncated` | `true` when `MaxOutputBytes` stopped the output |

## Extract images

A conversion never opens a picture. It writes the alt text and the path inside the file, such as `ppt/media/image1.png`.

```csharp
using PptxDocument deck = PptxDocument.Open("deck.pptx");
string markdown = deck.ConvertToString(new PptxMarkdownOptions { ImageBaseUrl = "https://files.example.com/deck-42/" });

foreach (PptxImage image in deck.GetImages())
{
    using FileStream file = File.Create(Path.Combine(outputFolder, $"{Guid.NewGuid():N}.bin"));
    deck.CopyImageTo(image, file, maxBytes: 8 * 1024 * 1024);
}

// One picture by the path the Markdown wrote, without the base URL
if (deck.TryGetImage("ppt/media/image1.png", out PptxImage? found))
{
    await deck.CopyImageToAsync(found, stream, cancellationToken: cancellationToken);
}
```

- `PptxImage` has `PartName` (the zip entry name) and `ContentType` (from the extension).
- `GetImages` lists every image part the slides and notes pages reference. `TryGetImage` returns `false` for a name not in that list.
- `maxBytes` defaults to 16 MiB. A larger image fails with `LimitExceeded` before a byte is written.
- A copy checks the size and CRC-32 and throws `InvalidPackage` on a mismatch. Bytes written before the error stay in the destination.
- Treat names and bytes as untrusted: always pass `maxBytes`, never use `PartName` as a file system path, and check the
  content type before you serve or decode an image.

## Errors

```csharp
try
{
    using PptxDocument deck = PptxDocument.Open("upload.pptx");
    string markdown = deck.ConvertToString();
}
catch (IOException)
{
    // A missing or unreadable file (FileNotFoundException is an IOException)
}
catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.Encrypted)
{
    // Password protected
}
catch (PptSightException ex)
{
    Console.WriteLine($"{ex.Kind}: {ex.Message}");
}
```

| `PptSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | Not a readable PowerPoint package, or an image copy did not match its size or CRC-32 |
| `Encrypted` | The file is encrypted or protected with a password |
| `LimitExceeded` | The file passes a reading limit, or an image is larger than `maxBytes` |
| `InternalError` | A defect in PptSight; `InnerException` holds the original |

- `Open(path)` throws `PptSightException` for a file that is not a presentation. It does not wrap I/O errors: a missing file throws `FileNotFoundException`.
- A conversion wraps an unexpected exception as `InternalError`. Argument errors, `ObjectDisposedException`, `OperationCanceledException`
  and exceptions from your own streams keep their type.
- After an error, the stream and buffer-writer overloads keep the output written so far, which ends at a block boundary.
  `ConvertToString` throws and returns no partial string.
- A damaged slide, notes page, comments part, chart or diagram does not throw. The slide keeps its heading and the text read before the
  damage, gets a notice, and `DamagedSlideCount` counts it.
- PptSight does not check the CRC-32 of zip entries, so accidental damage that still decompresses can give wrong text without a notice.
  The size and depth limits apply either way. Image copies check the CRC-32.

## Concurrency and lifetime

- A presentation opened from a path, or from a `FileStream`, allows concurrent operations.
- Any other presentation runs one operation at a time. A second one throws `InvalidOperationException`.
- A path-based presentation holds one file handle (`FileShare.Read`) until you dispose it. If the file changes after the open, operations throw `IOException`.
- `Dispose` does not wait for running operations, which then throw `ObjectDisposedException`. It leaves a stream you passed in open.

## Limits

The reading limits are fixed. Only `MaxOutputBytes` and the `maxBytes` of an image copy are settable. A file that passes a reading
limit fails with `LimitExceeded`.

| Limit | Value | Fails |
|-------|-------|-------|
| Zip entries | 4,096 | the open (about 650 slides with notes) |
| Slides in the slide list | 1,000 | the open |
| Central directory | 512 KiB | the open |
| Presentation part, relationships parts | 4 MiB each | the open |
| Slide, layout, notes page, master, chart, diagram and comments part | 32 MiB each | a conversion |
| XML inflated by one conversion | 128 MiB | a conversion |
| Inflate ratio | 512 times, checked above 8 MiB | a conversion |
| Element nesting, group nesting | 256 and 32 levels | a conversion |
| Rows of one table | 1,000 | the whole conversion |
| Cells of one table | 4,096 | the whole conversion |
| Input that cannot seek | 64 MiB | `OpenAsync` |

Other caps (chart series, SmartArt nodes, comments) write a line instead of failing. The [output contract](pptsight-markdown.md)
lists them. [Performance](pptsight-performance.md) has speed and memory.
