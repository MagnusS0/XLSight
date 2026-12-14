# PptSight

[![NuGet](https://img.shields.io/nuget/v/PptSight)](https://www.nuget.org/packages/PptSight/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](https://github.com/MagnusS0/XLSight/blob/master/LICENSE)

PptSight converts PowerPoint presentations (`.pptx`, `.pptm`, `.potx`, `.potm`, `.ppsx` and `.ppsm`) to
GitHub-flavored Markdown in one streaming pass, for search, indexing and AI agents. Fixed buffers bound
its memory, so memory does not grow with the presentation or its pictures. It has no dependencies (the
ported code in `THIRD-PARTY-NOTICES.txt` is source, not a package) and supports Native AOT and trimming.
It is independent of the XLSight Excel packages. It is version 0.x: the format of the output can change
between minor versions, although the rule ids of the output contract stay.

## Installation

```bash
dotnet add package PptSight
```

The package targets .NET 10 and later. It cannot be used from .NET 8 or 9 projects.

## Quick start

```csharp
using PptSight;

using PptxDocument deck = PptxDocument.Open("deck.pptx");
string markdown = deck.ConvertToString();
```

To read a long deck in pieces, write to a stream with `MaxOutputBytes`. After a truncation, `NextSlide` is
the slide to continue from (`SlideRange.From(result.NextSlide)`), and it is 0 when nothing was cut:

```csharp
using FileStream output = File.Create("deck.md");
PptxMarkdownResult result = deck.ConvertToMarkdown(output, new PptxMarkdownOptions { MaxOutputBytes = 1_000_000 });
if (result.IsTruncated)
{
    Console.WriteLine($"The output reached MaxOutputBytes. Continue from slide {result.NextSlide}.");
}
```

`PptxDocument` is the whole API:

- **Open:** `Open` and `OpenAsync` take a file or a stream. `OpenAsync` copies a stream that cannot seek into
  memory first, up to 64 MiB.
- **Convert:** `ConvertToMarkdown` (stream or buffer writer), `ConvertToMarkdownAsync` and `ConvertToString`
  take per-call options: `Slides`, `MaxOutputBytes`, `IncludeNotes`, `IncludeHiddenSlides`,
  `IncludeComments` and `ImageBaseUrl`.
- **Images:** `GetImages`, `TryGetImage` and `CopyImageTo` or `CopyImageToAsync` give the images that the
  Markdown links to. A copy returns the number of bytes written, stops at `maxBytes` (16 MiB by default), and
  checks size and CRC-32, so a corrupted image fails instead of returning garbage.

A presentation opened from a path allows concurrent operations. A presentation over any other stream runs one
operation at a time. See [Converting PowerPoint presentations](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md)
and [Convert presentations for an AI agent](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md#convert-presentations-for-an-ai-agent).

## What it writes

Each slide becomes a `# Slide N: Title` section, with its flags (hidden, section) in a comment after the
heading. The shapes follow in z-order, the order in which the author stacked them. It is not a visual
reading order. This is one converted slide (the fixture is in `ReadmeSampleTests`):

```markdown
# Slide 1: Quarterly results

<!-- slide 1 hidden section="Finance" -->

- Revenue grew 12% year over year
  - North led the growth
- Costs stayed flat

| Region | Revenue |
| --- | --- |
| North | 4.2 |
| South | 3.1 |

**Revenue by region**

|  | Q3 |
| --- | --- |
| North | 4.2 |
| South | 3.1 |

![Photo of the new office](ppt/media/image1.png)

## Notes

Mention the hiring plan.

Ask for questions.
```

| PowerPoint content | Markdown |
|---|---|
| Text of shapes, placeholders and groups | Paragraphs with escaped text, bold, italic, strikethrough, superscript, subscript, line breaks |
| Bulleted and numbered lists | Nested lists, with the bullets that layouts and masters give |
| Links, slide jumps, fields, click links of shapes | Links, `[text](#slide-N)`, and a link line after the shape |
| Tables | GFM pipe tables, with the header row and merged cells |
| Pictures, video and audio | `![alt](ppt/media/image1.png)` and `[alt](ppt/media/media1.mp4)` |
| Charts | A title in bold and a table of the cached values; scatter and bubble points in a table of their own |
| SmartArt diagrams | A nested list of the text of the nodes |
| Equations | LaTeX between `$` or `$$` |
| Embedded objects | One line with the program identifier, and the preview picture |
| Speaker notes | A `## Notes` section inside the slide |
| Comments (on request) | A `## Comments` section inside the slide |

Slides start with `# Slide N`, so `^# Slide (\d+)` splits the output into slides, and a range of one slide is
the same text as that slide in the full output. The [output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-markdown.md)
defines each rule, and its exclusions table lists what PptSight leaves out.

## Not supported and limits

- Not supported: legacy `.ppt`, `.odp`, Keynote and Google Slides files; rendering slides to images; OCR or
  any reading of picture content; positions, colours, animations and layout; writing or editing a presentation.
- A conversion never opens a picture. It writes the alt text and the path of the picture inside the file, such
  as `ppt/media/image1.png`. `ImageBaseUrl` puts a URL before that path. Alt text and paths are untrusted file
  content.
- `MaxOutputBytes` ends the output after the last complete block that fits, with a truncation notice. Set a
  limit for untrusted input.
- A damaged slide, notes page or comments part does not stop the conversion: the slide has its heading, the
  text that could be read, and a notice, and `DamagedSlideCount` counts it.
- The limits are fixed, and only the options above are configurable. The zip-entry limit allows about 650
  slides with notes (the slide limit is 1,000). A file that passes a limit fails with `LimitExceeded`. One table
  with more than 1,000 rows or 4,096 cells fails the whole conversion, not only the slide. The
  [converting page](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md#limits) lists the limits.

## Errors

PptSight reports a presentation that it cannot read as a `PptSightException`. Its `Kind` property tells
the causes apart:

| `PptSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable PowerPoint package. |
| `Encrypted` | The file is encrypted or protected with a password. |
| `LimitExceeded` | The file passes a reading limit, such as part size, inflate ratio, or nesting depth. |
| `InternalError` | A defect in PptSight. The `InnerException` holds the original. |

`Open` does not wrap I/O errors: a missing file throws `FileNotFoundException`, an `IOException`. See
[Errors](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md#errors) for which
exceptions you see and what stays in the output after an error.

## Performance

A typical public deck converts in about 1.25 ms (median over 200 real decks), with about 5 MiB of memory
that does not grow with the file or its media. The
[performance page](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-performance.md) has the
numbers, a comparison with other converters (one is faster), and the method.

## Documentation

- Using the API, options, errors and limits: [Converting PowerPoint presentations](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md)
- The exact output and its rule ids: [Output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-markdown.md)
- Speed and memory: [Performance](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-performance.md)

## License

[MIT](https://github.com/MagnusS0/XLSight/blob/master/LICENSE). Third-party license notices ship in
the package as `THIRD-PARTY-NOTICES.txt`.
