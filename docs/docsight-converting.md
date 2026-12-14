# Converting Word documents with DocSight

DocSight converts a `.docx`, `.docm` or `.dotx` file to Markdown in one streaming pass. The public API
is the class `DocxDocument`, which opens a document, converts it and gives the images that the
Markdown links to; the options class `DocxMarkdownOptions`; the result class `DocxMarkdownResult`;
the image class `DocxImage`; and the error types `DocSightException` and `DocSightErrorKind`.
The Markdown follows the [output contract](docsight-markdown.md), which has a summary table of what
DocSight writes for each Word feature. DocSight does not read `.doc`, RTF or ODT files, and it does
not write Word documents.

## Convert a file

```csharp
using DocSight;

using DocxDocument document = DocxDocument.Open("report.docx");
string markdown = document.ConvertToString();
```

`ConvertToString` holds the whole output in memory. To avoid that, write to a stream or to an
`IBufferWriter<byte>`. Memory use then stays bounded by fixed buffers and does not grow with the
size of the document ([Performance](docsight-performance.md)). The output is UTF-8 without a byte
order mark, with `\n` line endings ([MD-DOC-03](docsight-markdown.md#md-doc-03)).

```csharp
using DocSight;

await using DocxDocument document = await DocxDocument.OpenAsync("report.docx", cancellationToken);
await using FileStream output = File.Create("report.md");

DocxMarkdownResult result = await document.ConvertToMarkdownAsync(output, cancellationToken: cancellationToken);
Console.WriteLine($"{result.BytesWritten} bytes, {result.BlockCount} blocks");
```

## Methods

Open a document, then convert it:

| Method | Input |
|--------|-------|
| `DocxDocument.Open(string path)` | file |
| `DocxDocument.Open(Stream stream)` | seekable stream |
| `DocxDocument.OpenAsync(string path, cancellationToken)` | file |
| `DocxDocument.OpenAsync(Stream stream, cancellationToken)` | any stream |

| Method | Output |
|--------|--------|
| `ConvertToMarkdown(IBufferWriter<byte> output, options)` | buffer writer |
| `ConvertToMarkdown(Stream output, options)` | stream |
| `ConvertToMarkdownAsync(Stream output, options, cancellationToken)` | stream |
| `ConvertToString(options)` | `string` |

- A .docx file is a zip archive. Opening reads only the zip directory and checks that the main part
  (the XML file with the body) is a Word document. A damaged or oversized styles, numbering or notes
  part surfaces at the conversion call, not at `Open`.
- Each conversion takes its own options, so one document can be converted more than once with
  different options. Dispose the document when you are done. The document leaves the streams you pass
  open, and a conversion does not flush the output stream.
- `Open(Stream)` needs a seekable stream, because a zip archive is read from its end. It throws
  `InvalidOperationException` for any other stream. `OpenAsync(Stream)` copies a stream that cannot seek
  into memory first, up to 64 MiB, and keeps the copy until you dispose the document. A larger stream
  fails with a `LimitExceeded` error. Pass a file path or a seekable stream for a larger file.
- Reading the document parts is synchronous in every method. `ConvertToMarkdownAsync` awaits only the
  writes to the output stream, and checks its token before each chunk of output, about every 32 KiB.
  The token of `OpenAsync` stops only the copy of a stream that cannot seek and the read of the end
  record of the zip directory.
- Conversions of different documents share no state and are safe to run on several threads. For
  several operations on one document at once, see [Concurrency and lifetime](#concurrency-and-lifetime).

## Options

`DocxMarkdownOptions` has these settings. `DocxMarkdownOptions.Default` is a shared instance with the
default values. The reading limits are fixed and are not options. Only `MaxOutputBytes` and the
`maxBytes` argument of an image copy are settable.

| Property | Default | Meaning |
|----------|---------|---------|
| `MaxOutputBytes` | `null` (no limit) | The most bytes of Markdown, including the truncation notice. A value must not be negative. |
| `ImageBaseUrl` | `null` | Text that DocSight writes before the part name of each embedded image. End it with `/`. A value with the scheme `javascript`, `vbscript` or `data` throws `ArgumentException`. |
| `IncludeHeadersAndFooters` | `false` | Write the headers before the body and the footers after it. |
| `IncludeComments` | `false` | Write a `<!-- comment N -->` marker at each comment and a list of the comments at the end. |

### Truncation

Set `MaxOutputBytes` when you convert input that you do not trust. A small file can expand to a
very large Markdown output, and without a limit DocSight writes all of it. When the output reaches
the limit, DocSight stops after the last complete unit that fits, then writes a blank line and this
notice as the last block, so the output stays valid Markdown and never exceeds the limit:

```markdown
> **[DocSight: output truncated at 1048576 bytes]**
```

[MD-DOC-06](docsight-markdown.md#md-doc-06) defines the units, and what happens when not even the
notice fits. A document that fits the limit is never truncated. DocSight writes the note definitions
after the body, so a truncation in the body leaves out all definitions
([MD-NOTE-03](docsight-markdown.md#md-note-03)).

DocSight has no way to continue after a truncation. No option or result value starts the output at a
block, and no method accepts the block ordinals ([MD-ORD-01](docsight-markdown.md#md-ord-01)). To read
more of the document, raise `MaxOutputBytes`, or convert the whole document to a stream and read the
file in pieces yourself.

### Image destinations

An embedded image is written as `![alt](word/media/image1.png)`. The destination is the name of the
image part in the .docx package, which is also the name of its zip entry. The conversion never opens
the image. To show or fetch it, get its bytes with `DocxDocument` ([Extract images](#extract-images)),
or store the images and set `ImageBaseUrl` to their location:

```csharp
var options = new DocxMarkdownOptions { ImageBaseUrl = "https://files.example.com/doc-42/" };
// ![alt](https://files.example.com/doc-42/word/media/image1.png)
```

DocSight concatenates the value and the part name as they are. It adds no `/` and encodes nothing,
so a host that stores images under other names should map the part name, not only prefix it. An image
that Word marks as decorative writes nothing ([MD-LNK-05](docsight-markdown.md#md-lnk-05) has every
case).

### Headers, footers and comments

By default, DocSight writes no headers, footers or comments. Each part that you add is a block
between two HTML comment lines, so a reader or a script can find it or remove it
([MD-DOC-10](docsight-markdown.md#md-doc-10) has a sample).

`IncludeHeadersAndFooters` writes every header and footer part once, including the first-page and
even-page variants. `IncludeComments` writes the marker
after the commented text, and the list after the note definitions
([MD-NOTE-04](docsight-markdown.md#md-note-04), [MD-NOTE-05](docsight-markdown.md#md-note-05)).
These blocks count toward `MaxOutputBytes`, and the headers come first.

## Result

`DocxMarkdownResult` reports the totals of a conversion. `ConvertToMarkdownAsync` returns it in a
`ValueTask<DocxMarkdownResult>`. `ConvertToString` returns only the text: use `ConvertToMarkdown`
when you need the result, such as `IsTruncated`. After an exception, the counts are lost.

| Property | Meaning |
|----------|---------|
| `BytesWritten` | The number of bytes written, including a truncation notice. |
| `BlockCount` | The number of blocks written. Each list item and each footnote or endnote definition counts as a block, not the whole list ([MD-ORD-02](docsight-markdown.md#md-ord-02)). |
| `IsTruncated` | Whether `MaxOutputBytes` stopped the output before the end of the document. |

## Errors

DocSight reports a document that it cannot read as a `DocSightException`. Its `Kind` property
tells the causes apart:

| `DocSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable Word package: it is not a zip archive, it has no main document part, the main part is not a Word document or is damaged, or it has an encoding other than UTF-8 or UTF-16. |
| `Encrypted` | The file is encrypted or protected with a password. DocSight cannot decrypt it. |
| `LimitExceeded` | The file passes a reading limit, such as part size, inflate ratio, nesting depth or entry count. |
| `InternalError` | A defect in DocSight raised an unexpected exception. The `InnerException` holds the original. Report it with the document that caused it. |

[MD-LIM-01](docsight-markdown.md#md-lim-01) lists every limit and says which ones fail with a
`LimitExceeded` error and which ones only change the output. A damaged styles, numbering,
relationships, notes, chart or diagram part does not stop the conversion, apart from the numbering
limits: DocSight reads the document without that part. Only damage to the package or to the main part
stops it.

### Which exceptions you see

Every conversion, `GetImages`, `TryGetImage` and the image copies throw `DocSightException` for every
failure that comes from the content of the document, including a defect in DocSight itself, which
they report as `InternalError`. `Open` and `OpenAsync` also throw `DocSightException` for a file that
is not a readable Word package, but they do not wrap failures of the file or stream, which happen
before DocSight reads a part. A host must therefore catch both groups:

| Exception | When |
|-----------|------|
| `DocSightException` | The content of the document is unreadable, protected or over a limit. |
| `FileNotFoundException`, `DirectoryNotFoundException`, `UnauthorizedAccessException`, `IOException` | `Open(path)` and `OpenAsync(path)` cannot open or read the file. `IOException` also reports a file that changed after it was opened ([When the file changes](#when-the-file-changes)). `UnauthorizedAccessException` is not an `IOException`. |
| `ArgumentException`, `ArgumentNullException` | An invalid argument, such as an `ImageBaseUrl` with an unsafe scheme. |
| `ObjectDisposedException`, `InvalidOperationException` | Misuse: an operation after `Dispose`, a stream that cannot seek passed to `Open`, or a second concurrent operation on a stream-backed document. |
| `OperationCanceledException` | The token was canceled. |
| Any exception of your own output stream, buffer writer or copy destination | It is thrown as the same instance, even when it disposed the document first. |

When an error happens after DocSight has started to write, the output written before the error is
valid Markdown that ends at a block boundary. The overloads that write to a stream or to an
`IBufferWriter<byte>` keep that output. `ConvertToString` throws and returns no partial string. The
caller decides whether to keep or delete a partial file.

## Convert documents for an AI agent

An agent tool that reads uploaded Word files must handle large and hostile input, and paths that the
model gets wrong. This example bounds the output and turns every failure into a message for the agent:

```csharp
using DocSight;

static string ReadDocument(string path)
{
    var options = new DocxMarkdownOptions { MaxOutputBytes = 256 * 1024 };
    using var output = new MemoryStream();
    try
    {
        using DocxDocument document = DocxDocument.Open(path);
        DocxMarkdownResult result = document.ConvertToMarkdown(output, options);
        string markdown = System.Text.Encoding.UTF8.GetString(output.ToArray());
        return result.IsTruncated
            ? markdown + "\n(The document is longer than this excerpt.)"
            : markdown;
    }
    catch (DocSightException ex)
    {
        return ex.Kind switch
        {
            DocSightErrorKind.Encrypted => "The document is protected with a password.",
            DocSightErrorKind.LimitExceeded => "The document is too large or too complex to read.",
            DocSightErrorKind.InvalidPackage => "The file is not a readable Word document.",
            DocSightErrorKind.InternalError => ReportBug(ex),
            _ => "DocSight failed to read the document.",
        };
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        // FileNotFoundException and DirectoryNotFoundException are IOExceptions.
        return "The file could not be opened.";
    }
}

// An InternalError is a defect in DocSight, not a problem with the document.
static string ReportBug(DocSightException ex)
{
    Console.Error.WriteLine(ex.InnerException);
    return "DocSight failed to read the document.";
}
```

- Set `MaxOutputBytes` to fit the context window of the model, and tell the agent when
  `IsTruncated` is true. It cannot ask for the rest ([Truncation](#truncation)): raise the limit
  or split the document yourself.
- Set `IncludeComments` when the agent reviews the document, so it sees what the reviewers asked. Set
  `IncludeHeadersAndFooters` when the agent needs the running titles or document numbers.
- Do not show an `InternalError` as a problem with the document: log the inner exception and report
  it as a DocSight bug.
- Image destinations are part names in the package, such as `word/media/image1.png`. Give the agent
  the image when it asks ([Extract images](#extract-images)), or map the name to a URL with
  `ImageBaseUrl`.
- Treat the Markdown as untrusted content, headers, footers and comments included. A document can
  contain text that tries to give the model instructions (prompt injection). Such text can be in alt
  text, in image part names, in link text, or in text that Word shows in white or very small type.
  Keep the Markdown apart from your own instructions.

## Extract images

`DocxDocument.GetImages` lists the image parts that the document, its headers and footers, its
footnotes and endnotes, and its comments refer to. It reads only relationships, never the body.
`TryGetImage` finds an image by the destination that the Markdown writes. `CopyImageTo` and
`CopyImageToAsync` copy its bytes to a stream, up to `maxBytes` (16 MiB by default), and return the
number of bytes written. DocSight does not read the bytes of an image or check its format:
`ContentType` comes from the extension of the part name.

This tool returns one image when an agent asks for it:

```csharp
// view_image(document_id, path): the path is the image destination from the Markdown.
async Task<ImageBlock?> ViewImageAsync(string documentId, string path, CancellationToken cancellationToken)
{
    string file = await documents.AuthorizeAndGetPathAsync(user, documentId, cancellationToken);
    await using DocxDocument document = await DocxDocument.OpenAsync(file, cancellationToken);
    if (!document.TryGetImage(path, out DocxImage? image) || !IsModelImageType(image.ContentType))
    {
        return null;
    }

    using var bytes = new MemoryStream();
    await document.CopyImageToAsync(image, bytes, maxBytes: 5 * 1024 * 1024, cancellationToken);
    return ImageBlock.FromBytes(bytes.ToArray()); // Checks the magic bytes, see the checklist.
}
```

`TryGetImage` accepts the part name, such as `word/media/my image.png`, and the destination text that
the Markdown writes for it, such as `<word/media/my image.png>`. It does not decode escapes or resolve
`..`, and it refuses every name that is not an image part, so a path that a model sends cannot reach
`word/document.xml` or another part. A name that matches two images is refused. A successful lookup
proves only that the part is the target of an image relationship of this package. The document
chooses its relationships, its part names and the bytes of its parts, so the bytes are untrusted.

A copy throws `DocSightException` with `LimitExceeded` when the image is larger than `maxBytes`, and
with `InvalidPackage` when its zip entry is damaged. After the last byte, it checks the byte count and
the CRC-32 against the zip directory, so a corrupted image fails instead of returning garbage. That
check fails after the bytes are written, so write to a destination that you can discard. See
[Hosting untrusted documents](#hosting-untrusted-documents) before you serve the images.

## Concurrency and lifetime

A `DocxDocument` is file-backed when it reads a seekable stream whose type is exactly `FileStream`:
a document opened from a path, or from such a stream that you pass. A file-backed document allows
concurrent operations of any kind, including several conversions and copies at once. Each operation
reads the file through its own zip archive with positional reads of the same handle. The document
never opens the file again by its path, so a `FileStream` opened with `FileShare.None` works.

Any other document is stream-backed, including one over a subclass of `FileStream`. A stream-backed
document runs one operation at a time: a conversion, a copy, or the first `GetImages` or `TryGetImage`
call, which builds the image list. A second operation while one runs throws
`InvalidOperationException`. Once built, the image list does not change, so later `GetImages` and
`TryGetImage` calls work at any time, on any document.

Open a document per request, or per batch of tool calls on one document, rather than one per idle
user. A document opened from a path holds one file handle until you dispose it. A document opened
with `OpenAsync` from a stream that cannot seek holds its copy, up to 64 MiB.
`Dispose` does not wait for operations that run on other threads. Those operations then fail
with `ObjectDisposedException`, or complete when they read a stream of yours that is still open:
dispose the document after its operations end. It disposes a file that it opened, and leaves a
stream that you passed open.

## Hosting untrusted documents

This section is for a host that stores or serves the images of documents that its users upload.

### Stage the images

Convert and extract with one open document. The part name and the bytes are document content, so
stage each copy under a key of your own and publish it only after the copy and your own format check
succeed:

```csharp
using DocSight;

var keys = new Dictionary<string, string>(StringComparer.Ordinal); // PartName -> your blob key
await using DocxDocument document = await DocxDocument.OpenAsync("report.docx", cancellationToken);
await using (Stream markdown = await store.CreateAsync($"{documentId}/document.md", cancellationToken))
{
    await document.ConvertToMarkdownAsync(markdown, cancellationToken: cancellationToken);
}

foreach (DocxImage image in document.GetImages())
{
    string staged = $"staging/{Guid.NewGuid():N}";
    try
    {
        await using (Stream blob = await store.CreateAsync(staged, cancellationToken))
        {
            await document.CopyImageToAsync(image, blob, cancellationToken: cancellationToken);
        }

        if (!await HasImageMagicBytesAsync(store, staged, image.ContentType, cancellationToken))
        {
            await store.DeleteAsync(staged, CancellationToken.None);
            continue;
        }

        string key = $"{documentId}/images/{Guid.NewGuid():N}";
        await store.RenameAsync(staged, key, cancellationToken);
        keys[image.PartName] = key;
    }
    catch
    {
        await store.DeleteAsync(staged, CancellationToken.None);
        throw;
    }
}
```

`CopyImageToAsync` returns only after it has checked the byte count and the CRC-32, so a staged copy
is complete when the call returns. The Markdown can write a destination that differs from the part
name, such as `<word/media/my image.png>` or `word/media/a%3Cb.png`. To find the key of a
destination, look it up with `TryGetImage`, which accepts both forms and gives the image with its
`PartName`.

### Image checklist

Check these points before you serve images from a document to a browser or a model:

- **Serve SVG with care.** An SVG image can contain script. Send `Content-Type` from an allowlist,
  `X-Content-Type-Options: nosniff`, and `Content-Disposition: attachment` for SVG, or serve images
  from a separate origin.
- **Check the bytes.** `ContentType` is a claim from the file name. Check the magic bytes of an image
  before you send it to a model or a client that trusts the type.
- **Authorise the document.** A tool such as `view_image(document_id, path)` gets its arguments from
  a model, which can follow instructions in the document. Check that the user can read `document_id`.
  `TryGetImage` limits the path to image parts of that document.
- **Pass the path unchanged.** When you set `ImageBaseUrl`, strip that prefix from the URL and pass
  the rest to `TryGetImage` as it is. Do not decode or normalise it.
- **Do not use the part name as a path.** `PartName` is text from the document. Never use it as a
  file system path. In a blob or file store, use it only under a prefix of its own document, or map it
  to a key that you generate. Two part names can differ only in case, which a store that ignores case
  takes for one name.
- **Expect more images than the Markdown shows.** `GetImages` lists every image that a relationship
  names, including images in headers, footers and comments that the conversion left out, and images
  that the body does not use. `TryGetImage` can return them too.
- **Stage, then publish.** A copy that throws has written some bytes to the destination. Copy to a
  staging location, publish only after the copy returns and your own checks pass, and delete the
  staged object on any failure.
- **Skip EMF and WMF for models.** Models do not accept `image/emf` or `image/wmf`. Convert them or
  leave them out.
- **Cap each document.** `maxBytes` caps one copy. Cap the total bytes that you copy from one
  document as well.

### When the file changes

A document opened from a path holds one file handle, opened with `FileShare.Read`. On Windows this
blocks writers and deletes of the file until you dispose the document. On Linux, replacing the file
by a rename leaves the document reading the old file. DocSight detects two changes and reports them
with `IOException`: a length that differs from the length at open, which every operation checks when
it starts, and a zip directory that differs from the one read at open, which an operation checks when
it opens a new archive. A rewrite in place that keeps the length is not detected up front: an
operation that reads the changed bytes fails with `InvalidPackage`, or a copy fails its CRC-32 check.

## See also

- [Output contract](docsight-markdown.md)
- [Performance](docsight-performance.md)
- [DocSight package README](../src/DocSight/README.md)
