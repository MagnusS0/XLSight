# DocSight

[![NuGet](https://img.shields.io/nuget/v/DocSight)](https://www.nuget.org/packages/DocSight/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](https://github.com/MagnusS0/XLSight/blob/master/LICENSE)

DocSight converts Word documents (`.docx`, `.docm`, and `.dotx`) to GitHub-flavored Markdown in one
streaming pass. When it writes to a stream or a buffer writer, fixed buffers bound its memory use, so
memory does not grow with the document. It has no dependencies and supports Native AOT and trimming.
It is version 0.x: the output format can change between minor versions.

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

// The whole output as a string, held in memory.
string markdown = document.ConvertToString();

// To a stream: memory use does not grow with the document.
// The output is UTF-8 without a byte order mark.
using FileStream output = File.Create("report.md");
DocxMarkdownResult result = document.ConvertToMarkdown(output, new DocxMarkdownOptions { MaxOutputBytes = 1_000_000 });

Console.WriteLine($"{result.BytesWritten} bytes, {result.BlockCount} blocks");
if (result.IsTruncated)
{
    Console.WriteLine("The output reached MaxOutputBytes.");
}
```

`DocxDocument` is the whole API: `Open` and `OpenAsync` open a file or a stream, `ConvertToMarkdown`,
`ConvertToMarkdownAsync` and `ConvertToString` convert it with per-call options, and `GetImages`,
`TryGetImage` and `CopyImageToAsync` give the images that the Markdown links to. `OpenAsync` copies a
stream that cannot seek into memory first, up to 64 MiB. A document opened from a path allows
concurrent conversions and copies. See
[Converting Word documents](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md).
To feed documents to an AI agent, see
[Convert documents for an AI agent](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md#convert-documents-for-an-ai-agent).

`TryGetImage` finds an image by its destination in the Markdown, and `CopyImageToAsync` copies its
bytes with a size cap:

```csharp
await using DocxDocument document = await DocxDocument.OpenAsync("report.docx");
if (document.TryGetImage("word/media/image1.png", out DocxImage? image))
{
    await using FileStream file = File.Create("image1.png");
    await document.CopyImageToAsync(image, file);
}
```

The image bytes are document content. See
[Extract images](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md#extract-images)
for the host checklist.

## Breaking change in 0.2.0

The static class `DocxMarkdown` of 0.1.0 is removed. Open a `DocxDocument`, then convert it:

| 0.1.0 | 0.2.0 |
|-------|-------|
| `DocxMarkdown.Convert(path, output, options)` | `using var document = DocxDocument.Open(path);` then `document.ConvertToMarkdown(output, options)` |
| `DocxMarkdown.ConvertToString(path, options)` | `using var document = DocxDocument.Open(path);` then `document.ConvertToString(options)` |
| `await DocxMarkdown.ConvertAsync(input, output, options, cancellationToken)` | `await using var document = await DocxDocument.OpenAsync(input, cancellationToken);` then `await document.ConvertToMarkdownAsync(output, options, cancellationToken)` |

The stream overloads map the same way. See
[Breaking change in 0.2.0](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md#breaking-change-in-020).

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
| Images, charts, SmartArt diagrams, embedded objects | `![alt](word/media/image1.png)`, a chart table, a bullet list, a one-line description |

The [output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-markdown.md) defines each rule.

## Limits

- DocSight reads the document once. A bookmark gets an anchor only when a link that comes before it
  names it. A link that comes after its bookmark is plain text.
- DocSight drops hidden text. By default it also drops headers, footers and comments:
  `IncludeHeadersAndFooters` and `IncludeComments` add them, between HTML comment lines. It writes
  no destination for unsafe schemes such as `javascript:` and `data:`.
- A conversion never opens a picture. It writes the alt text of an image and the name of its part in the
  package, such as `word/media/image1.png`. `ImageBaseUrl` puts a URL before that name. Alt text and
  part names are untrusted document content. An image that Word marks as decorative writes nothing.
- `MaxOutputBytes` truncates the output after the last complete unit that fits and ends it with a
  truncation notice. If the limit is too small to hold even the notice, the output is empty and
  `IsTruncated` is `true`. Set a limit for untrusted input.
- Fixed limits protect memory, such as 16,384 notes. The
  [contract](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-markdown.md#md-lim-01) lists them.

## Errors

DocSight reports a document that it cannot read as a `DocSightException`. Its `Kind` property tells
the causes apart:

| `DocSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable Word package. |
| `Encrypted` | The file is encrypted or protected with a password. |
| `LimitExceeded` | The file passes a reading limit, such as part size, inflate ratio, or nesting depth. |
| `InternalError` | A defect in DocSight. The `InnerException` holds the original. |

Catch `DocSightException` to handle every failure that comes from a document, from conversions and
image copies alike. Output written before
an error stays in the stream or buffer writer. `ConvertToString` returns no partial string. See [Errors](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md#errors).

## License

[MIT](https://github.com/MagnusS0/XLSight/blob/master/LICENSE). Third-party license notices ship in
the package as `THIRD-PARTY-NOTICES.txt`.
