using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Text;
using DocSight.Internal;
using DocSight.Internal.Conversion;
using DocSight.Internal.Package;
using Sight.Common.Images;
using Sight.Common.Markdown;

namespace DocSight;

/// <summary>
/// An open Word (.docx) document. It converts the document to Markdown in one streaming pass, lists the images that the document's parts
/// reference, and copies their bytes, so that a host can serve the image behind each destination that the Markdown names.
/// </summary>
/// <remarks>
/// <para>
/// The Markdown follows the
/// <see href="https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-markdown.md">DocSight Markdown output contract</see>.
/// A conversion reads the main document part once and writes the output as it goes. Fixed buffers bound its memory use, so it does not grow
/// with the size of the document. <see cref="ConvertToString"/> also holds the whole output. Each call takes its own
/// <see cref="DocxMarkdownOptions"/>, so one document can be converted with different options.
/// </para>
/// <para>
/// Opening reads only the zip directory and checks that the main part is a WordprocessingML document. A damaged styles, numbering or notes
/// part surfaces when a conversion reads it, as a <see cref="DocSightException"/> of that call, or as text without styles where the contract
/// allows it. A package with more than 4096 zip entries fails at open with <see cref="DocSightErrorKind.LimitExceeded"/>.
/// </para>
/// <para>
/// Errors: a document that DocSight cannot read throws <see cref="DocSightException"/>. A defect in DocSight is also reported as a
/// <see cref="DocSightException"/>, with the kind <see cref="DocSightErrorKind.InternalError"/> and the original exception as the inner
/// exception, by every conversion, list and copy member; the open members are the exception, as their failures come from the file or the
/// stream before DocSight reads a part. Argument errors, misuse (<see cref="ObjectDisposedException"/> and
/// <see cref="InvalidOperationException"/>), I/O errors, exceptions of the caller's stream or writer, and cancellation keep their own types.
/// Output that a conversion completed before an error is valid Markdown that ends at a block boundary. The members that write to a stream or
/// a buffer writer keep it: they write it before they rethrow, and a failure of that last write leaves the original error. <see cref="ConvertToString"/> throws and returns no partial output.
/// </para>
/// <para>
/// Concurrency depends on the stream behind the document. A document is file-backed when it reads a seekable stream whose type is exactly
/// <see cref="FileStream"/>: this is true for <see cref="Open(string)"/> and <see cref="OpenAsync(string, CancellationToken)"/>, and for the
/// stream overloads when you pass such a stream. A file-backed document allows concurrent operations of any kind, including several
/// conversions at once: each operation reads through its own zip archive, with positional reads of the same file handle. It never opens the
/// file again by its path. A subclass of <see cref="FileStream"/>, and any other stream, makes the document stream-backed. A stream-backed
/// document runs one operation at a time: a conversion, a copy, or the first <see cref="GetImages"/> or <see cref="TryGetImage"/> call, which
/// builds the image list, while another one runs throws <see cref="InvalidOperationException"/>. Once built, the image list does not change,
/// so later calls of <see cref="GetImages"/> and <see cref="TryGetImage"/> read it at any time on any document.
/// </para>
/// <para>
/// Lifetime: a document opened from a path holds one file handle, opened with <see cref="FileShare.Read"/>. On Windows that blocks writers
/// and deletes of the file until the document is disposed. On Linux a replace by rename leaves the document reading the old file. A file-backed
/// document detects two changes of its file and reports them with <see cref="IOException"/>: a length that differs from the length at open,
/// which every operation checks when it starts, and a zip directory that differs from the one read at open, which an operation checks when it
/// opens a new archive. A rewrite in place that keeps the length is not detected up front: an operation that reads changed bytes fails with
/// <see cref="DocSightErrorKind.InvalidPackage"/>, or a copy fails its CRC-32 check. A document opened with
/// <see cref="OpenAsync(Stream, CancellationToken)"/> from a stream that cannot seek holds a copy of up to 64 MiB until it is disposed. Open a
/// document per request, or per batch of tool calls on one document, rather than keeping one open for each idle user.
/// </para>
/// <para>
/// The document disposes a stream that it opened itself and leaves a caller's stream open. Keep a caller's stream open until the document is
/// disposed. <see cref="Dispose"/> does not wait for operations that run on other threads. Those operations then fail with
/// <see cref="ObjectDisposedException"/>, or complete when they read a caller's stream that is still open. Dispose the document after its
/// operations end.
/// </para>
/// </remarks>
public sealed class DocxDocument : IDisposable, IAsyncDisposable
{
    private const long DefaultMaxImageBytes = 16L * 1024 * 1024;
    private const string DisposedDuringOperation = "The DocxDocument was disposed while the operation ran.";

    private readonly DocxPackage _package;
    private readonly ArchivePool _archives;

    // The owner of the images of this document. An image keeps this token, not the document.
    private readonly object _imageOwner = new();
    private readonly Lock _catalogLock = new();
    private ImageCatalog? _catalog;
    private int _disposed;

    private DocxDocument(DocxPackage package)
    {
        _package = package;
        _archives = new ArchivePool(package);
    }

    private bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Opens the document in a file.</summary>
    /// <param name="path">The path of a .docx, .docm or .dotx file.</param>
    /// <returns>The open document. Dispose it to close the file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The file is not a readable Word document. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static DocxDocument Open(string path) => Open(path, limits: null);

    /// <summary>Opens the document in a seekable stream.</summary>
    /// <param name="stream">A seekable stream with the .docx bytes. The document leaves it open.</param>
    /// <returns>The open document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="stream"/> is not seekable. Use <see cref="OpenAsync(Stream, CancellationToken)"/>.</exception>
    /// <exception cref="DocSightException">The stream is not a readable Word document. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException"><paramref name="stream"/> cannot be read.</exception>
    public static DocxDocument Open(Stream stream) => Open(stream, limits: null);

    /// <summary>Opens the document in a file, asynchronously.</summary>
    /// <param name="path">The path of a .docx, .docm or .dotx file.</param>
    /// <param name="cancellationToken">
    /// A token that cancels the asynchronous read of the end record of the zip directory. The entries of the directory are then read
    /// synchronously, and the check of the main part after that is synchronous too; the token does not interrupt either step.
    /// </param>
    /// <returns>The open document. Dispose it to close the file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The file is not a readable Word document. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Task<DocxDocument> OpenAsync(string path, CancellationToken cancellationToken = default) =>
        OpenAsync(path, limits: null, cancellationToken);

    /// <summary>Opens the document in a stream, asynchronously.</summary>
    /// <param name="stream">
    /// The .docx bytes. A stream that cannot seek is copied into memory first, up to 64 MiB. The document leaves the stream open.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that cancels the copy of a stream that cannot seek and the asynchronous read of the end record of the zip directory. The entries
    /// of the directory are then read synchronously, and the check of the main part after that is synchronous too; the token does not
    /// interrupt either step.
    /// </param>
    /// <returns>The open document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">
    /// The stream is not a readable Word document. A stream that cannot seek and is larger than 64 MiB fails with
    /// <see cref="DocSightErrorKind.LimitExceeded"/>.
    /// </exception>
    /// <exception cref="IOException"><paramref name="stream"/> cannot be read.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Task<DocxDocument> OpenAsync(Stream stream, CancellationToken cancellationToken = default) =>
        OpenAsync(stream, limits: null, cancellationToken);

    internal static DocxDocument Open(string path, DocxLimits? limits) => new(DocxPackage.Open(path, limits));

    internal static DocxDocument Open(Stream stream, DocxLimits? limits) => new(DocxPackage.Open(stream, limits));

    internal static async Task<DocxDocument> OpenAsync(string path, DocxLimits? limits, CancellationToken cancellationToken) =>
        new(await DocxPackage.OpenAsync(path, limits, cancellationToken).ConfigureAwait(false));

    internal static async Task<DocxDocument> OpenAsync(Stream stream, DocxLimits? limits, CancellationToken cancellationToken) =>
        new(await DocxPackage.OpenAsync(stream, limits, cancellationToken).ConfigureAwait(false));

    /// <summary>Converts the document and writes the Markdown to a buffer writer.</summary>
    /// <param name="output">The writer that receives the UTF-8 Markdown.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The bytes written, the block count, and whether <see cref="DocxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <remarks>If the conversion fails, the output that DocSight completed before the error stays in <paramref name="output"/>.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The package cannot be read, or the file of a file-backed document changed after it was opened.</exception>
    /// <exception cref="InvalidOperationException">The document is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed, or was disposed while the operation ran.</exception>
    public DocxMarkdownResult ConvertToMarkdown(IBufferWriter<byte> output, DocxMarkdownOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        options = Resolve(options);
        using ArchiveLease lease = Rent();
        using DocxConversion conversion = OpenConversion(lease.Package, options);
        while (Pump(conversion, output) == ConversionStatus.MoreOutput)
        {
        }

        return conversion.Result;
    }

    /// <summary>Converts the document and writes the Markdown to a stream.</summary>
    /// <param name="output">The stream that receives the UTF-8 Markdown. The method leaves it open and does not flush it.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The bytes written, the block count, and whether <see cref="DocxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <remarks>If the conversion fails, the output that DocSight completed before the error stays in <paramref name="output"/>.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">
    /// The package cannot be read, <paramref name="output"/> cannot be written, or the file of a file-backed document changed after it was opened.
    /// </exception>
    /// <exception cref="InvalidOperationException">The document is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed, or was disposed while the operation ran.</exception>
    public DocxMarkdownResult ConvertToMarkdown(Stream output, DocxMarkdownOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        options = Resolve(options);
        using ArchiveLease lease = Rent();
        using DocxConversion conversion = OpenConversion(lease.Package, options);
        using var buffer = new PooledByteBufferWriter();
        ConversionStatus status;
        do
        {
            try
            {
                status = Pump(conversion, buffer);
            }
            catch
            {
                WritePartial(output, buffer.WrittenSpan);
                throw;
            }

            output.Write(buffer.WrittenSpan);
            buffer.Clear();
        }
        while (status == ConversionStatus.MoreOutput);

        return conversion.Result;
    }

    /// <summary>Converts the document and writes the Markdown to a stream, asynchronously.</summary>
    /// <param name="output">The stream that receives the UTF-8 Markdown. The method leaves it open and does not flush it.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">
    /// A token that cancels the conversion. DocSight checks it before the conversion and before each chunk of output, and passes it to the
    /// writes to <paramref name="output"/>. It does not interrupt the synchronous read of a part between two checks, and it is not checked
    /// while DocSight reads the styles, numbering and notes parts before the body.
    /// </param>
    /// <returns>The bytes written, the block count, and whether <see cref="DocxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <remarks>
    /// Reading the document parts is synchronous. The method is asynchronous when it writes the output, and when it reads the end record of
    /// the zip directory of a new archive for a conversion that runs beside another operation. The directory limits of that archive and its
    /// entries are read synchronously. If the conversion fails, the output that DocSight completed before
    /// the error stays in <paramref name="output"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">
    /// The package cannot be read, <paramref name="output"/> cannot be written, or the file of a file-backed document changed after it was opened.
    /// </exception>
    /// <exception cref="InvalidOperationException">The document is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed, or was disposed while the operation ran.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public async ValueTask<DocxMarkdownResult> ConvertToMarkdownAsync(
        Stream output,
        DocxMarkdownOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        options = Resolve(options);
        cancellationToken.ThrowIfCancellationRequested();
        using ArchiveLease lease = await RentAsync(cancellationToken).ConfigureAwait(false);
        using DocxConversion conversion = OpenConversion(lease.Package, options);
        using var buffer = new PooledByteBufferWriter();
        ConversionStatus status;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                status = Pump(conversion, buffer);
            }
            catch
            {
                await WritePartialAsync(output, buffer.WrittenMemory).ConfigureAwait(false);
                throw;
            }

            await output.WriteAsync(buffer.WrittenMemory, cancellationToken).ConfigureAwait(false);
            buffer.Clear();
        }
        while (status == ConversionStatus.MoreOutput);

        return conversion.Result;
    }

    /// <summary>Converts the document and returns the Markdown as a string.</summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>
    /// The Markdown. The method holds the whole output, so it uses memory in proportion to it. Use <see cref="ConvertToMarkdown(Stream, DocxMarkdownOptions?)"/>
    /// when you also need the <see cref="DocxMarkdownResult"/>, such as whether the output was truncated.
    /// </returns>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The package cannot be read, or the file of a file-backed document changed after it was opened.</exception>
    /// <exception cref="InvalidOperationException">The document is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed, or was disposed while the operation ran.</exception>
    public string ConvertToString(DocxMarkdownOptions? options = null)
    {
        using var buffer = new PooledByteBufferWriter();
        ConvertToMarkdown(buffer, options);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Gets the images that the parts of the document reference.</summary>
    /// <returns>
    /// The images, each part once, in a read-only list. The main part comes first, then the header parts, the footer parts, the footnotes
    /// part, the endnotes part and the comments part. Within a part the images keep the order of its relationships. The first call reads the
    /// relationships, never the text of the document, and later calls return the same list. A first call that throws keeps no list, so the
    /// next call reads again.
    /// </returns>
    /// <remarks>
    /// <para>
    /// An image is listed when an internal image relationship of one of these parts names a part that the package holds, whatever options a
    /// conversion uses. This is the rule by which a conversion writes a part destination
    /// (<see href="https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-markdown.md#md-lnk-05">MD-LNK-05</see>). A part whose name
    /// ends in <c>.xml</c> or <c>.rels</c> is never listed.
    /// </para>
    /// <para>
    /// The list is a superset of the destinations in any one Markdown output. It also holds images that no drawing uses, decorative images,
    /// images in headers or comments that the conversion left out, and the SVG part next to the PNG that the Markdown names.
    /// </para>
    /// <para>
    /// The header and footer relationships share the budget that a conversion gives to headers and footers. When the budget ends, the
    /// remaining headers and footers are left out of the list, as a conversion leaves them out of the output. A header, footer, notes or
    /// comments part whose relationships part passes a reading limit is left out too, so the list does not fail where a conversion with the
    /// default options succeeds.
    /// </para>
    /// <para>
    /// Building the list is an operation: on a stream-backed document it fails while another operation runs. Reading the built list is not, so
    /// it works beside any operation.
    /// </para>
    /// </remarks>
    /// <exception cref="DocSightException">
    /// The relationships part of the main document part passes a reading limit (<see cref="DocSightErrorKind.LimitExceeded"/>), as a conversion
    /// fails on it.
    /// </exception>
    /// <exception cref="IOException">The package cannot be read, or the file of a file-backed document changed after it was opened.</exception>
    /// <exception cref="InvalidOperationException">The list is not built yet, the document is stream-backed, and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed, or was disposed while the operation ran.</exception>
    public IReadOnlyList<DocxImage> GetImages() => Catalog().Images;

    /// <summary>Finds the image that a destination in the Markdown names.</summary>
    /// <param name="path">
    /// A part name, such as <c>word/media/image1.png</c>, or the destination exactly as a conversion writes it without
    /// <see cref="DocxMarkdownOptions.ImageBaseUrl"/>, such as <c>&lt;word/media/my image.png&gt;</c>. Remove the base URL first, and pass
    /// the rest unchanged.
    /// </param>
    /// <param name="image">The image, when the method returns <see langword="true"/>.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="path"/> names an image of <see cref="GetImages"/>. The comparison is ordinal. The method
    /// does not decode escapes, resolve <c>..</c> or remove a leading <c>/</c>, so any other text, such as <c>word/document.xml</c>, returns
    /// <see langword="false"/>. Text that would name two different images also returns <see langword="false"/>, and so does every name of an
    /// image whose part name two zip entries share.
    /// </returns>
    /// <remarks>
    /// <see langword="true"/> proves only that the part is the target of an image relationship of this package. The document chooses its
    /// relationships, its part names and the bytes of its parts, so treat the bytes as untrusted.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The first read of the relationships passes a reading limit, as for <see cref="GetImages"/>.</exception>
    /// <exception cref="IOException">The package cannot be read, or the file of a file-backed document changed after it was opened.</exception>
    /// <exception cref="InvalidOperationException">The list is not built yet, the document is stream-backed, and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed, or was disposed while the operation ran.</exception>
    public bool TryGetImage(string path, [NotNullWhen(true)] out DocxImage? image)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Catalog().TryGet(path, out image);
    }

    /// <summary>Copies the bytes of an image part to a stream.</summary>
    /// <param name="image">An image of this document.</param>
    /// <param name="destination">The stream that receives the bytes. The method leaves it open and does not flush it.</param>
    /// <param name="maxBytes">The most bytes to copy. The default is 16 MiB.</param>
    /// <returns>The number of bytes written.</returns>
    /// <remarks>
    /// <para>
    /// The method writes as it reads. When it fails, <paramref name="destination"/> can hold part of the image: delete it, or copy to a
    /// buffer or a staging location first when you need all or nothing.
    /// </para>
    /// <para>
    /// The zip directory declares the size and the CRC-32 of the image. An image whose declared size is larger than
    /// <paramref name="maxBytes"/> fails before any byte is written. System.IO.Compression ends the entry at its declared size, so a directory
    /// that understates the size cannot make the copy write more. After the last byte, the method checks that the count and the CRC-32 match
    /// the directory, which catches a size that the directory overstates or understates and damaged bytes. That check fails after the bytes are
    /// written, so delete the partial copy then too.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="image"/> belongs to another document.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is 0 or negative.</exception>
    /// <exception cref="DocSightException">
    /// The image is larger than <paramref name="maxBytes"/> (<see cref="DocSightErrorKind.LimitExceeded"/>), or its entry is damaged or does
    /// not match its size or checksum in the zip directory (<see cref="DocSightErrorKind.InvalidPackage"/>).
    /// </exception>
    /// <exception cref="IOException">
    /// The package or <paramref name="destination"/> cannot be read or written, or the file of a file-backed document changed after it was opened.
    /// </exception>
    /// <exception cref="InvalidOperationException">The document is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed, or was disposed while the operation ran.</exception>
    public long CopyImageTo(DocxImage image, Stream destination, long maxBytes = DefaultMaxImageBytes)
    {
        ValidateCopy(image, destination, maxBytes);
        using ArchiveLease lease = Rent();
        using ImageReadStream source = OpenImage(lease.Package, image);
        return ImageCopy.Copy(source, destination, maxBytes, image.Length, image.Crc32);
    }

    /// <summary>Copies the bytes of an image part to a stream, asynchronously.</summary>
    /// <param name="image">An image of this document.</param>
    /// <param name="destination">The stream that receives the bytes. The method leaves it open and does not flush it.</param>
    /// <param name="maxBytes">The most bytes to copy. The default is 16 MiB.</param>
    /// <param name="cancellationToken">
    /// A token that cancels the copy. DocSight checks it before each read and passes it to the read of the end record of a new zip directory,
    /// to the open of the entry, to each read of the package and to each write to <paramref name="destination"/>. The entries of a new zip
    /// directory are read synchronously, and the token does not interrupt that step. Inflating the bytes of one read is synchronous.
    /// </param>
    /// <returns>The number of bytes written.</returns>
    /// <remarks>
    /// The reads and the writes are asynchronous. The checks are those of <see cref="CopyImageTo"/>, and as there, a failed or canceled copy can
    /// leave part of the image in <paramref name="destination"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="image"/> belongs to another document.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is 0 or negative.</exception>
    /// <exception cref="DocSightException">
    /// The image is larger than <paramref name="maxBytes"/> (<see cref="DocSightErrorKind.LimitExceeded"/>), or its entry is damaged or does
    /// not match its size or checksum in the zip directory (<see cref="DocSightErrorKind.InvalidPackage"/>).
    /// </exception>
    /// <exception cref="IOException">
    /// The package or <paramref name="destination"/> cannot be read or written, or the file of a file-backed document changed after it was opened.
    /// </exception>
    /// <exception cref="InvalidOperationException">The document is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed, or was disposed while the operation ran.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public async ValueTask<long> CopyImageToAsync(DocxImage image, Stream destination, long maxBytes = DefaultMaxImageBytes, CancellationToken cancellationToken = default)
    {
        ValidateCopy(image, destination, maxBytes);
        cancellationToken.ThrowIfCancellationRequested();
        using ArchiveLease lease = await RentAsync(cancellationToken).ConfigureAwait(false);
        ImageReadStream source = await OpenImageAsync(lease.Package, image, cancellationToken).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            return await ImageCopy.CopyAsync(source, destination, maxBytes, image.Length, image.Crc32, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Closes the document. It disposes the stream that it opened for a path, and leaves a caller's stream open.</summary>
    /// <remarks>
    /// A second call does nothing. The method does not wait for operations that run on other threads. They then fail with
    /// <see cref="ObjectDisposedException"/>, or complete when they read a caller's stream that is still open.
    /// </remarks>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _archives.Dispose();
        _package.Dispose();
    }

    /// <summary>Closes the document asynchronously. It disposes the stream that it opened for a path, and leaves a caller's stream open.</summary>
    /// <returns>A task that completes when the document is closed.</returns>
    /// <remarks>
    /// A second call does nothing. The method does not wait for operations that run on other threads. They then fail with
    /// <see cref="ObjectDisposedException"/>, or complete when they read a caller's stream that is still open.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _archives.Dispose();
        await _package.DisposeAsync().ConfigureAwait(false);
    }

    // The built catalog is immutable, so reading it needs no archive. Building it is an operation: a file-backed document builds it once while
    // later callers wait, and a stream-backed one refuses a second caller as it refuses any concurrent operation. A build that throws stores
    // nothing.
    private ImageCatalog Catalog()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (Volatile.Read(ref _catalog) is { } catalog)
        {
            return catalog;
        }

        if (_archives.IsFileBacked)
        {
            _catalogLock.Enter();
        }
        else if (!_catalogLock.TryEnter())
        {
            throw ArchivePool.Busy();
        }

        try
        {
            if (_catalog is null)
            {
                Volatile.Write(ref _catalog, BuildCatalog());
            }

            return _catalog;
        }
        finally
        {
            _catalogLock.Exit();
        }
    }

    private ImageCatalog BuildCatalog()
    {
        try
        {
            using ArchiveLease lease = Rent();
            try
            {
                return ImageCatalog.Build(_imageOwner, lease.Package);
            }
            catch (Exception ex) when (Defects.IsDefect(ex, null))
            {
                throw Defects.Wrap(ex, "listed the images");
            }
        }
        catch (Exception ex) when (IsTranslated(ex))
        {
            throw Translate(ex);
        }
    }

    // The limits of a document are set when it opens. Options that carry other limits would be ignored, so they are refused.
    private DocxMarkdownOptions Resolve(DocxMarkdownOptions? options)
    {
        options ??= DocxMarkdownOptions.Default;
        if (options.Limits is { } limits && !ReferenceEquals(limits, _package.Limits))
        {
            throw new ArgumentException("The limits of a DocxDocument are set when it opens, not per conversion.", nameof(options));
        }

        return options;
    }

    // A read of the package that fails after Dispose failed because of it: the archive or the stream it read was disposed under it. Such a
    // failure is reported as ObjectDisposedException, whatever form it took. On a file-backed document whose file changed length after it
    // opened, a DocSightException comes from the changed bytes, so it is reported as the IOException of a changed file. Cancellation passes
    // through. Only reads of the package are translated, never a write to the caller's output, so its exceptions keep their type.
    private bool IsTranslated(Exception exception) =>
        exception is not OperationCanceledException
        && (IsDisposed ? exception is not ObjectDisposedException : exception is DocSightException && _archives.FileChanged());

    // A read of an image entry fails with exceptions of System.IO.Compression or of the stream, not with DocSightException, so any failure
    // after Dispose or after the file changed length is translated.
    private bool IsReadInterrupted(Exception exception) =>
        exception is not OperationCanceledException
        && (IsDisposed ? exception is not ObjectDisposedException : _archives.FileChanged());

    // An entry that ends early, because its stream was disposed or the file was cut short, fails as the reason, before the size check
    // reports a short entry.
    private void ThrowIfEndedEarly()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (_archives.FileChanged())
        {
            throw ArchivePool.Changed();
        }
    }

    private DocxConversion OpenConversion(DocxPackage package, DocxMarkdownOptions options)
    {
        try
        {
            return DocxConversion.Open(package, options);
        }
        catch (Exception ex) when (IsTranslated(ex))
        {
            throw Translate(ex);
        }
    }

    // The exception that the caller's writer threw passes through Pump unchanged, and is not translated here.
    private ConversionStatus Pump(DocxConversion conversion, IBufferWriter<byte> output)
    {
        try
        {
            return conversion.Pump(output);
        }
        catch (Exception ex) when (!ReferenceEquals(ex, conversion.SinkFailure) && IsTranslated(ex))
        {
            throw Translate(ex);
        }
    }

    private Exception Translate(Exception exception) =>
        IsDisposed
            ? new ObjectDisposedException(DisposedDuringOperation, exception)
            : ArchivePool.Changed(exception);

    // The units that the conversion completed before an error are valid Markdown, so the caller keeps them. A failed write must not hide the
    // error of the conversion, so it is ignored.
    private static void WritePartial(Stream output, ReadOnlySpan<byte> completed)
    {
        try
        {
            output.Write(completed);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Best effort: the caller gets the original error.
        }
    }

    private static async ValueTask WritePartialAsync(Stream output, ReadOnlyMemory<byte> completed)
    {
        try
        {
            // The token may be the one that canceled the conversion, so the completed output is written without it.
            await output.WriteAsync(completed, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Best effort: the caller gets the original error.
        }
    }

    // Lends the archive for one operation. A stream-backed document that runs another operation throws InvalidOperationException, which passes
    // through as misuse.
    private ArchiveLease Rent()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        try
        {
            return _archives.Rent();
        }
        catch (Exception ex) when (IsTranslated(ex))
        {
            throw Translate(ex);
        }
        catch (Exception ex) when (ex is not InvalidOperationException && Defects.IsDefect(ex, null))
        {
            throw Defects.Wrap(ex, "opened the package");
        }
    }

    private async ValueTask<ArchiveLease> RentAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        try
        {
            return await _archives.RentAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsTranslated(ex))
        {
            throw Translate(ex);
        }
        catch (Exception ex) when (ex is not InvalidOperationException && Defects.IsDefect(ex, null))
        {
            throw Defects.Wrap(ex, "opened the package");
        }
    }

    private void ValidateCopy(DocxImage image, Stream destination, long maxBytes)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        if (!ReferenceEquals(image.Owner, _imageOwner))
        {
            throw new ArgumentException("The image belongs to another DocxDocument.", nameof(image));
        }

        ObjectDisposedException.ThrowIf(IsDisposed, this);

        // Refuses an image whose declared size passes the cap without inflating it. ImageCopy also counts the bytes it reads, and checks the
        // size and the checksum after the last byte.
        if (image.Length > maxBytes)
        {
            throw new DocSightException(DocSightErrorKind.LimitExceeded, $"The image is larger than the limit of {maxBytes} bytes.");
        }
    }

    // The entry stream reads through an ImageReadStream, so that a read that Dispose or a changed file interrupts reports that cause.
    private ImageReadStream OpenImage(DocxPackage package, DocxImage image)
    {
        try
        {
            return new ImageReadStream(FindFittingEntry(package, image).Open(), this);
        }
        catch (Exception ex) when (IsReadInterrupted(ex))
        {
            throw Translate(ex);
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
        {
            throw ImageCopy.Damaged(ex);
        }
        catch (Exception ex) when (Defects.IsDefect(ex, null))
        {
            throw Defects.Wrap(ex, ImageCopy.CopyActivity);
        }
    }

    private async ValueTask<ImageReadStream> OpenImageAsync(DocxPackage package, DocxImage image, CancellationToken cancellationToken)
    {
        try
        {
            return new ImageReadStream(await FindFittingEntry(package, image).OpenAsync(cancellationToken).ConfigureAwait(false), this);
        }
        catch (Exception ex) when (IsReadInterrupted(ex))
        {
            throw Translate(ex);
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
        {
            throw ImageCopy.Damaged(ex);
        }
        catch (Exception ex) when (Defects.IsDefect(ex, null))
        {
            throw Defects.Wrap(ex, ImageCopy.CopyActivity);
        }
    }

    // An entry whose declared compressed size passes the file is damaged, and ZipArchive would read it as an overflow.
    private static ZipArchiveEntry FindFittingEntry(DocxPackage package, DocxImage image) =>
        FindEntry(package, image) is var entry && package.EntryFits(entry)
            ? entry
            : throw new InvalidDataException("The compressed size of the image is larger than the package.");

    // The position finds the entry exactly, also among names that differ only in case or in the slash. The name, the sizes and the checksum
    // confirm that the archive holds the entry that the document listed.
    private static ZipArchiveEntry FindEntry(DocxPackage package, DocxImage image)
    {
        var entries = package.Archive.Entries;
        return (uint)image.EntryIndex < (uint)entries.Count && entries[image.EntryIndex] is var entry && image.Names(entry)
            ? entry
            : throw new IOException("The package file changed after the document was opened.");
    }

    /// <summary>
    /// The entry stream of an image during a copy. A read that fails or ends early because the document was disposed or its file changed length
    /// throws <see cref="ObjectDisposedException"/> or the <see cref="IOException"/> of a changed file. The copy writes to the caller's
    /// destination outside this stream, so the exceptions of the destination keep their type.
    /// </summary>
    private sealed class ImageReadStream(Stream inner, DocxDocument owner) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int read;
            try
            {
                read = inner.Read(buffer);
            }
            catch (Exception ex) when (owner.IsReadInterrupted(ex))
            {
                throw owner.Translate(ex);
            }

            return Checked(read, buffer.Length);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            ValidateBufferArguments(buffer, offset, count);
            return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int read;
            try
            {
                read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (owner.IsReadInterrupted(ex))
            {
                throw owner.Translate(ex);
            }

            return Checked(read, buffer.Length);
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync().ConfigureAwait(false);
            await base.DisposeAsync().ConfigureAwait(false);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        private int Checked(int read, int requested)
        {
            if (read == 0 && requested > 0)
            {
                owner.ThrowIfEndedEarly();
            }

            return read;
        }
    }
}
