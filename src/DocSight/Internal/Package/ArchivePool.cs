using System.IO.Compression;
using Microsoft.Win32.SafeHandles;

namespace DocSight.Internal.Package;

/// <summary>
/// Lends the zip archives that the operations of a <see cref="DocxDocument"/> read: the archive that the document opened, and on a file-backed
/// document more archives over the same file, so that operations of any kind can run at the same time.
/// </summary>
/// <remarks>
/// <para>
/// The first operation gets the archive that the document opened, so opening a document and converting it reads the zip directory once. An
/// operation that starts while that archive is lent gets an idle archive, or a new one over a <see cref="FileHandleStream"/> of the same handle.
/// Positional reads never move a position that another archive uses, and the pool never opens the file again by its path.
/// </para>
/// <para>
/// Every rent of a file-backed document first checks that the file has the length it had at open. A new archive must then pass the zip
/// directory limits of the document before it reads its directory (<see cref="ZipDirectoryGuard"/>), and must have the zip directory of the
/// first one, entry for entry. Each check fails the rent with <see cref="IOException"/>, as a file that changed after the document opened.
/// </para>
/// <para>
/// A stream-backed document has only its first archive, so an operation that starts while it is lent throws
/// <see cref="InvalidOperationException"/>. The pool keeps at most four idle archives besides the first one. It does not own the first archive
/// or the handle.
/// </para>
/// </remarks>
internal sealed class ArchivePool : IDisposable
{
    private const int MaxIdleArchives = 4;

    private readonly DocxPackage _root;
    private readonly Stack<DocxPackage> _idle = new();
    private readonly Lock _lock = new();
    private readonly SafeFileHandle? _handle;
    private readonly long _length;
    private bool _rootIdle = true;
    private bool _disposed;

    /// <summary>Initializes a pool for the package that a document opened.</summary>
    /// <param name="root">The package. The caller owns it.</param>
    public ArchivePool(DocxPackage root)
    {
        _root = root;
        IsFileBacked = root.IsPositionalFile;

        // The handle is taken now, before any operation runs. The getter of a buffered FileStream drops its read buffer, so taking it while
        // the first operation reads through that stream would corrupt the read.
        _handle = IsFileBacked ? root.GetFileHandle() : null;
        _length = _handle is null ? 0 : RandomAccess.GetLength(_handle);
    }

    /// <summary>Tests whether the file of a file-backed document no longer has the length that it had when the document opened.</summary>
    /// <returns><see langword="true"/> when the length changed; <see langword="false"/> for a stream-backed document or a closed handle.</returns>
    public bool FileChanged()
    {
        if (_handle is null || _handle.IsClosed)
        {
            return false;
        }

        try
        {
            return RandomAccess.GetLength(_handle) != _length;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            return false;
        }
    }

    /// <summary>Gets a value indicating whether the pool can open more archives, so that operations can overlap.</summary>
    public bool IsFileBacked { get; }

    /// <summary>Lends a package over an archive that no other operation reads.</summary>
    /// <returns>The lease. Disposing it returns the archive.</returns>
    /// <exception cref="InvalidOperationException">The document is stream-backed and another operation holds its archive.</exception>
    /// <exception cref="IOException">The file no longer has the length or the zip directory that the document read.</exception>
    public ArchiveLease Rent()
    {
        ThrowIfFileChanged();
        if (TryTake() is { } lent)
        {
            return new ArchiveLease(this, lent);
        }

        var view = new FileHandleStream(_handle!);
        ZipArchive? zip = null;
        try
        {
            ZipDirectoryGuard.Check(view, _root.Limits);
            zip = new ZipArchive(view, ZipArchiveMode.Read, leaveOpen: false);
            return new ArchiveLease(this, Adopt(zip));
        }
        catch (Exception ex) when (ex is InvalidDataException or DocSightException || (ex is not OperationCanceledException && FileChanged()))
        {
            Discard(view, zip);
            throw Changed(ex);
        }
        catch
        {
            Discard(view, zip);
            throw;
        }
    }

    /// <inheritdoc cref="Rent"/>
    /// <param name="cancellationToken">A token that cancels the read of the zip directory of a new archive.</param>
    public async ValueTask<ArchiveLease> RentAsync(CancellationToken cancellationToken)
    {
        ThrowIfFileChanged();
        if (TryTake() is { } lent)
        {
            return new ArchiveLease(this, lent);
        }

        var view = new FileHandleStream(_handle!);
        ZipArchive? zip = null;
        try
        {
            ZipDirectoryGuard.Check(view, _root.Limits);
            zip = await ZipArchive.CreateAsync(view, ZipArchiveMode.Read, leaveOpen: false, entryNameEncoding: null, cancellationToken)
                .ConfigureAwait(false);
            return new ArchiveLease(this, Adopt(zip));
        }
        catch (Exception ex) when (ex is InvalidDataException or DocSightException || (ex is not OperationCanceledException && FileChanged()))
        {
            Discard(view, zip);
            throw Changed(ex);
        }
        catch
        {
            Discard(view, zip);
            throw;
        }
    }

    /// <summary>Disposes the idle archives. An archive that an operation holds is disposed when the operation returns it.</summary>
    public void Dispose()
    {
        DocxPackage[] idle;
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

        foreach (DocxPackage view in idle)
        {
            view.Archive.Dispose();
        }
    }

    internal void Return(DocxPackage package)
    {
        lock (_lock)
        {
            if (ReferenceEquals(package, _root))
            {
                _rootIdle = true;
                return;
            }

            if (!_disposed && _idle.Count < MaxIdleArchives)
            {
                _idle.Push(package);
                return;
            }
        }

        package.Archive.Dispose();
    }

    // Every operation starts with the length check, whichever archive it gets: an idle archive would read a changed file without noticing.
    private void ThrowIfFileChanged()
    {
        if (FileChanged())
        {
            throw Changed();
        }
    }

    /// <summary>The error for an operation that starts while another one holds the only archive of a stream-backed document.</summary>
    /// <returns>The exception to throw.</returns>
    public static InvalidOperationException Busy() =>
        new("A stream-backed DocxDocument does not support concurrent operations. Open it from a file path, or call it from one thread at a time.");

    /// <summary>The error for a file that changed after the document opened.</summary>
    /// <param name="inner">The failure that the change caused, if any.</param>
    /// <returns>The exception to throw.</returns>
    public static IOException Changed(Exception? inner = null) => new("The package file changed after the document was opened.", inner);

    // An archive disposes its stream. A stream without an archive is disposed on its own.
    private static void Discard(FileHandleStream view, ZipArchive? zip)
    {
        if (zip is null)
        {
            view.Dispose();
        }
        else
        {
            zip.Dispose();
        }
    }

    // The first archive when it is idle, else an idle archive. Null means that the caller opens a new archive over the handle.
    private DocxPackage? TryTake()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_rootIdle)
            {
                _rootIdle = false;
                return _root;
            }

            if (!IsFileBacked)
            {
                throw Busy();
            }

            if (_idle.TryPop(out DocxPackage? idle))
            {
                return idle;
            }

            return null;
        }
    }

    // A new archive must describe the same entries as the first one, so that a part name and an entry position mean the same entry in both.
    // The first archive read its directory when the document opened, and in read mode ZipArchive.Entries and the name, size and checksum
    // getters of an entry then only read fields (checked in the .NET 10 source), so this is safe while another operation reads that archive.
    private DocxPackage Adopt(ZipArchive zip)
    {
        var expected = _root.Archive.Entries;
        var actual = zip.Entries;
        if (actual.Count != expected.Count)
        {
            throw Changed();
        }

        for (int i = 0; i < actual.Count; i++)
        {
            if (!SameEntry(actual[i], expected[i]))
            {
                throw Changed();
            }
        }

        return _root.CreateView(zip);
    }

    /// <summary>Tests whether two entries have the same name, sizes and checksum.</summary>
    /// <param name="actual">The entry of one archive.</param>
    /// <param name="expected">The entry of another archive.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    internal static bool SameEntry(ZipArchiveEntry actual, ZipArchiveEntry expected) =>
        string.Equals(actual.FullName, expected.FullName, StringComparison.Ordinal)
        && actual.Length == expected.Length
        && actual.CompressedLength == expected.CompressedLength
        && actual.Crc32 == expected.Crc32;
}
