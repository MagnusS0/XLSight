using System.IO.Compression;
using Microsoft.Win32.SafeHandles;

namespace DocSight.Internal.Package;

/// <summary>
/// Zip archives over the file handle of a file-backed document, so that copies of images can run at the same time. Each archive reads through
/// its own <see cref="FileHandleStream"/> with positional reads, so no archive moves a position that another one uses. The pool never opens the
/// file again by its path, so it reads the file that the document opened, and a caller's <see cref="FileStream"/> with any sharing mode works.
/// </summary>
/// <remarks>
/// An archive is rented for one copy and goes back to the pool when the entry stream is disposed. The pool keeps at most four idle archives, so
/// later copies do not parse the zip directory again. The pool does not own the handle.
/// </remarks>
internal sealed class ImageArchivePool(SafeFileHandle handle) : IDisposable
{
    private const int MaxIdleArchives = 4;

    private readonly Stack<ZipArchive> _idle = new();
    private readonly Lock _lock = new();
    private bool _disposed;

    /// <summary>Opens the entry at a position of the zip directory, after checking that it is the entry that the document listed.</summary>
    /// <param name="expected">The entry of the document's own archive.</param>
    /// <param name="entryIndex">The position of <paramref name="expected"/> in the zip directory.</param>
    /// <returns>The inflating stream. Disposing it returns the archive to the pool.</returns>
    /// <exception cref="IOException">The file no longer holds the same entry at that position.</exception>
    /// <exception cref="InvalidDataException">The zip directory or the entry is damaged.</exception>
    public Stream Open(ZipArchiveEntry expected, int entryIndex)
    {
        ZipArchive zip = Rent();
        try
        {
            return new EntryStream(this, zip, Find(zip, expected, entryIndex).Open());
        }
        catch
        {
            // The archive goes back only when it is known to be good. One that failed may describe another file, or be damaged.
            zip.Dispose();
            throw;
        }
    }

    /// <inheritdoc cref="Open"/>
    /// <param name="expected">The entry of the document's own archive.</param>
    /// <param name="entryIndex">The position of <paramref name="expected"/> in the zip directory.</param>
    /// <param name="cancellationToken">A token that cancels the read of the zip directory and of the entry header.</param>
    public async ValueTask<Stream> OpenAsync(ZipArchiveEntry expected, int entryIndex, CancellationToken cancellationToken)
    {
        ZipArchive zip = await RentAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Stream entry = await Find(zip, expected, entryIndex).OpenAsync(cancellationToken).ConfigureAwait(false);
            return new EntryStream(this, zip, entry);
        }
        catch
        {
            await zip.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Disposes the idle archives. An archive that a copy still uses is disposed when the copy returns it.</summary>
    public void Dispose()
    {
        ZipArchive[] idle;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            idle = [.. _idle];
            _idle.Clear();
        }

        foreach (ZipArchive zip in idle)
        {
            zip.Dispose();
        }
    }

    // The position finds the entry exactly, also among names that differ only in case or in the slash. The name, the sizes and the checksum
    // confirm that the file still holds the entry that the document listed.
    private static ZipArchiveEntry Find(ZipArchive zip, ZipArchiveEntry expected, int entryIndex)
    {
        var entries = zip.Entries;
        if ((uint)entryIndex < (uint)entries.Count && entries[entryIndex] is var entry
            && string.Equals(entry.FullName, expected.FullName, StringComparison.Ordinal)
            && entry.Length == expected.Length
            && entry.CompressedLength == expected.CompressedLength
            && entry.Crc32 == expected.Crc32)
        {
            return entry;
        }

        throw new IOException("The package file changed after the document was opened.");
    }

    private ZipArchive Rent()
    {
        if (TryTakeIdle() is { } idle)
        {
            return idle;
        }

        var view = new FileHandleStream(handle);
        try
        {
            return new ZipArchive(view, ZipArchiveMode.Read, leaveOpen: false);
        }
        catch
        {
            view.Dispose();
            throw;
        }
    }

    private async ValueTask<ZipArchive> RentAsync(CancellationToken cancellationToken)
    {
        if (TryTakeIdle() is { } idle)
        {
            return idle;
        }

        var view = new FileHandleStream(handle);
        try
        {
            return await ZipArchive.CreateAsync(view, ZipArchiveMode.Read, leaveOpen: false, entryNameEncoding: null, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            await view.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private ZipArchive? TryTakeIdle()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _idle.TryPop(out ZipArchive? zip) ? zip : null;
        }
    }

    private void Return(ZipArchive zip)
    {
        lock (_lock)
        {
            if (!_disposed && _idle.Count < MaxIdleArchives)
            {
                _idle.Push(zip);
                return;
            }
        }

        zip.Dispose();
    }

    // The entry stream of a rented archive. Disposing it disposes the entry stream and returns the archive.
    private sealed class EntryStream(ImageArchivePool pool, ZipArchive zip, Stream inner) : Stream
    {
        private bool _disposed;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override int Read(Span<byte> buffer) => inner.Read(buffer);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask DisposeAsync()
        {
            if (!_disposed)
            {
                _disposed = true;
                await inner.DisposeAsync().ConfigureAwait(false);
                pool.Return(zip);
            }

            await base.DisposeAsync().ConfigureAwait(false);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                inner.Dispose();
                pool.Return(zip);
            }

            base.Dispose(disposing);
        }
    }
}
