using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using PptSight.Internal;
using PptSight.Internal.Package;
using Sight.Common.Images;

namespace PptSight;

public sealed partial class PptxDocument
{
    private const long DefaultMaxImageBytes = 16L * 1024 * 1024;

    // The owner of the images of this presentation. An image keeps this token, not the presentation.
    private readonly object _imageOwner = new();
    private readonly Lock _catalogLock = new();
    private ImageCatalog? _catalog;

    /// <summary>Gets the images that the slides and the notes pages of the presentation reference.</summary>
    /// <returns>
    /// The images, each part once, in a read-only list. The slide parts come in presentation order, each followed by its notes page. Within a
    /// part the images keep the order of its relationships. The first call reads the relationships parts, never the slide text, and later
    /// calls return the same list. A first call that throws keeps no list, so the next call reads again.
    /// </returns>
    /// <remarks>
    /// <para>
    /// An image is listed when an internal image relationship of a slide or of its notes page names a part that the package holds, whatever
    /// options a conversion uses. This is the rule by which a conversion writes a picture destination
    /// (<see href="https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-markdown.md#ps-img-03">PS-IMG-03</see>), so every
    /// <c>![alt](part)</c> that a conversion writes names an image of this list: pictures, picture fills and the preview pictures of embedded
    /// objects. A part whose name ends in <c>.xml</c> or <c>.rels</c> is never listed. Media files (video and audio) are not images and are not
    /// listed, although a conversion links them.
    /// </para>
    /// <para>
    /// The list is a superset of the destinations in any one Markdown output. It also holds images that no shape uses, decorative images,
    /// the posters of media, the pictures of hidden slides and of slides that a <see cref="SlideRange"/> leaves out, notes pictures when a
    /// conversion leaves out the notes, and the SVG part next to the PNG that the Markdown names. Pictures of slide layouts and slide masters
    /// are not listed: a conversion never writes them.
    /// </para>
    /// <para>
    /// The relationships parts share the inflate budget of a conversion. A slide or notes page whose relationships part passes a reading
    /// limit, or comes after the budget ends, is left out of the list, so the list does not fail where a conversion succeeds.
    /// </para>
    /// <para>
    /// Building the list is an operation: on a stream-backed presentation it fails while another operation runs. Reading the built list is
    /// not, so it works beside any operation.
    /// </para>
    /// </remarks>
    /// <exception cref="IOException">The package cannot be read, or the file of a file-backed presentation changed after it was opened.</exception>
    /// <exception cref="InvalidOperationException">The list is not built yet, the presentation is stream-backed, and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The presentation is disposed, or was disposed while the operation ran.</exception>
    public IReadOnlyList<PptxImage> GetImages() => Catalog().Images;

    /// <summary>Finds the image that a destination in the Markdown names.</summary>
    /// <param name="path">
    /// A part name, such as <c>ppt/media/image1.png</c>, or the destination exactly as a conversion writes it without
    /// <see cref="PptxMarkdownOptions.ImageBaseUrl"/>, such as <c>&lt;ppt/media/my image.png&gt;</c>. Remove the base URL first, and pass
    /// the rest unchanged.
    /// </param>
    /// <param name="image">The image, when the method returns <see langword="true"/>.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="path"/> names an image of <see cref="GetImages"/>. The comparison is ordinal. The method
    /// does not decode escapes, resolve <c>..</c> or remove a leading <c>/</c>, so any other text, such as <c>ppt/presentation.xml</c>, returns
    /// <see langword="false"/>. Text that would name two different images also returns <see langword="false"/>, and so does every name of an
    /// image whose part name two zip entries share.
    /// </returns>
    /// <remarks>
    /// <see langword="true"/> proves only that the part is the target of an image relationship of this package. The presentation chooses its
    /// relationships, its part names and the bytes of its parts, so treat the bytes as untrusted.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="IOException">The package cannot be read, or the file of a file-backed presentation changed after it was opened.</exception>
    /// <exception cref="InvalidOperationException">The list is not built yet, the presentation is stream-backed, and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The presentation is disposed, or was disposed while the operation ran.</exception>
    public bool TryGetImage(string path, [NotNullWhen(true)] out PptxImage? image)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Catalog().TryGet(path, out image);
    }

    /// <summary>Copies the bytes of an image part to a stream.</summary>
    /// <param name="image">An image of this presentation.</param>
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
    /// <exception cref="ArgumentException"><paramref name="image"/> belongs to another presentation.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is 0 or negative.</exception>
    /// <exception cref="PptSightException">
    /// The image is larger than <paramref name="maxBytes"/> (<see cref="PptSightErrorKind.LimitExceeded"/>), or its entry is damaged or does
    /// not match its size or checksum in the zip directory (<see cref="PptSightErrorKind.InvalidPackage"/>).
    /// </exception>
    /// <exception cref="IOException">
    /// The package or <paramref name="destination"/> cannot be read or written, or the file of a file-backed presentation changed after it was opened.
    /// </exception>
    /// <exception cref="InvalidOperationException">The presentation is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The presentation is disposed, or was disposed while the operation ran.</exception>
    public long CopyImageTo(PptxImage image, Stream destination, long maxBytes = DefaultMaxImageBytes)
    {
        ValidateCopy(image, destination, maxBytes);
        using ArchiveLease lease = Rent();
        using ImageReadStream source = OpenImage(lease.Package, image);
        return ImageCopy.Copy(source, destination, maxBytes, image.Length, image.Crc32);
    }

    /// <summary>Copies the bytes of an image part to a stream, asynchronously.</summary>
    /// <param name="image">An image of this presentation.</param>
    /// <param name="destination">The stream that receives the bytes. The method leaves it open and does not flush it.</param>
    /// <param name="maxBytes">The most bytes to copy. The default is 16 MiB.</param>
    /// <param name="cancellationToken">
    /// A token that cancels the copy. PptSight checks it before each read and passes it to the read of the end record of a new zip directory,
    /// to the open of the entry, to each read of the package and to each write to <paramref name="destination"/>. The entries of a new zip
    /// directory are read synchronously, and the token does not interrupt that step. Inflating the bytes of one read is synchronous.
    /// </param>
    /// <returns>The number of bytes written.</returns>
    /// <remarks>
    /// The reads and the writes are asynchronous. The checks are those of <see cref="CopyImageTo"/>, and as there, a failed or canceled copy can
    /// leave part of the image in <paramref name="destination"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="image"/> belongs to another presentation.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is 0 or negative.</exception>
    /// <exception cref="PptSightException">
    /// The image is larger than <paramref name="maxBytes"/> (<see cref="PptSightErrorKind.LimitExceeded"/>), or its entry is damaged or does
    /// not match its size or checksum in the zip directory (<see cref="PptSightErrorKind.InvalidPackage"/>).
    /// </exception>
    /// <exception cref="IOException">
    /// The package or <paramref name="destination"/> cannot be read or written, or the file of a file-backed presentation changed after it was opened.
    /// </exception>
    /// <exception cref="InvalidOperationException">The presentation is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The presentation is disposed, or was disposed while the operation ran.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public async ValueTask<long> CopyImageToAsync(PptxImage image, Stream destination, long maxBytes = DefaultMaxImageBytes, CancellationToken cancellationToken = default)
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


    // The built catalog is immutable, so reading it needs no archive. Building it is an operation: a file-backed presentation builds it once while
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


    // A read of an image entry fails with exceptions of System.IO.Compression or of the stream, not with PptSightException, so any failure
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


    private void ValidateCopy(PptxImage image, Stream destination, long maxBytes)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        if (!ReferenceEquals(image.Owner, _imageOwner))
        {
            throw new ArgumentException("The image belongs to another PptxDocument.", nameof(image));
        }

        ObjectDisposedException.ThrowIf(IsDisposed, this);

        // Refuses an image whose declared size passes the cap without inflating it. ImageCopy also counts the bytes it reads, and checks the
        // size and the checksum after the last byte.
        if (image.Length > maxBytes)
        {
            throw new PptSightException(PptSightErrorKind.LimitExceeded, $"The image is larger than the limit of {maxBytes} bytes.");
        }
    }

    // The entry stream reads through an ImageReadStream, so that a read that Dispose or a changed file interrupts reports that cause.
    private ImageReadStream OpenImage(PptxPackage package, PptxImage image)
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

    private async ValueTask<ImageReadStream> OpenImageAsync(PptxPackage package, PptxImage image, CancellationToken cancellationToken)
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
    private static ZipArchiveEntry FindFittingEntry(PptxPackage package, PptxImage image) =>
        FindEntry(package, image) is var entry && package.EntryFits(entry)
            ? entry
            : throw new InvalidDataException("The compressed size of the image is larger than the package.");

    // The position finds the entry exactly, also among names that differ only in case or in the slash. The name, the sizes and the checksum
    // confirm that the archive holds the entry that the presentation listed.

    private static ZipArchiveEntry FindEntry(PptxPackage package, PptxImage image)
    {
        var entries = package.Archive.Entries;
        return (uint)image.EntryIndex < (uint)entries.Count && entries[image.EntryIndex] is var entry && image.Names(entry)
            ? entry
            : throw new IOException("The package file changed after the presentation was opened.");
    }

    /// <summary>
    /// The entry stream of an image during a copy. A read that fails or ends early because the presentation was disposed or its file changed length
    /// throws <see cref="ObjectDisposedException"/> or the <see cref="IOException"/> of a changed file. The copy writes to the caller's
    /// destination outside this stream, so the exceptions of the destination keep their type.
    /// </summary>
    private sealed class ImageReadStream(Stream inner, PptxDocument owner) : Stream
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
