# PptSight

[![NuGet](https://img.shields.io/nuget/v/PptSight)](https://www.nuget.org/packages/PptSight/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](https://github.com/MagnusS0/XLSight/blob/master/LICENSE)

PptSight converts PowerPoint presentations (`.pptx`, `.pptm`, `.potx`, `.potm`, `.ppsx` and `.ppsm`) to
GitHub-flavored Markdown in one streaming pass. When it writes to a stream or a buffer writer, fixed
buffers bound its memory use, so memory does not grow with the presentation or its pictures. It has no
dependencies and supports Native AOT and trimming. It is version 0.x: the output format can change
between minor versions.

## Installation

```bash
dotnet add package PptSight
```

The package targets .NET 10, so it works in .NET 10 and later projects. It cannot be used from
.NET 8 or 9 projects.

## Quick start

```csharp
using PptSight;

using PptxDocument deck = PptxDocument.Open("deck.pptx");

// The whole output as a string, held in memory.
string markdown = deck.ConvertToString();

// To a stream: memory use does not grow with the presentation.
// The output is UTF-8 without a byte order mark.
using FileStream output = File.Create("deck.md");
PptxMarkdownResult result = deck.ConvertToMarkdown(output, new PptxMarkdownOptions
{
    Slides = SlideRange.From(12),
    MaxOutputBytes = 1_000_000,
});

Console.WriteLine($"{result.SlidesWritten} of {result.SlideCount} slides, {result.BytesWritten} bytes");
if (result.IsTruncated)
{
    Console.WriteLine($"The output reached MaxOutputBytes. Continue from the slide after {result.LastCompleteSlide}.");
}
```

`PptxDocument` is the whole API: `Open` and `OpenAsync` open a file or a stream, `ConvertToMarkdown`,
`ConvertToMarkdownAsync` and `ConvertToString` convert it with per-call options, and `GetImages`,
`TryGetImage` and `CopyImageTo` or `CopyImageToAsync` give the images that the Markdown links to.
`OpenAsync` copies a stream that cannot seek into memory first, up to 64 MiB. A presentation opened
from a path allows concurrent conversions and copies. See
[Converting PowerPoint presentations](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md).
To feed presentations to an AI agent, see
[Convert presentations for an AI agent](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md#convert-presentations-for-an-ai-agent).

`TryGetImage` finds an image by its destination in the Markdown, and `CopyImageToAsync` copies its
bytes with a size cap and checks them against the zip directory:

```csharp
await using PptxDocument deck = await PptxDocument.OpenAsync("deck.pptx");
if (deck.TryGetImage("ppt/media/image1.png", out PptxImage? image))
{
    await using FileStream file = File.Create("image1.png");
    await deck.CopyImageToAsync(image, file);
}
```

The image bytes are file content. See
[Extract images](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md#extract-images)
for the host checklist.

## What it writes

Each slide becomes a `# Slide N: Title` section, with its flags (hidden, section) in a comment after
the heading. The shapes follow in z-order, the order in which the author stacked them. It is not a visual
reading order.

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

The [output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-markdown.md) defines each rule.

## Limits

- PptSight reads the shapes of a slide, with the bullets that its layout and master give.
  It does not draw the slide, so it writes no positions, no colours and no animations. The shape order
  is z-order.
- A conversion never opens a picture. It writes the alt text of a picture and the name of its part in the
  package, such as `ppt/media/image1.png`. `ImageBaseUrl` puts a URL before that name. Alt text and part
  names are untrusted file content. A picture that PowerPoint marks as decorative writes nothing.
- Hidden slides are written and flagged unless `IncludeHiddenSlides` is `false`. Comments are written
  only with `IncludeComments`.
- `MaxOutputBytes` truncates the output after the last complete unit that fits and ends it with a
  truncation notice that names the slide where the output ends. Set a limit for untrusted input.
- A slide part, a notes page or a comments part that is damaged does not stop the conversion: the
  slide has its heading, the text that could be read, and a notice, and `DamagedSlideCount` counts it.
- Fixed limits protect memory, such as 4,096 zip entries and 1,000 slides. The
  [converting page](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md#limits) lists them.

## Errors

PptSight reports a presentation that it cannot read as a `PptSightException`. Its `Kind` property tells
the causes apart:

| `PptSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable PowerPoint package. |
| `Encrypted` | The file is encrypted or protected with a password. |
| `LimitExceeded` | The file passes a reading limit, such as part size, inflate ratio, or nesting depth. |
| `InternalError` | A defect in PptSight. The `InnerException` holds the original. |

Catch `PptSightException` to handle every failure that comes from a presentation, from conversions and
image copies alike. Output written before an error stays in the stream or buffer writer.
`ConvertToString` returns no partial string. See
[Errors](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md#errors).

## Performance

On the benchmark sets, the median presentation converts in well under a millisecond. The
[performance page](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-performance.md) has the
measured time, allocation and peak memory, and the method.

## License

[MIT](https://github.com/MagnusS0/XLSight/blob/master/LICENSE). Third-party license notices ship in
the package as `THIRD-PARTY-NOTICES.txt`.
