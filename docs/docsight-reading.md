# Reading Word documents with DocSight

DocSight converts a `.docx` file to Markdown in one streaming pass. The Markdown output follows
the [DocSight Markdown output contract](docsight-markdown.md). The public API is the static class
`DocxMarkdown`, the options class `DocxMarkdownOptions`, and the result `DocxMarkdownResult`.

> [!NOTE]
> DocSight is in development. The converter writes headings, paragraphs, hard breaks, emphasis and
> escaping, links and bookmark anchors, field results, check boxes, tables (as pipe tables) and the
> accepted view of tracked changes. It drops hidden text and the placeholder text of content
> controls. It does not yet write lists, footnotes, images, text boxes, charts or math. A list item
> in a table cell starts with a bullet, a list item outside a table is a plain paragraph, and
> drawings and note references give nothing. The contract page lists what the finished converter
> writes.

## Convert a file

```csharp
using DocSight;

string markdown = DocxMarkdown.ConvertToString("report.docx");
```

`ConvertToString` holds the whole output in memory. To avoid that, write to a stream or to an
`IBufferWriter<byte>`. The converter then holds one paragraph at a time, so memory use does not
grow with the size of the document.

```csharp
using FileStream input = File.OpenRead("report.docx");
using FileStream output = File.Create("report.md");

DocxMarkdownResult result = DocxMarkdown.Convert(input, output);
Console.WriteLine($"{result.BytesWritten} bytes, {result.BlockCount} blocks");
```

The asynchronous overloads await the writes to the output stream:

```csharp
DocxMarkdownResult result = await DocxMarkdown.ConvertAsync("report.docx", output, cancellationToken: ct);
```

## Overloads

| Method | Input | Output |
|--------|-------|--------|
| `Convert(string path, IBufferWriter<byte> output, options)` | file | buffer writer |
| `Convert(Stream input, IBufferWriter<byte> output, options)` | seekable stream | buffer writer |
| `Convert(Stream input, Stream output, options)` | seekable stream | stream |
| `ConvertToString(string path, options)` | file | `string` |
| `ConvertToString(Stream input, options)` | seekable stream | `string` |
| `ConvertAsync(string path, Stream output, options, ct)` | file | stream |
| `ConvertAsync(Stream input, Stream output, options, ct)` | any stream | stream |

- Every method leaves the streams you pass open. It does not flush the output stream.
- A zip archive is read from its end, so the synchronous methods need a seekable input stream and throw
  `InvalidOperationException` for any other stream. `ConvertAsync` copies a stream that is not seekable
  into memory first, which costs memory in proportion to the file.
- Reading the input is synchronous in every method. `ConvertAsync` is asynchronous when it opens the
  package and when it writes the output.
- The methods share no state and are safe to call from several threads.

## Options

`DocxMarkdownOptions` has one setting.

| Property | Default | Meaning |
|----------|---------|---------|
| `MaxOutputBytes` | no limit | The most bytes of Markdown, including the truncation notice. |

When the output reaches the limit, DocSight stops after the last complete block that fits. A block
is a heading or a paragraph. A very long paragraph can also stop between two of its pieces, which
([MD-DOC-06](docsight-markdown.md#md-doc-06)) describes. DocSight then writes a blank line and this notice
as the final block, so the output stays valid Markdown and never exceeds the limit:

```markdown
> **[DocSight: output truncated at 1048576 bytes]**
```

If the notice does not fit either, the output is empty. A document that fits the limit is never truncated,
even when it fits by less than the length of the notice.

Set `MaxOutputBytes` when you convert input that you do not trust. A small file can expand to a very large
Markdown output, and without a limit the converter writes all of it.

## Result

`DocxMarkdownResult` reports the totals of a conversion.

| Property | Meaning |
|----------|---------|
| `BytesWritten` | The number of bytes written, including a truncation notice. |
| `BlockCount` | The number of blocks written. The blocks have the ordinals 0 to `BlockCount - 1` ([MD-ORD-01](docsight-markdown.md#md-ord-01)). |
| `IsTruncated` | Whether the output reached `MaxOutputBytes`. |

## Errors

DocSight reports these conditions as `DocSightException`. Its `Kind` property tells them apart:

- `Encrypted`: the file is encrypted.
- `InvalidPackage`: the file is not a valid `.docx` package, it has no main document part, or the main document
  part uses an XML encoding other than UTF-8 or UTF-16.
- `LimitExceeded`: the file exceeds a reading limit, such as nesting depth, part size, inflate ratio, or the size of the numbering definitions.

A damaged styles, numbering or relationships part does not stop the conversion: the converter reads the document
without it. This includes a styles or numbering part with an unsupported XML encoding. Damaged markup in the document part is repaired where possible.

When an error happens after the converter has started to write, the output it wrote before the error is
valid Markdown that ends at a block boundary, and the exception still reaches the caller. Argument errors,
and I/O errors on your own stream or file, use the usual .NET exceptions.

## See also

- [DocSight Markdown output contract](docsight-markdown.md)
- [DocSight package README](../src/DocSight/README.md)
