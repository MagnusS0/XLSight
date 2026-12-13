# DocSight

[![NuGet](https://img.shields.io/nuget/v/DocSight)](https://www.nuget.org/packages/DocSight/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](https://github.com/MagnusS0/XLSight/blob/master/LICENSE)

DocSight converts Word documents (`.docx`, `.docm`, and `.dotx`) to GitHub-flavored Markdown in one
streaming pass. When it writes to a stream or a buffer writer, fixed buffers bound its memory use, so
memory does not grow with the document. It has no dependencies and supports Native AOT and trimming.
It is version 0.x: the output format can change between minor versions.

## Installation

```bash
dotnet add package DocSight
```

The package targets .NET 10, so it works in .NET 10 and later projects. It cannot be used from
.NET 8 or 9 projects.

## Quick start

```csharp
using DocSight;

// The whole output as a string, held in memory.
string markdown = DocxMarkdown.ConvertToString("report.docx");

// Stream to stream: memory use does not grow with the document.
// The output is UTF-8 without a byte order mark.
using FileStream input = File.OpenRead("report.docx");
using FileStream output = File.Create("report.md");
DocxMarkdownResult result = DocxMarkdown.Convert(input, output, new DocxMarkdownOptions { MaxOutputBytes = 1_000_000 });

Console.WriteLine($"{result.BytesWritten} bytes, {result.BlockCount} blocks");
if (result.IsTruncated)
{
    Console.WriteLine("The output reached MaxOutputBytes.");
}
```

`DocxMarkdown` also writes to an `IBufferWriter<byte>` and has `ConvertAsync` overloads. An
asynchronous conversion copies an input stream that cannot seek into memory first, up to 64 MiB. See
[Converting Word documents](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md).
To feed documents to an AI agent, see
[Convert documents for an AI agent](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md#convert-documents-for-an-ai-agent).

## Example output

The test document `handmade-rich.docx` holds a paragraph, a bar chart, a SmartArt diagram, an image
with alt text, an embedded Excel worksheet, and a final paragraph. DocSight writes this Markdown:

```markdown
Rich objects follow.

**Quarterly Widgets**

| Quarter | Widgets |
| --- | --- |
| Q1 | 10 |
| Q2 | 14 |

- Plan
- Build
- Ship

![tiny dot image](word/media/dot.png)

Embedded object: Excel.Sheet.12

After the objects.
```

The chart becomes its title and a table of its data, and the diagram becomes a bullet list. The image
becomes its alt text and the name of its part in the package, and the embedded object becomes a
one-line description.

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
- DocSight never opens a picture. It writes the alt text of an image and the name of its part in the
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

Catch `DocSightException` to handle every failure that comes from a document. Output written before
an error stays in the stream or buffer writer. `ConvertToString` returns no partial string. See [Errors](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md#errors).

## License

[MIT](https://github.com/MagnusS0/XLSight/blob/master/LICENSE). Third-party license notices ship in
the package as `THIRD-PARTY-NOTICES.txt`.
