# PptSight

[![NuGet](https://img.shields.io/nuget/v/PptSight)](https://www.nuget.org/packages/PptSight/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](https://github.com/MagnusS0/XLSight/blob/master/LICENSE)

PptSight converts PowerPoint presentations (`.pptx`, `.pptm`, `.potx`, `.potm`, `.ppsx` and `.ppsm`) to
GitHub-flavored Markdown in one streaming pass, for search, indexing and AI agents. Fixed buffers bound its
memory, so memory does not grow with the presentation or its pictures. It has no dependencies and supports
Native AOT and trimming.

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

// Or write to a stream, and stop at 1 MB
using FileStream output = File.Create("deck.md");
PptxMarkdownResult result = deck.ConvertToMarkdown(output, new PptxMarkdownOptions { MaxOutputBytes = 1_000_000 });
Console.WriteLine($"{result.SlidesWritten} slides, truncated: {result.IsTruncated}");

// After a truncation, continue from NextSlide
if (result.IsTruncated)
{
    string rest = deck.ConvertToString(new PptxMarkdownOptions { Slides = SlideRange.From(result.NextSlide) });
}

// List the slides without converting them
foreach (PptxSlideOutline slide in deck.ReadOutline())
{
    Console.WriteLine($"{slide.Number}: {slide.Title ?? "(no title)"}");
}

// Copy an image that the Markdown links to
if (deck.TryGetImage("ppt/media/image1.png", out PptxImage? image))
{
    using FileStream file = File.Create("image1.png");
    deck.CopyImageTo(image, file);
}
```

## What it writes

Each slide becomes a `# Slide N: Title` section, with its notes and, on request, its comments. Shapes
follow in z-order. Tables, charts, SmartArt, equations and links become Markdown. This is one converted
slide:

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

## Not supported

- Legacy `.ppt`, `.odp`, Keynote and Google Slides files.
- Rendering slides to images, OCR, and any reading of picture content.
- Positions, colours, animations and layout.
- Writing or editing a presentation.

A conversion never opens a picture. It writes the alt text and the path inside the file, and
`GetImages`, `TryGetImage` and `CopyImageTo` give the bytes. Alt text and paths are untrusted file content.

## Limits

The reading limits are fixed. Only `MaxOutputBytes` and the `maxBytes` of an image copy are settable.
A file that passes a reading limit fails with `PptSightException` of kind `LimitExceeded`. See
[Limits](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md#limits).

## Documentation

- [Converting PowerPoint presentations](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md): options, slide ranges, images, errors and limits
- [Output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-markdown.md): the exact Markdown, with stable rule ids
- [Performance](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-performance.md): speed, memory and method

## License

[MIT](https://github.com/MagnusS0/XLSight/blob/master/LICENSE). Third-party license notices ship in
the package as `THIRD-PARTY-NOTICES.txt`.
