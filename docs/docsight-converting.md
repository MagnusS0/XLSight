# Converting Word documents with DocSight

DocSight converts a `.docx`, `.docm` or `.dotx` file to Markdown in one streaming pass. The public API
is the static class `DocxMarkdown`, the options class `DocxMarkdownOptions`, the result class
`DocxMarkdownResult`, and the error types `DocSightException` and `DocSightErrorKind`. The class
`DocxDocument` lists and copies the images that the Markdown links to ([Extract images](#extract-images)).
The Markdown follows the [output contract](docsight-markdown.md), which has a summary table of what
DocSight writes for each Word feature.

## Convert a file

```csharp
using DocSight;

string markdown = DocxMarkdown.ConvertToString("report.docx");
```

`ConvertToString` holds the whole output in memory. To avoid that, write to a stream or to an
`IBufferWriter<byte>`. Memory use then stays bounded by fixed buffers and does not grow with the
size of the document ([Performance](docsight-performance.md)). The output is UTF-8 without a byte
order mark, with `\n` line endings ([MD-DOC-03](docsight-markdown.md#md-doc-03)).

```csharp
using DocSight;

using FileStream input = File.OpenRead("report.docx");
using FileStream output = File.Create("report.md");

DocxMarkdownResult result = DocxMarkdown.Convert(input, output);
Console.WriteLine($"{result.BytesWritten} bytes, {result.BlockCount} blocks");
```

The asynchronous overloads await the writes to the output stream:

```csharp
using DocSight;

using FileStream output = File.Create("report.md");

DocxMarkdownResult result = await DocxMarkdown.ConvertAsync("report.docx", output);
Console.WriteLine($"{result.BytesWritten} bytes, {result.BlockCount} blocks");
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
- A zip archive is read from its end, so the synchronous methods need a seekable input stream. They
  throw `InvalidOperationException` for any other stream.
- `ConvertAsync` copies an input stream that cannot seek into memory first. The copy costs memory in
  proportion to the file and stops at 64 MiB: a larger stream fails with a `LimitExceeded` error. Pass
  a file path or a seekable stream for a larger file.
- Reading the document parts is synchronous in every method. `ConvertAsync` is asynchronous when it
  copies an input stream that cannot seek, when it reads the zip directory, and when it writes the
  output.
- The cancellation token of `ConvertAsync` stops the copy of an input stream that cannot seek, the
  read of the zip directory, and the writes to the output. During the conversion, DocSight also
  checks it before each chunk of output, about every 32 KiB of output. It does not interrupt the read of a part
  between two checks, and it is not checked while DocSight reads the styles, numbering and notes parts
  before the body.
- The methods share no state and are safe to call from several threads.

## Options

`DocxMarkdownOptions` has these settings. `DocxMarkdownOptions.Default` is a shared instance with the
default values.

| Property | Default | Meaning |
|----------|---------|---------|
| `MaxOutputBytes` | `null` (no limit) | The most bytes of Markdown, including the truncation notice. A value must not be negative. |
| `ImageBaseUrl` | `null` | Text that DocSight writes before the part name of each embedded image. End it with `/`. A value with the scheme `javascript`, `vbscript` or `data` throws `ArgumentException`. |
| `IncludeHeadersAndFooters` | `false` | Write the headers before the body and the footers after it. |
| `IncludeComments` | `false` | Write a `<!-- comment N -->` marker at each comment and a list of the comments at the end. |

Set `MaxOutputBytes` when you convert input that you do not trust. A small file can expand to a
very large Markdown output, and without a limit DocSight writes all of it.

When the output reaches the limit, DocSight truncates it: it stops after the last complete unit that
fits. A unit is a whole heading, a whole paragraph, one list item without its nested items, or a
whole table that fits the table buffer. A very long paragraph or a very large table can also stop
between two of its pieces or rows. [MD-DOC-06](docsight-markdown.md#md-doc-06) lists every unit.
DocSight then writes a blank line and this notice as the last block, so the output stays valid
Markdown and never exceeds the limit:

```markdown
> **[DocSight: output truncated at 1048576 bytes]**
```

- If the notice does not fit either, the output is empty.
- A document that fits the limit is never truncated, even when it fits by less than the length of
  the notice.
- DocSight writes the definitions of footnotes and endnotes after the body. A truncation in the body
  therefore leaves out all definitions ([MD-NOTE-03](docsight-markdown.md#md-note-03)).

### Image destinations

An embedded image is written as `![alt](word/media/image1.png)`. The destination is the name of the
image part in the .docx package, which is also the name of its zip entry. The conversion never opens
the image. To show or fetch it, get its bytes with `DocxDocument` ([Extract images](#extract-images)),
or store the images and set `ImageBaseUrl` to their location:

```csharp
var options = new DocxMarkdownOptions { ImageBaseUrl = "https://files.example.com/doc-42/" };
// ![alt](https://files.example.com/doc-42/word/media/image1.png)
```

DocSight concatenates the value and the part name as they are. It adds no `/` and encodes nothing.
A part name can contain characters such as a space, `#` or `%` that are not valid in a URL after a plain prefix.
A host that stores images under other names should map the part name, not only prefix it.
An image that Word marks as decorative writes nothing. An image whose part is missing writes its alt
text as plain text. [MD-LNK-05](docsight-markdown.md#md-lnk-05) has every case.

### Headers, footers and comments

By default, DocSight writes no headers, footers or comments. Two options add them. Each part of the
output is a block between two HTML comment lines, so a reader or a script can find it or remove it:

```markdown
<!-- header -->

Contoso Ltd. | Annual report

<!-- /header -->

The budget is final<!-- comment 1 --> for this year.

<!-- footer -->

Page 3 of 9

<!-- /footer -->

<!-- comments -->

- Comment 1 (Ann Lee): Is this the final figure?

  - Comment 2 (Bo Berg): Yes, approved on Monday.

<!-- /comments -->
```

- `IncludeHeadersAndFooters` writes every header and footer part of the document once, also the
  first-page and even-page variants. A part with the same text as an earlier part is left out
  ([MD-DOC-10](docsight-markdown.md#md-doc-10)). A field such as `PAGE` writes the value that Word
  last stored.
- `IncludeComments` writes the marker after the commented text, where Word stores the comment
  reference. The list comes after the footnote and endnote definitions. Replies go under the comment
  that starts their thread ([MD-NOTE-04](docsight-markdown.md#md-note-04),
  [MD-NOTE-05](docsight-markdown.md#md-note-05)).
- These blocks count toward `MaxOutputBytes`. The headers come first, so they take space before the
  body does.

## Result

`DocxMarkdownResult` reports the totals of a conversion. `ConvertAsync` returns it in a
`Task<DocxMarkdownResult>`. A conversion returns a result only when it completes or truncates. After
an exception, the counts are lost.

| Property | Meaning |
|----------|---------|
| `BytesWritten` | The number of bytes written, including a truncation notice. |
| `BlockCount` | The number of blocks written. Each list item and each note definition counts as a block, not the whole list ([MD-ORD-02](docsight-markdown.md#md-ord-02)). The blocks have the ordinals 0 to `BlockCount - 1` ([MD-ORD-01](docsight-markdown.md#md-ord-01)). |
| `IsTruncated` | Whether `MaxOutputBytes` stopped the output before the end of the document. |

## Errors

DocSight reports a document that it cannot read as a `DocSightException`. Its `Kind` property
tells the causes apart:

| `DocSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable Word package: it is not a zip archive, it has no main document part, the root element of the main part is not a Word `document`, the main part is damaged, or the main part has an encoding other than UTF-8 or UTF-16. |
| `Encrypted` | The file is encrypted or protected with a password. DocSight cannot decrypt it. |
| `LimitExceeded` | The file passes a reading limit. See the list below. |
| `InternalError` | A defect in DocSight raised an unexpected exception. The `InnerException` holds the original. Report it with the document that caused it. |

A `LimitExceeded` error has one of these causes:

- A part is larger than the part-size limit: 128 MiB for the main part, the footnotes and
  endnotes parts and the comments part, 32 MiB for other parts.
- A part that inflates to more than 8 MiB has an inflate ratio above 512 to 1.
- Elements nest deeper than 256 levels, more than 256 namespace prefixes are in scope at once,
  text boxes nest deeper than eight levels, or more than 64 fields are open at once.
- The package has more than 4,096 zip entries, or its zip directory is larger than 1 MiB. A typical
  Word document has fewer than 200 entries.
- The numbering part has more definitions, instances or level overrides than its limits allow, or
  too much level text and too many style ids ([MD-LIM-07](docsight-markdown.md#md-lim-07)). The styles part has no such
  error: DocSight drops the styles after the limit and goes on.
- `ConvertAsync` gets a stream that cannot seek and is larger than 64 MiB.

[MD-LIM-01](docsight-markdown.md#md-lim-01) lists the limits that change the output without an error.

Only damage to the package or to the main part stops the conversion. A damaged styles, numbering or
relationships part, a damaged footnotes or endnotes part, and a damaged chart or diagram part do not.
DocSight reads the document without that part. This includes a part with an unsupported XML
encoding. DocSight repairs damaged markup in the main part where possible.

### Which exceptions you see

A conversion throws `DocSightException` for every failure that comes from the document. This includes
a defect in DocSight itself: DocSight wraps any unexpected exception in a `DocSightException` of kind
`InternalError` and keeps the original as the inner exception. A host that catches
`DocSightException` therefore never sees an untyped failure from an untrusted file. These exceptions
keep their own type:

- argument errors;
- `OperationCanceledException`;
- I/O errors on your own stream or file;
- exceptions that your own `IBufferWriter<byte>` throws.

### Output after an error

When an error happens after DocSight has started to write, the output written before the error is
valid Markdown that ends at a block boundary. The overloads that write to a stream or to an
`IBufferWriter<byte>` keep that output: they write the completed units before they rethrow.
`ConvertToString` throws and returns no partial string. DocSight does not write output that it has
not completed. The caller decides whether to keep or delete a partial file.

## Convert documents for an AI agent

An agent tool that reads uploaded Word files must handle large and hostile input. This example
bounds the output and turns every document failure into a message for the agent:

```csharp
using DocSight;

static string ReadDocument(string path)
{
    var options = new DocxMarkdownOptions { MaxOutputBytes = 256 * 1024 };
    using var input = File.OpenRead(path);
    using var output = new MemoryStream();
    try
    {
        DocxMarkdownResult result = DocxMarkdown.Convert(input, output, options);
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
}

// An InternalError is a defect in DocSight, not a problem with the document.
static string ReportBug(DocSightException ex)
{
    Console.Error.WriteLine(ex.InnerException);
    return "DocSight failed to read the document.";
}
```

- Set `MaxOutputBytes` to fit the context window of the model. A small file can expand to a very
  large output.
- Set `IncludeComments` when the agent reviews or edits the document, so it sees what the reviewers
  asked. Set `IncludeHeadersAndFooters` when the agent needs the running titles or document numbers.
  Header, footer and comment text is untrusted document content too.
- Check `IsTruncated`, and tell the agent that the text is incomplete. The truncation notice at the
  end of the output also says so.
- Catch `DocSightException` and switch on `Kind`. Do not show an `InternalError` as a problem with
  the document: log the inner exception and report it as a DocSight bug.
- Image destinations are part names in the package, such as `word/media/image1.png`. The host can
  give the agent the image when it asks, with `DocxDocument.TryGetImage` and `CopyImageToAsync`
  ([Extract images](#extract-images)), or map the name to a URL with `ImageBaseUrl`.
- Treat the Markdown as untrusted content. A document can contain text that tries to give the model
  instructions (prompt injection). Such text can be in alt text, in image part names, in link text, or in text that
  Word shows in white or very small type. Keep the Markdown apart from your own instructions.

## Extract images

`DocxDocument` opens a package for its images. It opens and fails as a conversion does, with the same
`DocSightException` kinds. `GetImages` lists the image parts that the document, its headers and footers,
its footnotes and endnotes, and its comments refer to. It reads only relationships, never the body.
`TryGetImage` finds an image by the destination that the Markdown writes, and `CopyImageTo` or
`CopyImageToAsync` copy its bytes to a stream.

Store every image next to the Markdown when you import a document:

```csharp
using DocSight;

await using DocxDocument document = await DocxDocument.OpenAsync("report.docx", cancellationToken);
foreach (DocxImage image in document.GetImages())
{
    // The part name is text from the document. Store the bytes under a key of your own, inside the folder of the document.
    string key = $"{documentId}/{Guid.NewGuid():N}";
    await using Stream blob = await store.CreateAsync(key, image.ContentType, cancellationToken);
    await document.CopyImageToAsync(image, blob, cancellationToken: cancellationToken);
    keys[image.PartName] = key;
}
```

The Markdown can write a destination that differs from the part name, such as `<word/media/my image.png>` or
`word/media/a%3Cb.png`. To find the key of a destination, look it up with `TryGetImage`, which accepts both
forms and gives the image with its `PartName`.

Or give an agent a tool that returns one image when it asks for it:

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
    return ImageBlock.FromBytes(bytes.ToArray()); // Checks the magic bytes, see below.
}
```

`TryGetImage` accepts the part name, such as `word/media/my image.png`, and the destination text that
the Markdown writes for it, such as `<word/media/my image.png>`. It does not decode escapes or resolve
`..`, and it refuses every name that is not an image part, so a path that a model sends cannot reach
`word/document.xml` or another part. A name that matches two images, or the name of an image that two
zip entries share, is refused.

Each copy has its own cap, `maxBytes`, with a default of 16 MiB. A copy throws `DocSightException` with
`LimitExceeded` when the image is larger, and with `InvalidPackage` when its zip entry is damaged. After
the last byte, a copy checks the byte count and the CRC-32 against the zip directory, and throws
`InvalidPackage` when either differs. That check fails after the bytes are written.
`ContentType` comes from the extension of the part name. DocSight does not read the bytes of an image
or check its format. Unlike `DocxMarkdown`, `DocxDocument` does not wrap unexpected errors in an
`InternalError`.

A `DocxDocument` opened from a file path, or from a seekable `FileStream`, allows concurrent calls.
Each copy reads the file through its own zip archive with positional reads. It never opens the file
again by its path, so a `FileStream` opened with `FileShare.None` works. Any other `DocxDocument`
allows one call at a time and throws `InvalidOperationException` for a second concurrent call. Dispose
the document when its calls end: `Dispose` does not wait for a running copy. It disposes a file that
it opened, and leaves a stream that you passed open.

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
- **Delete partial writes.** A copy that throws has written some bytes to the destination. Delete
  the partial file or blob.
- **Skip EMF and WMF for models.** Models do not accept `image/emf` or `image/wmf`. Convert them or
  leave them out.
- **Cap each document.** `maxBytes` caps one copy. Cap the total bytes that you copy from one
  document as well.
- **Keep the document short-lived.** Open a `DocxDocument` for one unit of work, such as an import or
  one tool call, and dispose it. Do not keep it in a cache, and do not share a stream-backed document
  between requests or parallel tool calls.

## See also

- [Output contract](docsight-markdown.md)
- [Performance](docsight-performance.md)
- [DocSight package README](../src/DocSight/README.md)
