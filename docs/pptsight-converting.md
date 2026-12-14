# Converting PowerPoint presentations with PptSight

> **Status: in development.** PptSight has no converter yet. This page describes the planned API.
> The options, result and error types exist in the package. `PptxDocument`, which opens a
> presentation and converts it, does not. Nothing here is released.

PptSight will convert a `.pptx` file to Markdown in one streaming pass. The planned public API
mirrors [DocSight](docsight-converting.md): the handle `PptxDocument`, the options class
`PptxMarkdownOptions`, the result class `PptxMarkdownResult`, the range struct `SlideRange`, and the
error types `PptSightException` and `PptSightErrorKind`. The Markdown will follow the
[output contract](pptsight-markdown.md).

## API

Open a presentation once, then convert it with per-call options. These members are planned:

| Member | Input or output |
|--------|-----------------|
| `PptxDocument.Open(string path)`, `Open(Stream stream)` | file, seekable stream |
| `PptxDocument.OpenAsync(string path, cancellationToken)`, `OpenAsync(Stream stream, cancellationToken)` | file, any stream |
| `ConvertToMarkdown(IBufferWriter<byte> output, options)`, `ConvertToMarkdown(Stream output, options)` | buffer writer, stream |
| `ConvertToMarkdownAsync(Stream output, options, cancellationToken)` | stream |
| `ConvertToString(options)` | `string` |

`OpenAsync` copies a stream that cannot seek into memory, up to 64 MiB. Pass a file path or a seekable
stream for a larger file.

## Options

`PptxMarkdownOptions` exists in the package. It has these settings:

| Property | Default | Meaning |
|----------|---------|---------|
| `MaxOutputBytes` | `null` (no limit) | The most bytes of Markdown, including the truncation notice. A value must not be negative. |
| `ImageBaseUrl` | `null` | Text that is written before the part name of each picture. End it with `/`. A value with the scheme `javascript`, `vbscript` or `data` throws `ArgumentException`. |
| `IncludeNotes` | `true` | Write the speaker notes of each slide. |
| `IncludeHiddenSlides` | `true` | Write hidden slides and flag them. `false` skips them without renumbering the other slides. |
| `IncludeComments` | `false` | Write the comments of each slide. |
| `Slides` | `null` (every slide) | A `SlideRange` of slides to convert. |

`SlideRange` is a struct with 1-based, inclusive slide numbers. `new SlideRange(3, 5)` selects the
slides 3 to 5, and `SlideRange.From(12)` selects slide 12 and every slide after it. A start below 1,
or an end before the start, throws `ArgumentOutOfRangeException`. A range that starts after the last
slide selects no slides.

## Result

`PptxMarkdownResult` has these properties:

| Property | Meaning |
|----------|---------|
| `SlideCount` | The slides in the presentation. It does not depend on `Slides` or on `IncludeHiddenSlides`. |
| `SlidesWritten` | The slides whose heading was written. |
| `LastCompleteSlide` | The number of the last slide written in full, notes included. 0 if no slide was. |
| `DamagedSlideCount` | The written slides that PptSight could not read completely. |
| `BytesWritten` | The bytes written, including a truncation notice. |
| `BlockCount` | The blocks written. |
| `IsTruncated` | `true` when `MaxOutputBytes` stopped the output. |

## Errors

PptSight reports a presentation that it cannot read as a `PptSightException`. Its `Kind` property
tells the causes apart:

| `PptSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable PowerPoint package. |
| `Encrypted` | The file is encrypted or protected with a password. |
| `LimitExceeded` | The file passes a reading limit. |
| `InternalError` | A defect in PptSight. The `InnerException` holds the original. |

Damage that is limited to one slide does not stop the conversion. PptSight writes a notice in that slide,
continues, and counts the slide in `DamagedSlideCount`. The limits and the notice text are not final.
