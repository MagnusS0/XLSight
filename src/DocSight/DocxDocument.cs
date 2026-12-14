using System.Diagnostics.CodeAnalysis;
using DocSight.Internal.Package;

namespace DocSight;

/// <summary>
/// An open Word (.docx) document. It lists the images that the document's parts reference and copies their bytes, so that a host can serve
/// the image behind each destination that <see cref="DocxMarkdown"/> writes.
/// </summary>
/// <remarks>
/// <para>
/// A document is a short-lived unit of work: open it, do what you need, and dispose it. Do not keep one open as a cache. A document opened
/// from a path holds the file open, and a document opened from a stream that cannot seek holds a copy of up to 64 MiB in memory.
/// </para>
/// <para>
/// Concurrency depends on the stream behind the document. A document is file-backed when it reads from a <see cref="FileStream"/>: this is
/// true for <see cref="Open(string)"/> and <see cref="OpenAsync(string, CancellationToken)"/>, and for the stream overloads when you pass a
/// <see cref="FileStream"/>. A file-backed document allows concurrent calls: each copy reads through its own zip archive, which reopens the
/// file by its path. Any other document is stream-backed, and a second call while one runs throws <see cref="InvalidOperationException"/>.
/// See <see href="https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md#extract-images">Extract images</see>.
/// </para>
/// <para>
/// The document disposes a stream that it opened itself and leaves a caller's stream open. Keep a caller's stream open until the document is
/// disposed.
/// </para>
/// </remarks>
public sealed class DocxDocument : IDisposable, IAsyncDisposable
{
    private const long DefaultMaxImageBytes = 16L * 1024 * 1024;

    private readonly DocxPackage _package;
    private readonly Lock _catalogLock = new();
    private ImageCatalog? _catalog;
    private int _busy;
    private bool _disposed;

    private DocxDocument(DocxPackage package)
    {
        _package = package;
    }

    /// <summary>Opens the document in a file.</summary>
    /// <param name="path">The path of a .docx, .docm or .dotx file.</param>
    /// <returns>The open document. Dispose it to close the file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The file is not a readable Word document, as for <see cref="DocxMarkdown"/>. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static DocxDocument Open(string path) => Open(path, limits: null);

    /// <summary>Opens the document in a seekable stream.</summary>
    /// <param name="stream">A seekable stream with the .docx bytes. The document leaves it open.</param>
    /// <returns>The open document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="stream"/> is not seekable. Use <see cref="OpenAsync(Stream, CancellationToken)"/>.</exception>
    /// <exception cref="DocSightException">The stream is not a readable Word document, as for <see cref="DocxMarkdown"/>. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException"><paramref name="stream"/> cannot be read.</exception>
    public static DocxDocument Open(Stream stream) => Open(stream, limits: null);

    /// <summary>Opens the document in a file, asynchronously.</summary>
    /// <param name="path">The path of a .docx, .docm or .dotx file.</param>
    /// <param name="cancellationToken">A token that cancels the read of the zip directory.</param>
    /// <returns>The open document. Dispose it to close the file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The file is not a readable Word document, as for <see cref="DocxMarkdown"/>. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Task<DocxDocument> OpenAsync(string path, CancellationToken cancellationToken = default) =>
        OpenAsync(path, limits: null, cancellationToken);

    /// <summary>Opens the document in a stream, asynchronously.</summary>
    /// <param name="stream">
    /// The .docx bytes. A stream that cannot seek is copied into memory first, up to 64 MiB, as <see cref="DocxMarkdown"/> copies it. The
    /// document leaves the stream open.
    /// </param>
    /// <param name="cancellationToken">A token that cancels the copy of a stream that cannot seek and the read of the zip directory.</param>
    /// <returns>The open document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">
    /// The stream is not a readable Word document, as for <see cref="DocxMarkdown"/>. A stream that cannot seek and is larger than 64 MiB fails
    /// with <see cref="DocSightErrorKind.LimitExceeded"/>.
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

    /// <summary>Gets the images that the parts of the document reference.</summary>
    /// <returns>
    /// The images, each part once. The main part comes first, then the header parts, the footer parts, the footnotes part, the endnotes part and
    /// the comments part. Within a part the images keep the order of its relationships. The first call reads the relationships, never the text
    /// of the document, and later calls return the same list.
    /// </returns>
    /// <remarks>
    /// <para>
    /// An image is listed when an internal image relationship of one of these parts names a part that the package holds, whatever options a
    /// conversion uses. This is the rule by which <see cref="DocxMarkdown"/> writes a part destination
    /// (<see href="https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-markdown.md#md-lnk-05">MD-LNK-05</see>). A part whose name
    /// ends in <c>.xml</c> or <c>.rels</c> is never listed.
    /// </para>
    /// <para>
    /// The list is a superset of the destinations in any one Markdown output. It also holds images that no drawing uses, decorative images,
    /// images in headers or comments that the conversion left out, and the SVG part next to the PNG that the Markdown names.
    /// </para>
    /// <para>
    /// The header and footer relationships share the budget that a conversion gives to headers and footers. When the budget ends, the
    /// remaining headers and footers are left out of the list, as a conversion leaves them out of the output.
    /// </para>
    /// </remarks>
    /// <exception cref="DocSightException">A relationships part passes a reading limit (<see cref="DocSightErrorKind.LimitExceeded"/>).</exception>
    /// <exception cref="InvalidOperationException">The document is stream-backed and another call on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed.</exception>
    public IReadOnlyList<DocxImage> GetImages() => Catalog().Images;

    /// <summary>Finds the image that a destination in the Markdown names.</summary>
    /// <param name="path">
    /// A part name, such as <c>word/media/image1.png</c>, or the destination exactly as <see cref="DocxMarkdown"/> writes it without
    /// <see cref="DocxMarkdownOptions.ImageBaseUrl"/>, such as <c>&lt;word/media/my image.png&gt;</c>. Remove the base URL first, and pass
    /// the rest unchanged.
    /// </param>
    /// <param name="image">The image, when the method returns <see langword="true"/>.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="path"/> names an image of <see cref="GetImages"/>. The comparison is ordinal. The method
    /// does not decode escapes, resolve <c>..</c> or remove a leading <c>/</c>, so any other text, such as <c>word/document.xml</c>, returns
    /// <see langword="false"/>. Text that would name two different images also returns <see langword="false"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The first read of the relationships passes a reading limit, as for <see cref="GetImages"/>.</exception>
    /// <exception cref="InvalidOperationException">The document is stream-backed and another call on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed.</exception>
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
    /// The method writes as it reads. When it fails, <paramref name="destination"/> can hold part of the image: delete it, or copy to a
    /// buffer or a temporary location first when you need all or nothing. The method checks the size that the zip directory declares first,
    /// and counts the bytes it inflates as well, because a hostile package can declare any size.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="image"/> belongs to another document.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is 0 or negative.</exception>
    /// <exception cref="DocSightException">
    /// The image is larger than <paramref name="maxBytes"/> (<see cref="DocSightErrorKind.LimitExceeded"/>), or its entry is damaged
    /// (<see cref="DocSightErrorKind.InvalidPackage"/>).
    /// </exception>
    /// <exception cref="IOException">The package or <paramref name="destination"/> cannot be read or written.</exception>
    /// <exception cref="InvalidOperationException">The document is stream-backed and another call on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed.</exception>
    public long CopyImageTo(DocxImage image, Stream destination, long maxBytes = DefaultMaxImageBytes)
    {
        ValidateCopy(image, destination, maxBytes);
        EnterOperation();
        try
        {
            using Stream source = OpenImage(image, maxBytes);
            return ImageCopy.Copy(source, destination, maxBytes);
        }
        finally
        {
            ExitOperation();
        }
    }

    /// <summary>Copies the bytes of an image part to a stream, asynchronously.</summary>
    /// <param name="image">An image of this document.</param>
    /// <param name="destination">The stream that receives the bytes. The method leaves it open and does not flush it.</param>
    /// <param name="maxBytes">The most bytes to copy. The default is 16 MiB.</param>
    /// <param name="cancellationToken">A token that cancels the copy. DocSight checks it before each read and passes it to each write.</param>
    /// <returns>The number of bytes written.</returns>
    /// <remarks>
    /// The writes to <paramref name="destination"/> are asynchronous. The reads from a file-backed document run on the calling thread, because
    /// the file is open for synchronous reads. As for <see cref="CopyImageTo"/>, a failed copy can leave part of the image in
    /// <paramref name="destination"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="image"/> belongs to another document.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is 0 or negative.</exception>
    /// <exception cref="DocSightException">
    /// The image is larger than <paramref name="maxBytes"/> (<see cref="DocSightErrorKind.LimitExceeded"/>), or its entry is damaged
    /// (<see cref="DocSightErrorKind.InvalidPackage"/>).
    /// </exception>
    /// <exception cref="IOException">The package or <paramref name="destination"/> cannot be read or written.</exception>
    /// <exception cref="InvalidOperationException">The document is stream-backed and another call on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public async ValueTask<long> CopyImageToAsync(DocxImage image, Stream destination, long maxBytes = DefaultMaxImageBytes, CancellationToken cancellationToken = default)
    {
        ValidateCopy(image, destination, maxBytes);
        EnterOperation();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            Stream source = OpenImage(image, maxBytes);
            await using (source.ConfigureAwait(false))
            {
                return await ImageCopy.CopyAsync(source, destination, maxBytes, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    /// <summary>Closes the document. It disposes the stream that it opened for a path, and leaves a caller's stream open.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _package.Dispose();
    }

    /// <summary>Closes the document asynchronously. It disposes the stream that it opened for a path, and leaves a caller's stream open.</summary>
    /// <returns>A task that completes when the document is closed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _package.DisposeAsync().ConfigureAwait(false);
    }

    // The catalog reads relationships parts through the shared archive, so one thread builds it, also on a file-backed document.
    private ImageCatalog Catalog()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Volatile.Read(ref _catalog) is { } catalog)
        {
            return catalog;
        }

        EnterOperation();
        try
        {
            lock (_catalogLock)
            {
                if (_catalog is null)
                {
                    Volatile.Write(ref _catalog, ImageCatalog.Build(this, _package));
                }

                return _catalog;
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    private void ValidateCopy(DocxImage image, Stream destination, long maxBytes)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        if (!ReferenceEquals(image.Owner, this))
        {
            throw new ArgumentException("The image belongs to another DocxDocument.", nameof(image));
        }

        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    // The declared size is checked first only to refuse an honest large image without inflating it. Count enforces the limit on the bytes
    // that are actually inflated.
    private Stream OpenImage(DocxImage image, long maxBytes)
    {
        if (image.Entry.Length > maxBytes)
        {
            throw new DocSightException(DocSightErrorKind.LimitExceeded, $"The image is larger than the limit of {maxBytes} bytes.");
        }

        try
        {
            return _package.OpenEntry(image.Entry, image.EntryIndex);
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
        {
            throw ImageCopy.Damaged(ex);
        }
    }

    // A file-backed document reads each image through its own archive, so calls may overlap. A stream-backed document shares one archive,
    // which is not thread safe, so a second call while one runs fails at once instead of corrupting the read.
    private void EnterOperation()
    {
        if (_package.IsFileBacked)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            throw new InvalidOperationException("A stream-backed DocxDocument does not support concurrent calls. Open it from a file path, or call it from one thread at a time.");
        }
    }

    private void ExitOperation()
    {
        if (!_package.IsFileBacked)
        {
            Volatile.Write(ref _busy, 0);
        }
    }
}
