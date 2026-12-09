# Reading Word documents with DocSight

DocSight converts a `.docx` file to Markdown in one streaming pass. The Markdown output follows
the [DocSight Markdown output contract](docsight-markdown.md). The public API is the static class
`DocxMarkdown`, the options class `DocxMarkdownOptions`, and the result `DocxMarkdownResult`.

> [!NOTE]
> DocSight is in development. The converter writes headings, paragraphs, hard breaks, emphasis and
> escaping, links and bookmark anchors (only for bookmarks that an earlier link names), field results, check boxes, lists (bullets, numbers, and roman,
> alphabetic and composite markers), tables (as pipe tables) and the accepted view of tracked changes.
> It writes the content of text boxes in drawings, at the position of the drawing
> ([MD-SPC-01](docsight-markdown.md#md-spc-01)). It writes footnotes and endnotes: a `[^n]` reference in
> the text and a definition after the body ([MD-NOTE-01](docsight-markdown.md#md-note-01) to
> [MD-NOTE-03](docsight-markdown.md#md-note-03)). It drops hidden text. It marks the placeholder text of content
> controls ([MD-SPC-02](docsight-markdown.md#md-spc-02)). It writes images ([MD-LNK-05](docsight-markdown.md#md-lnk-05)) and the line for an embedded
> object ([MD-SPC-10](docsight-markdown.md#md-spc-10)). It writes equations as LaTeX: inline between single dollar signs and
> as a `$$` block for display equations ([MD-MTH-01](docsight-markdown.md#md-mth-01) to [MD-MTH-06](docsight-markdown.md#md-mth-06)). It writes the points of a SmartArt diagram as a bullet list
> ([MD-SPC-09](docsight-markdown.md#md-spc-09)), reading the data part of the package within a budget
> ([MD-LIM-08](docsight-markdown.md#md-lim-08)). It writes the title and table of a chart ([MD-SPC-08](docsight-markdown.md#md-spc-08)) from the same kind of part. A text box nested
> deeper than eight levels is a `LimitExceeded` error. A document with more than 16,384 notes that show
> something keeps the first 16,384 and drops the rest with their references ([MD-LIM-04](docsight-markdown.md#md-lim-04)).
> A note that holds only an image with no alt text is dropped ([MD-NOTE-02](docsight-markdown.md#md-note-02)). A limit error in a footnotes or endnotes part comes
> after the body: the output before the error is valid Markdown and holds the body and the definitions that
> were written.
>
> A paragraph in a quote style is written as a block quote ([MD-BLK-11](docsight-markdown.md#md-blk-11)).
> A paragraph in a code style is written as a fenced code block that keeps the line breaks and the
> indentation, with a TAB for each tab ([MD-BLK-12](docsight-markdown.md#md-blk-12)). A code block larger than
> the paragraph buffer is streamed and may be written as several fenced blocks.

## Images and alt text

DocSight never opens a picture. It writes the alt text of an image (the `descr` of the drawing) as plain text
at the position of the image, with one space between the alt text and a letter or digit next to it. An image
that links to a web address or a relative path (`a:blip r:link`) is written as `![alt](url)`. A target with the
scheme `file`, `javascript`, `vbscript` or `data` is not written: the image is its alt text. The text of a
link whose target has one of the last three schemes stays as text. Alt text is document content that Word does
not show on the page, so it can hold anything that the author typed, such as a file name, a path with a user
directory, or text for a reader that the page hides. Treat it like any other text of the document. See
[MD-LNK-05](docsight-markdown.md#md-lnk-05).

## Internal links and anchors

DocSight reads a document once. It writes an anchor (`<a id="name"></a>`) at a bookmark only when an internal
link to that name has already shown text. A link that comes before its bookmark keeps its link and the bookmark
gets its anchor. A link that comes after its bookmark is plain text, and the bookmark has no anchor. A link to a
bookmark that does not exist stays a link. See [MD-LNK-04](docsight-markdown.md#md-lnk-04).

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
DocxMarkdownResult result = await DocxMarkdown.ConvertAsync("report.docx", output, cancellationToken: cancellationToken);
```

## Overloads

| Method | Input | Output |
|--------|-------|--------|
| `Convert(string path, IBufferWriter<byte> output, options)` | file | buffer writer |
| `Convert(Stream input, IBufferWriter<byte> output, options)` | seekable stream | buffer writer |
| `Convert(string path, Stream output, options)` | file | stream |
| `Convert(Stream input, Stream output, options)` | seekable stream | stream |
| `ConvertToString(string path, options)` | file | `string` |
| `ConvertToString(Stream input, options)` | seekable stream | `string` |
| `ConvertAsync(string path, Stream output, options, cancellationToken)` | file | stream |
| `ConvertAsync(Stream input, Stream output, options, cancellationToken)` | any stream | stream |

- Every method leaves the streams you pass open. It does not flush the output stream.
- A zip archive is read from its end, so the synchronous methods need a seekable input stream and throw
  `InvalidOperationException` for any other stream. `ConvertAsync` copies a stream that is not seekable
  into memory first, which costs memory in proportion to the file. The copy stops at 64 MiB: a larger
  stream fails with `LimitExceeded`. Pass a file path or a seekable stream for a larger file. DocSight
  applies the copy limit only to a stream that cannot seek.
- Reading the input is synchronous in every method. `ConvertAsync` is asynchronous when it opens the
  package and when it writes the output.
- The methods share no state and are safe to call from several threads.

## Options

`DocxMarkdownOptions` has one setting. `DocxMarkdownOptions.Default` is a shared instance that has the default values.

| Property | Default | Meaning |
|----------|---------|---------|
| `MaxOutputBytes` | `null` (no limit) | The most bytes of Markdown, including the truncation notice. A value must not be negative. |

When the output reaches the limit, DocSight stops after the last complete unit that fits. A unit is
a whole heading, a whole paragraph, one list item without its nested items, or a whole table that fits
the table buffer. A very long paragraph or a very large table can also stop between two of its pieces or
rows. [MD-DOC-06](docsight-markdown.md#md-doc-06) lists every unit. DocSight then writes a blank line and
this notice as the final block, so the output stays valid Markdown and never exceeds the limit:

```markdown
> **[DocSight: output truncated at 1048576 bytes]**
```

If the notice does not fit either, the output is empty. A document that fits the limit is never truncated,
even when it fits by less than the length of the notice. DocSight writes the definitions of footnotes and
endnotes after the body, so a cut in the body leaves out all definitions ([MD-NOTE-03](docsight-markdown.md#md-note-03)).

Set `MaxOutputBytes` when you convert input that you do not trust. A small file can expand to a very large
Markdown output, and without a limit the converter writes all of it.

## Result

`DocxMarkdownResult` is a sealed class that reports the totals of a conversion. `ConvertAsync` returns it in a `Task<DocxMarkdownResult>`.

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
- `LimitExceeded`: the file exceeds a reading limit. The limits are the nesting depth, the size of a part,
  the inflate ratio of a part, the number of zip entries (4096) and the size of the zip directory (1 MiB),
  the size of the numbering definitions, and, for `ConvertAsync` with a stream that cannot seek, the size of the
  input (64 MiB). A Word document has fewer than 200 zip entries.
- `InternalError`: DocSight failed because of a defect in DocSight, not because of the document. The
  `InnerException` holds the original exception. Report it with the document that caused it.

A damaged styles, numbering or relationships part does not stop the conversion: the converter reads the document
without it. This includes a styles or numbering part with an unsupported XML encoding. Damaged markup in the document part is repaired where possible.

A conversion throws `DocSightException` for every failure that comes from the document. This includes a failure
in DocSight itself: the converter wraps any unexpected exception in a `DocSightException` with the kind
`InternalError` and keeps the original as the inner exception. A host that catches `DocSightException` therefore
never sees an untyped exception from a hostile file. These exceptions keep their own type and are not wrapped:
argument errors, `OperationCanceledException`, I/O errors on your own stream or file, and any exception that your
own `IBufferWriter<byte>` throws.

When an error happens after the converter has started to write, the output it wrote before the error is
valid Markdown that ends at a block boundary, and the exception still reaches the caller. Every overload keeps
that output: the overloads that write to a stream write the completed units to the stream before they rethrow.
Output that the converter has not yet completed is not written.

## See also

- [DocSight Markdown output contract](docsight-markdown.md)
- [DocSight package README](../src/DocSight/README.md)
