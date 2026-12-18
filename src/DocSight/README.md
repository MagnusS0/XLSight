# DocSight

[![NuGet](https://img.shields.io/nuget/v/DocSight)](https://www.nuget.org/packages/DocSight/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](https://github.com/MagnusS0/XLSight/blob/master/LICENSE)

DocSight converts Word documents (`.docx`, `.docm`, and `.dotx`) to GitHub-flavored Markdown in one
streaming pass. It has no dependencies, supports Native AOT and trimming, and writes to a stream
with bounded memory. It is version 0.x: the output format can change between minor versions.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/MagnusS0/XLSight/master/docs/images/docsight-dark.png">
  <img src="https://raw.githubusercontent.com/MagnusS0/XLSight/master/docs/images/docsight.png" alt="DocSight converts a Word page to Markdown: the heading becomes a # heading, the numbered list keeps its numbers, a table becomes a pipe table, a bar chart becomes a table of its data, an image becomes a link to its part in the package, and a footnote becomes [^1]">
</picture>

## Installation

```bash
dotnet add package DocSight
```

The package targets .NET 10, so it works in .NET 10 and later projects. It cannot be used from
.NET 8 or 9 projects.

## Quick start

```csharp
using DocSight;

using DocxDocument document = DocxDocument.Open("report.docx");
string markdown = document.ConvertToString();

// Or write to a stream, and stop at 1 MB
using FileStream output = File.Create("report.md");
DocxMarkdownResult result = document.ConvertToMarkdown(output, new DocxMarkdownOptions { MaxOutputBytes = 1_000_000 });
Console.WriteLine($"{result.BytesWritten} bytes, truncated: {result.IsTruncated}");

// Copy an image that the Markdown links to
if (document.TryGetImage("word/media/image1.png", out DocxImage? image))
{
    using FileStream file = File.Create("image1.png");
    document.CopyImageTo(image, file);
}
```

## What it writes

| Word content | Markdown |
|---|---|
| Headings, including numbered headings | `#` to `######` |
| Paragraphs, hard breaks, bold, italic, strikethrough | Paragraphs with escaped text |
| Lists with bullet, numeric, roman, alphabetic, and composite markers | Nested lists with the Word markers |
| Tables | GFM pipe tables |
| Links, bookmarks, fields, table of contents entries | Links and anchors |
| Footnotes and endnotes | `[^n]` references and definitions after the body |
| Text boxes, check boxes, content controls | The text, at the position of the object |
| Tracked changes | The accepted view: insertions stay, deletions go |
| Quote and code styles, equations | Block quotes, fenced code blocks, LaTeX between `$` or `$$` |
| Images, charts, SmartArt diagrams, embedded objects | `![alt](word/media/image1.png)`, a chart table (scatter and bubble points in a table of their own, numbers by their format code), a bullet list, a one-line description |

The [output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-markdown.md) defines each rule.

## Not supported

- `.doc`, RTF and ODT files. DocSight does not write or edit Word documents.
- Image content. DocSight writes the alt text and the part name, such as `word/media/image1.png`, and
  does no OCR. `TryGetImage` and `CopyImageTo` give the bytes.
- Hidden text. Headers, footers and comments are off by default.
- Continuing after `MaxOutputBytes` truncates the output. Raise the limit instead.

## Limits

The reading limits are fixed. Only `MaxOutputBytes` and the `maxBytes` of an image copy are settable.
Set `MaxOutputBytes` for input that you do not trust. A failure that comes from the content of a document
is a `DocSightException`.

## Documentation

- [Converting Word documents](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md): open, convert, options, images, errors, limits
- [Output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-markdown.md): the Markdown for each Word feature
- [Performance](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-performance.md): memory bounds and throughput

## License

[MIT](https://github.com/MagnusS0/XLSight/blob/master/LICENSE). Third-party license notices ship in
the package as `THIRD-PARTY-NOTICES.txt`.
