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
string markdown = document.ConvertToString(); // The whole output, held in memory.
```

To write to a stream, where memory use does not grow with the document (the output is UTF-8 without a
byte order mark):

```csharp
using FileStream output = File.Create("report.md");
DocxMarkdownResult result = document.ConvertToMarkdown(output, new DocxMarkdownOptions { MaxOutputBytes = 1_000_000 });

Console.WriteLine($"{result.BytesWritten} bytes, {result.BlockCount} blocks");
if (result.IsTruncated)
{
    Console.WriteLine("The output reached MaxOutputBytes.");
}
```

DocSight has no way to continue after a truncation. To read more of the document, raise `MaxOutputBytes`
or convert the whole document to a stream.

`DocxDocument` is the entry point. `Open` and `OpenAsync` open a file or a stream, `ConvertToMarkdown`,
`ConvertToMarkdownAsync` and `ConvertToString` convert it with per-call `DocxMarkdownOptions`, and
`GetImages`, `TryGetImage`, `CopyImageTo` and `CopyImageToAsync` give the images that the Markdown links
to. The other public types are `DocxMarkdownResult`, `DocxImage`, `DocSightException` and
`DocSightErrorKind`. `OpenAsync` copies a stream that cannot seek into memory first, up to 64 MiB. A document opened from a path allows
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
[Hosting untrusted documents](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md#hosting-untrusted-documents)
for the host checklist.

## What it writes

This is the start of the output for a small test document (the fixture is `text.docx` in the test project,
and `ReadmeSampleTests` fails when this sample drifts from the converter):

```markdown
# Fixture Document

Plain paragraph with **bold**, *italic*, and ~~struck~~ runs.

**Style-bold paragraph with a NotBold-styled span inside.**

## Lists

1. First numbered
2. Second numbered
   - a) Alpha sub one
   - b) Alpha sub two
     - i. Roman sub sub
3. Third numbered
```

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

## Scope and limits

- Reads `.docx`, `.docm` and `.dotx`. It does not read `.doc`, RTF or ODT, and it does not write or edit
  Word documents.
- Images are linked, not read. A conversion never opens a picture: it writes the alt text and the name of
  its part in the package, such as `word/media/image1.png`. `ImageBaseUrl` puts a URL before that name,
  and `TryGetImage` with `CopyImageToAsync` read the bytes. DocSight does no OCR.
- The reading limits are fixed. Only `MaxOutputBytes` and the `maxBytes` of an image copy (16 MiB by
  default) are settable.
- DocSight reads the document once. A bookmark gets an anchor only when a link that comes before it
  names it. A link that comes after its bookmark is plain text.
- DocSight drops hidden text. By default it also drops headers, footers and comments:
  `IncludeHeadersAndFooters` and `IncludeComments` add them, between HTML comment lines. It writes
  no destination for unsafe schemes such as `javascript:` and `data:`.
- Alt text and part names are untrusted document content. An image that Word marks as decorative writes
  nothing.
- `MaxOutputBytes` truncates the output after the last complete unit that fits and ends it with a
  truncation notice. Set a limit for untrusted input. There is no way to continue after a truncation.
- Fixed limits protect memory, such as 16,384 notes and a 128 MiB main part. The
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

Catch `DocSightException` to handle every failure that comes from the content of a document, from
conversions and image copies alike. `Open(path)` does not wrap file errors: a missing file throws
`FileNotFoundException`, and a file that you cannot read throws `UnauthorizedAccessException` or
`IOException`. Output written before an error stays in the stream or buffer writer. `ConvertToString`
returns no partial string. See [Errors](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md#errors).

## License

[MIT](https://github.com/MagnusS0/XLSight/blob/master/LICENSE). Third-party license notices ship in
the package as `THIRD-PARTY-NOTICES.txt`.
