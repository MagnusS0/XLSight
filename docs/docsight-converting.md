# Converting Word documents

This page covers opening documents, converting them to Markdown, options, images, errors and limits.
For the Markdown that DocSight writes, see the [output contract](docsight-markdown.md).

## Open a document

```csharp
using DocSight;

// From a file path
using DocxDocument fromFile = DocxDocument.Open("report.docx");

// From a seekable stream
using DocxDocument fromStream = DocxDocument.Open(seekableStream);

// Async variants. OpenAsync(stream) also accepts non-seekable streams.
await using DocxDocument fromFileAsync = await DocxDocument.OpenAsync("report.docx", cancellationToken);
await using DocxDocument fromNetwork = await DocxDocument.OpenAsync(networkStream, cancellationToken);
```

- Reads `.docx`, `.docm` and `.dotx`. Opening reads only the zip directory. A damaged styles, numbering
  or notes part fails at the conversion call, not at `Open`.
- `Open(stream)` requires a seekable stream. It throws `InvalidOperationException` otherwise.
- `OpenAsync(stream)` copies a non-seekable stream into memory first, up to 64 MiB. A larger stream
  fails with `LimitExceeded`.
- The caller keeps ownership of a stream it passes in. DocSight never closes it.

## Convert to a string, stream or buffer writer

```csharp
using DocxDocument document = DocxDocument.Open("report.docx");

// The whole output in memory
string markdown = document.ConvertToString();

// To a stream: memory use stays bounded by fixed buffers
using FileStream output = File.Create("report.md");
DocxMarkdownResult result = document.ConvertToMarkdown(output);
Console.WriteLine($"{result.BytesWritten} bytes, {result.BlockCount} blocks, truncated: {result.IsTruncated}");

// To an IBufferWriter<byte>
document.ConvertToMarkdown(bufferWriter);

// Async: awaits the writes to the stream
await document.ConvertToMarkdownAsync(output, cancellationToken: cancellationToken);
```

- The output is UTF-8 without a byte order mark, with `\n` line endings.
- Each call takes its own options, so one document can be converted more than once.
- `ConvertToString` returns only the text. Use `ConvertToMarkdown` when you need the result.
- The conversion does not flush the output stream.
- Reading the document is synchronous in every method. The token of `ConvertToMarkdownAsync` is
  checked before each chunk of output, about every 32 KiB.

## Options

```csharp
var options = new DocxMarkdownOptions
{
    MaxOutputBytes = 256 * 1024,
    ImageBaseUrl = "https://files.example.com/doc-42/",
    IncludeHeadersAndFooters = true,
    IncludeComments = true,
};
string markdown = document.ConvertToString(options);
```

| Property | Default | Meaning |
|----------|---------|---------|
| `MaxOutputBytes` | `null` (no limit) | The most bytes of Markdown, including the truncation notice. Must not be negative. |
| `ImageBaseUrl` | `null` | Text written before the part name of each embedded image. End it with `/`. A `javascript`, `vbscript` or `data` scheme throws `ArgumentException`. |
| `IncludeHeadersAndFooters` | `false` | Write the headers before the body and the footers after it. |
| `IncludeComments` | `false` | Write a `<!-- comment N -->` marker at each comment and a list of the comments at the end. |

- `DocxMarkdownOptions.Default` is a shared instance with these defaults.
- `ImageBaseUrl` is concatenated with the part name as it is: `![alt](https://files.example.com/doc-42/word/media/image1.png)`.
- Headers, footers and comments are blocks between two HTML comment lines. They count toward `MaxOutputBytes`.

## Limit the output

```csharp
var options = new DocxMarkdownOptions { MaxOutputBytes = 1_000_000 };
DocxMarkdownResult result = document.ConvertToMarkdown(output, options);

if (result.IsTruncated)
{
    // The output ends with:
    // > **[DocSight: output truncated at 1000000 bytes]**
}
```

- Set `MaxOutputBytes` for input that you do not trust. A small file can expand to very large Markdown.
- DocSight stops after the last complete block that fits, so the output stays valid Markdown and never
  exceeds the limit.
- There is no way to continue after a truncation. Raise `MaxOutputBytes`, or convert to a stream and
  read the file in full.

## Extract images

```csharp
await using DocxDocument document = await DocxDocument.OpenAsync("report.docx", cancellationToken);

// Every image that a relationship names
foreach (DocxImage image in document.GetImages())
{
    Console.WriteLine($"{image.PartName} {image.ContentType}");
}

// Find an image by the destination in the Markdown, then copy at most 5 MiB
if (document.TryGetImage("word/media/image1.png", out DocxImage? found))
{
    await using FileStream file = File.Create("image1.png");
    long written = await document.CopyImageToAsync(found, file, maxBytes: 5 * 1024 * 1024, cancellationToken);
}
```

- The Markdown links an image as `![alt](word/media/image1.png)`. The conversion never opens the image.
- `maxBytes` defaults to 16 MiB. A larger image throws `DocSightException` with `LimitExceeded`.
- `ContentType` comes from the extension of the part name. DocSight does not check the bytes.
- `TryGetImage` accepts the part name and the destination text that the Markdown writes. It refuses
  every name that is not an image part.
- A copy checks the byte count and the CRC-32 after the last byte, so write to a destination that you
  can discard.
- Part names, alt text and image bytes are untrusted. Pass a size limit, check the magic bytes before
  you serve or send an image, and never use a part name as a file system path.

## Errors

```csharp
try
{
    using DocxDocument document = DocxDocument.Open(path);
    return document.ConvertToString(options);
}
catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.Encrypted)
{
    return "The document is protected with a password.";
}
catch (DocSightException ex)
{
    return $"Cannot read the document: {ex.Kind}";
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    return "The file could not be opened.";
}
```

| `DocSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | Not a readable Word package: not a zip archive, no main part, or a damaged main part. |
| `Encrypted` | The file is encrypted or protected with a password. |
| `LimitExceeded` | The file passes a reading limit. |
| `InternalError` | A defect in DocSight. `InnerException` holds the original. |

| Exception | When |
|-----------|------|
| `FileNotFoundException`, `DirectoryNotFoundException`, `UnauthorizedAccessException`, `IOException` | `Open(path)` or `OpenAsync(path)` cannot open or read the file. `IOException` also reports a file that changed after it was opened. |
| `ArgumentException` | An invalid argument, such as an unsafe `ImageBaseUrl`. |
| `ObjectDisposedException`, `InvalidOperationException` | Misuse, such as an operation after `Dispose`. |
| `OperationCanceledException` | The token was canceled. |

- `DocSightException` covers every failure that comes from the content of the document.
- Output written before an error stays in the stream or buffer writer and ends at a block boundary.
  `ConvertToString` throws and returns no partial string.
- An exception from your own stream or writer is thrown as the same instance.

## Limits

| Limit | Value |
|-------|-------|
| Zip entries | 4,096 |
| Zip directory | 1 MiB |
| Main, notes and comments parts | 128 MiB inflated |
| Other parts | 32 MiB inflated |
| Inflate ratio | 512 to 1 above 8 MiB |
| Stream copied by `OpenAsync` | 64 MiB |
| Nested elements | 256 |
| Image copy (`maxBytes`) | 16 MiB by default |

- These are fixed. Only `MaxOutputBytes` and `maxBytes` are settable.
- Exceeding one throws `DocSightException` with `LimitExceeded`. The contract lists all limits, including
  those that only shorten the output ([MD-LIM-01](docsight-markdown.md#md-lim-01)).
- DocSight does not check the CRC-32 of zip entries during conversion, so accidental damage that still
  decompresses can give wrong text without a notice. The size and depth limits apply either way. Image
  copies check the CRC-32.

## Concurrency and lifetime

```csharp
// A document opened from a path allows concurrent operations
using DocxDocument document = DocxDocument.Open("report.docx");
await Task.WhenAll(
    document.ConvertToMarkdownAsync(first),
    document.ConvertToMarkdownAsync(second));
```

- A document opened from a path, or from a stream of exactly the type `FileStream`, allows concurrent
  conversions and image copies.
- Any other stream-backed document runs one operation at a time. A second one throws
  `InvalidOperationException`.
- A document opened from a path holds one file handle until you dispose it. Dispose it after its
  operations end. It leaves streams that you passed open.

## Untrusted documents

- Set `MaxOutputBytes` and catch `DocSightException`.
- Treat the Markdown as untrusted content. A document can hold text that tries to instruct a model,
  in body text, alt text, link text, headers, footers and comments.
- Copy images to a staging location. Publish them only after the copy returns and your own format check
  passes. Serve SVG with `Content-Disposition: attachment` or from a separate origin.
- Authorise the document before you call `TryGetImage` with a path that a model sends.
- `GetImages` can list images that the Markdown does not show, such as those in headers and comments.
