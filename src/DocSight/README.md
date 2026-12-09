# DocSight

Streaming Word (.docx) to Markdown converter for .NET 10.

DocSight is under development. It writes headings, paragraphs, hard breaks, emphasis and escaping,
links with bookmark anchors (DocSight reads once, so a bookmark gets an anchor only when a link that comes before it names it, and a link that comes after its bookmark is plain text, MD-LNK-04), fields, check boxes, tables (as GFM pipe tables) and the accepted view of
tracked changes, lists (bullets, numbers, and roman, alphabetic and composite markers), the content of text boxes (MD-SPC-01)
and footnotes and endnotes (`[^n]` references and definitions after the body, MD-NOTE-01 to MD-NOTE-03), and it drops hidden text. It keeps the entries and page numbers of a table of contents as internal links (MD-SPC-07), and the text of content-control placeholders between `<!-- placeholder -->` and `<!-- /placeholder -->` comments (MD-SPC-02). It writes the alt text of images, linked images as `![alt](url)` and the line for an embedded object
(MD-LNK-05, MD-SPC-10); it never opens a picture. It writes equations as LaTeX between dollar signs, inline as `$x$` and display as a `$$` block (MD-MTH-01 to MD-MTH-06). It writes the points of a SmartArt diagram as a bullet list (MD-SPC-09, MD-LIM-08) and the title and table of a chart (MD-SPC-08). It writes block quotes (MD-BLK-11) and code blocks (MD-BLK-12, always fenced, with a streaming fence for large blocks).
The output format is described in `docs/docsight-markdown.md` in the repository, and the API in `docs/docsight-reading.md`.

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
stream (`ConvertAsync`, which returns a `Task<DocxMarkdownResult>`). The synchronous overloads need a seekable input stream. `ConvertAsync` copies a stream that
cannot seek into memory, up to 64 MiB. `MaxOutputBytes` cuts the output at a unit boundary (a heading, a paragraph, a list item
or a table, or a piece of a very long one) and ends it with a truncation notice. When a conversion fails after it wrote
output, every overload keeps the output that it completed before the error.

## Errors

DocSight reports a document it cannot read with `DocSightException`. Its `Kind` property tells the causes apart:

| `DocSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable Word package: not a zip archive, no main document part, a root element that is not a Word `document`, a damaged part, or a part with an encoding other than UTF-8 or UTF-16. |
| `Encrypted` | The file is encrypted or password-protected. DocSight cannot decrypt it. |
| `LimitExceeded` | A part is larger than the part-size limit (128 MiB for the main part, 32 MiB for others), it inflates by more than 512 times its compressed size, its elements nest deeper than 256 levels, more than 64 fields are open at once, the package has more than 4096 zip entries or a zip directory larger than 1 MiB, the numbering part passes a size limit, or `ConvertAsync` gets a stream that cannot seek and is larger than 64 MiB. |
| `InternalError` | A defect in DocSight raised an unexpected exception. The `InnerException` holds the original. |

DocSight wraps every unexpected exception of a conversion in a `DocSightException`, so a host that catches that type never sees an
untyped failure from a document. Argument errors, `OperationCanceledException`, I/O errors on your own stream or file, and exceptions
that your own `IBufferWriter<byte>` throws keep their usual .NET types.
