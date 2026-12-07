# DocSight

Streaming Word (.docx) to Markdown converter for .NET 10.

DocSight is under development. It writes headings, paragraphs, hard breaks, emphasis and escaping,
links with bookmark anchors, fields, check boxes, tables (as GFM pipe tables) and the accepted view of
tracked changes, lists (bullets, numbers, and roman, alphabetic and composite markers), and it drops hidden text and content-control placeholders. It does not yet write
footnotes, images, text boxes, charts or math. The planned output format is described in `docs/docsight-markdown.md` in the repository,
and the API in `docs/docsight-reading.md`.

## Usage

```csharp
using DocSight;

// The whole output as a string.
string markdown = DocxMarkdown.ConvertToString("report.docx");

// Stream to stream: memory use does not grow with the document.
using FileStream input = File.OpenRead("report.docx");
using FileStream output = File.Create("report.md");
DocxMarkdownResult result = DocxMarkdown.Convert(input, output, new DocxMarkdownOptions { MaxOutputBytes = 1_000_000 });

if (result.IsTruncated)
{
    Console.WriteLine($"Stopped after {result.BlockCount} blocks.");
}
```

`DocxMarkdown` also writes to an `IBufferWriter<byte>` and has asynchronous overloads that write to a
stream (`ConvertAsync`). The synchronous overloads need a seekable input stream. `MaxOutputBytes` cuts the
output at a block boundary and ends it with a truncation notice.

## Errors

DocSight reports a document it cannot read with `DocSightException`. Its `Kind` property tells the causes apart:

| `DocSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable Word package: not a zip archive, no main document part, a root element that is not a Word `document`, a damaged part, or a part with an encoding other than UTF-8 or UTF-16. |
| `Encrypted` | The file is encrypted or password-protected. DocSight cannot decrypt it. |
| `LimitExceeded` | A part is larger than the part-size limit (128 MiB for the main part, 32 MiB for others), it inflates by more than 512 times its compressed size, its elements nest deeper than 256 levels, or more than 64 fields are open at once. |

Argument errors and I/O errors on your own stream or file use the usual .NET exceptions.
