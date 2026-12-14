# Converting PowerPoint presentations with PptSight

> **Status: in development.** PptSight writes a heading for each slide, with its number, its title and its flags, and
> then its shapes in z-order (not a visual reading order): text, lists, tables, pictures and media links, and the alt text of shapes. Notes, charts, diagrams and objects are not written yet.
> Nothing here is released.

PptSight converts a `.pptx` file to Markdown in one streaming pass. The API mirrors [DocSight](docsight-converting.md):
the handle `PptxDocument`, the options class `PptxMarkdownOptions`, the result class `PptxMarkdownResult`, the range
struct `SlideRange`, and the error types `PptSightException` and `PptSightErrorKind`. The Markdown follows the
[output contract](pptsight-markdown.md).

```csharp
using PptSight;

using PptxDocument deck = PptxDocument.Open("deck.pptx");
PptxMarkdownResult result = deck.ConvertToMarkdown(output, new PptxMarkdownOptions
{
    Slides = SlideRange.From(12),
    IncludeHiddenSlides = false,
});
```

## API

Open a presentation once, then convert it with per-call options.

| Member | Input or output |
|--------|-----------------|
| `PptxDocument.Open(string path)`, `Open(Stream stream)` | file, seekable stream |
| `PptxDocument.OpenAsync(string path, cancellationToken)`, `OpenAsync(Stream stream, cancellationToken)` | file, any stream |
| `ConvertToMarkdown(IBufferWriter<byte> output, options)`, `ConvertToMarkdown(Stream output, options)` | buffer writer, stream |
| `ConvertToMarkdownAsync(Stream output, options, cancellationToken)` | stream |
| `ConvertToString(options)` | `string` |
| `Dispose()`, `DisposeAsync()` | closes the file that `Open` opened |

Opening reads the zip directory, the presentation part and its relationships: the slide list, the sections and the
number of the first slide. The slide parts are read by the conversions. A conversion reads only the slides that
`Slides` selects, and it reads each of them once, to its end: a damaged slide fails the same way wherever its title is.

`OpenAsync` copies a stream that cannot seek into memory, up to 64 MiB. Pass a file path or a seekable stream for a
larger file. The synchronous `Open(Stream)` throws `InvalidOperationException` for a stream that cannot seek.

A presentation opened from a path, or from a `FileStream`, allows several conversions at the same time: each one reads
through its own zip archive. A presentation over any other stream converts one call at a time; a second call that
starts while one runs throws `InvalidOperationException`. A conversion checks the cancellation token before each slide.
The presentation disposes a stream that it opened and leaves the stream of a caller open.

## Options

`PptxMarkdownOptions` has these settings. A setting that applies to content that is not written yet is accepted and has no effect.

| Property | Default | Meaning |
|----------|---------|---------|
| `MaxOutputBytes` | `null` (no limit) | The most bytes of Markdown, including the truncation notice. A value must not be negative. |
| `ImageBaseUrl` | `null` | Text that is written before the part name of each picture and each media file, such as `https://host/deck-42/`. End it with `/`: PptSight adds nothing and encodes nothing. External pictures and links do not use it. A value with the scheme `javascript`, `vbscript` or `data` throws `ArgumentException`. See [Pictures](#pictures). |
| `IncludeNotes` | `true` | Write the speaker notes of each slide. Notes are not written yet. |
| `IncludeHiddenSlides` | `true` | Write hidden slides and flag them. `false` skips them without renumbering the other slides. |
| `IncludeComments` | `false` | Write the comments of each slide. Comments are not written yet. |
| `Slides` | `null` (every slide) | A `SlideRange` of slides to convert. |

`SlideRange` is a struct with 1-based, inclusive slide numbers. `new SlideRange(3, 5)` selects the
slides 3 to 5, and `SlideRange.From(12)` selects slide 12 and every slide after it. A start below 1,
or an end before the start, throws `ArgumentOutOfRangeException`. A range that starts after the last
slide selects no slides.

## Pictures

A picture is written as `![alt](ppt/media/image1.png)`: the alt text of the shape, and the name of the picture in the zip archive of the file. PptSight never reads a picture, so pictures do not change the memory of a conversion.
`ImageBaseUrl` puts text before the name, so `https://host/deck-42/` gives `![alt](https://host/deck-42/ppt/media/image1.png)`. A host that serves the pictures of the file under that address fetches them
from the package. The name is the name of the zip entry, so it can hold a space, `#` or `%` that a URL does not allow after a plain prefix, and a host that stores the pictures under other names maps the name instead of prefixing it.
A picture without alt text is `![](ppt/media/image1.png)`, a decorative picture is not written, and a picture that is linked from the web is `![alt](https://example.com/pic.png)` without the base URL.
Video and audio are written as a link to the media part, such as `[Two mice](ppt/media/media1.mp4)`. The rules are [PS-IMG-01](pptsight-markdown.md#ps-img-01) to [PS-IMG-08](pptsight-markdown.md#ps-img-08).
The alt text and the part names are content of the file: treat them as untrusted input, as the text of the slides.

## Tables

A table is written as a GFM pipe table, with the header row of its `firstRow` flag, merged cells that write their text once and leave the covered cells empty, and a cell that is one line (paragraphs joined with `<br>`).
The rules are [PS-TBL-01](pptsight-markdown.md#ps-tbl-01) to [PS-TBL-04](pptsight-markdown.md#ps-tbl-04). A table with more than 1,000 rows or 4,096 cells fails the conversion ([Limits](#limits)).

## Result

`PptxMarkdownResult` has these properties:

| Property | Meaning |
|----------|---------|
| `SlideCount` | The slides in the presentation. It does not depend on `Slides` or on `IncludeHiddenSlides`. |
| `SlidesWritten` | The slides whose heading was written. |
| `LastCompleteSlide` | The number of the last slide written in full. 0 if no slide was. A slide that is only a heading is complete. A cut in the body of a slide leaves that slide incomplete. |
| `DamagedSlideCount` | The written slides that PptSight could not read completely. It is 0 for now: a damaged slide part stops the conversion with an error. |
| `BytesWritten` | The bytes written, including a truncation notice. |
| `BlockCount` | The blocks written. Each slide heading, paragraph, picture line and table is one block. |
| `IsTruncated` | `true` when `MaxOutputBytes` stopped the output. |

## Errors

PptSight reports a presentation that it cannot read as a `PptSightException`. Its `Kind` property
tells the causes apart. The conditions are listed in [PS-ERR-01](pptsight-markdown.md#ps-err-01).

| `PptSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable PowerPoint package: it is not a zip archive, the presentation part is missing or has another root element, or a part is damaged. |
| `Encrypted` | The file is encrypted or protected with a password. |
| `LimitExceeded` | The file passes a reading limit. |
| `InternalError` | A defect in PptSight. The `InnerException` holds the original. |

Argument errors, I/O errors, cancellation and exceptions of the caller's writer keep their own types. The output that a
conversion wrote before an error is valid Markdown that ends at a block boundary, and the members that write to a stream or a
buffer writer keep it. `ConvertToString` returns nothing after an error.

A slide whose relationship names no part is not an error: the slide has its number and a heading without a title. A slide
part that is damaged is an error in this version, wherever the damage is in the part. Writing a notice in that slide and going on is planned.

## Limits

The limits are sized from measurements of real presentations, and they bound the memory of a conversion whatever the input. A
The size of a part, its inflate ratio and the inflate budget are checked against the size in the zip directory before a part is read, so the result depends on the file only. A presentation that passes one fails with `PptSightErrorKind.LimitExceeded`, except where the table says otherwise.

| Limit | Value | Applies to |
|-------|-------|------------|
| Zip entries | 4,096 | the open. A slide takes about 5.5 entries (6.2 with notes), so the practical ceiling is about 650 slides with notes. The slide limit below is separate. |
| Central directory | 512 KiB | the open |
| Slides in the slide list | 1,000 | the open |
| Presentation part, relationships parts | 4 MiB each | the open |
| Relationships of the presentation part | 4,096 and 256 KiB of ids and targets | the open fails |
| Start tag with readable attributes | 64 KiB | the presentation part fails the open; a larger tag in a slide has no attributes |
| Slide, layout part | 32 MiB each | a conversion |
| XML inflated by one conversion, all parts together | 128 MiB | a conversion. Media is never inflated. |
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
| Alt text | 4,096 bytes for the description and 4,096 for the title | the text is cut at a code point |
| Paragraph buffer | 64 KiB of text, 4,096 items | not an error. A longer paragraph is written in pieces that form one block. |
| Heading text | 1 KiB | the text is cut and `…` follows |
| Section name | 256 bytes | the name is cut |
| Input that cannot seek | 64 MiB | `OpenAsync` |

A zip archive keeps about 440 bytes per entry in memory. The entry limit keeps 64 conversions of a file at the same time within
120 MB for the directories. The slide list and the part-name map cost about 100 bytes per slide.

`ZipArchive` reads the zip directory when it opens a file, so the memory of an open grows with the entries, up to the limit. It does not
grow with the size of a slide, the size of a picture or the output.
