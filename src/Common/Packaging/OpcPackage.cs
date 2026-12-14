using System.IO.Compression;

namespace Sight.Common.Packaging;

/// <summary>
/// A read-only Open Packaging Conventions (zip) package, such as an .xlsx or .docx file.
/// </summary>
/// <remarks>
/// <para>
/// Entry lookup treats <c>\</c> as <c>/</c> and tries an exact match first. It then falls back to
/// a case-insensitive scan, because OPC compares part names without regard to case.
/// </para>
/// <para>
/// Concurrency: fresh entry streams are safe to read concurrently only when
/// <see cref="IsFileBacked"/> is <see langword="true"/>. Each fresh stream then reads through its
/// own archive over its own file handle. Otherwise all reads share one archive, which is not
/// thread-safe, so callers must read one entry at a time.
/// </para>
/// </remarks>
internal sealed class OpcPackage : IDisposable, IAsyncDisposable
{
    private const int MaxPooledArchives = 4;
    private bool _disposed;

    private OpcPackage(SeekableBacking backing, ZipArchive archive)
    {
        _backing = backing;
        _archive = archive;
    }

    private readonly SeekableBacking _backing;
    private readonly ZipArchive _archive;

    // Fresh archives avoid sharing entry streams across concurrent scans. Reusing an idle
    // archive avoids reparsing the ZIP central directory for every fresh entry open.
    private readonly Stack<ZipArchive> _archivePool = new();
    private readonly Lock _poolLock = new();

    internal int PooledArchiveCount
    {
        get
        {
            lock (_poolLock)
            {
                return _archivePool.Count;
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the package reads from a <see cref="FileStream"/>, which
    /// makes concurrent entry reads safe. Fresh archives reopen the file by its path, so they
    /// read whatever file is at that path when they open.
    /// </summary>
    public bool IsFileBacked => _backing.Stream is FileStream;

    public IReadOnlyList<ZipArchiveEntry> Entries
    {
        get
        {
            ThrowIfDisposed();
            return _archive.Entries;
        }
    }

    public static OpcPackage Open(Stream input, bool ownsStream = false)
    {
        SeekableBacking backing = SeekableBacking.Create(input, takeOwnership: ownsStream);
        try
        {
            var archive = new ZipArchive(backing.Stream, ZipArchiveMode.Read, leaveOpen: true);
            return new OpcPackage(backing, archive);
        }
        catch
        {
            backing.Dispose();
            throw;
        }
    }

    public static async ValueTask<OpcPackage> OpenAsync(
        Stream input,
        bool ownsStream = false,
        CancellationToken cancellationToken = default)
    {
        SeekableBacking backing = await SeekableBacking.CreateAsync(input, takeOwnership: ownsStream, cancellationToken).ConfigureAwait(false);
        try
        {
            ZipArchive archive = await ZipArchive.CreateAsync(
                backing.Stream,
                ZipArchiveMode.Read,
                leaveOpen: true,
                entryNameEncoding: null,
                cancellationToken).ConfigureAwait(false);

            return new OpcPackage(backing, archive);
        }
        catch
        {
            await backing.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public ZipArchiveEntry? GetEntry(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ThrowIfDisposed();

        return FindEntry(_archive, path);
    }

    /// <summary>
    /// Opens an entry stream, preferring a fresh independent archive for concurrent access.
    /// Returns null when the entry does not exist.
    /// </summary>
    internal Stream? TryOpenEntryBuffered(string path)
    {
        ThrowIfDisposed();

        Stream? fresh = TryOpenFreshEntry(path);
        if (fresh is not null)
        {
            return fresh;
        }

        return GetEntry(path)?.OpenBuffered();
    }

    /// <summary>Builds the OPC relationships path for a given part path.</summary>
    internal static string BuildRelationshipsPath(string ownerPath)
    {
        int slash = ownerPath.LastIndexOf('/');
        string directory = slash >= 0 ? ownerPath[..slash] : string.Empty;
        string fileName = slash >= 0 ? ownerPath[(slash + 1)..] : ownerPath;
        return string.IsNullOrEmpty(directory)
            ? $"_rels/{fileName}.rels"
            : $"{directory}/_rels/{fileName}.rels";
    }

    /// <summary>
    /// Opens a fresh, independent <see cref="ZipArchive"/> for a single entry.
    /// Safe to call concurrently when <see cref="IsFileBacked"/> is true.
    /// Returns null if no file path is available or the entry is not found.
    /// </summary>
    internal Stream? TryOpenFreshEntry(string entryPath) =>
        TryOpenFreshEntryCore(entryPath, addBuffer: true);

    internal Stream? TryOpenFreshEntryUnbuffered(string entryPath) =>
        TryOpenFreshEntryCore(entryPath, addBuffer: false);

    /// <summary>
    /// Opens the entry at a position of the zip directory through a fresh, independent <see cref="ZipArchive"/>, without a buffer.
    /// The position identifies the entry exactly, also when several entries have names that differ only in case or in <c>\</c> and <c>/</c>.
    /// Safe to call concurrently when <see cref="IsFileBacked"/> is true. Returns null when the package is not file-backed.
    /// </summary>
    /// <param name="entryIndex">The position of the entry in <see cref="Entries"/>.</param>
    /// <param name="expectedName">The full name of the entry at that position, which detects a file that changed at its path.</param>
    /// <exception cref="IOException">The file at the path no longer has that entry at that position.</exception>
    internal Stream? TryOpenFreshEntryAt(int entryIndex, string expectedName)
    {
        ThrowIfDisposed();

        if (_backing.Stream is not FileStream backingFs)
        {
            return null;
        }

        ZipArchive zip = RentArchive(backingFs.Name);
        var entries = zip.Entries;
        if ((uint)entryIndex >= (uint)entries.Count || !string.Equals(entries[entryIndex].FullName, expectedName, StringComparison.Ordinal))
        {
            // The archive describes another file, so it must not go back to the pool.
            zip.Dispose();
            throw new IOException("The package file changed after it was opened.");
        }

        return OpenOwned(zip, entries[entryIndex], addBuffer: false);
    }

    private OwnedEntryStream? TryOpenFreshEntryCore(string entryPath, bool addBuffer)
    {
        ThrowIfDisposed();

        if (_backing.Stream is not FileStream backingFs)
        {
            return null;
        }

        ZipArchive zip = RentArchive(backingFs.Name);

        var entry = FindEntry(zip, entryPath);

        if (entry is null)
        {
            ReturnArchive(zip);
            return null;
        }

        return OpenOwned(zip, entry, addBuffer);
    }

    // Opens an entry of a rented archive. The archive goes back to the pool when the stream is disposed, or here when the open fails.
    private OwnedEntryStream OpenOwned(ZipArchive zip, ZipArchiveEntry entry, bool addBuffer)
    {
        Stream? raw = null;
        try
        {
            raw = entry.Open();
            // Callers that read through their own pooled buffer pass addBuffer=false, which avoids
            // a second buffer of up to 64 KB per open entry.
            Stream inner = addBuffer ? new BufferedStream(raw, ZipEntryExtensions.ReadBufferSize(entry)) : raw;
            // RentArchive opens the file for synchronous I/O, so async reads would only move the
            // same blocking read onto a thread-pool thread.
            var owned = new OwnedEntryStream(
                inner,
                new PooledArchiveHandle(this, zip),
                completeAsyncReadsSynchronously: true);
            raw = null;
            return owned;
        }
        catch
        {
            try
            {
                raw?.Dispose();
            }
            finally
            {
                ReturnArchive(zip);
            }

            throw;
        }
    }

    private ZipArchive RentArchive(string path)
    {
        lock (_poolLock)
        {
            if (_archivePool.TryPop(out ZipArchive? pooled))
            {
                return pooled;
            }
        }

        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                                bufferSize: 4096, useAsync: false);
        return new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);
    }

    private void ReturnArchive(ZipArchive archive)
    {
        lock (_poolLock)
        {
            if (!_disposed && _archivePool.Count < MaxPooledArchives)
            {
                _archivePool.Push(archive);
                return;
            }
        }

        // The package was disposed while this archive was on loan, or the idle pool is full.
        archive.Dispose();
    }

    private sealed class PooledArchiveHandle(OpcPackage package, ZipArchive archive) : IDisposable, IAsyncDisposable
    {
        public void Dispose() => package.ReturnArchive(archive);

        public ValueTask DisposeAsync()
        {
            package.ReturnArchive(archive);
            return ValueTask.CompletedTask;
        }
    }

    private static ZipArchiveEntry? FindEntry(ZipArchive archive, string path)
    {
        string normalizedPath = path.Replace('\\', '/');
        return archive.GetEntry(normalizedPath)
            ?? archive.GetEntry(path)
            ?? archive.Entries.FirstOrDefault(entry =>
                // Names of different lengths never match, so only a name of the right length is normalized and allocates.
                entry.FullName.Length == normalizedPath.Length
                && string.Equals(
                    entry.FullName.Replace('\\', '/'),
                    normalizedPath,
                    StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        ZipArchive[] pooled;
        lock (_poolLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            pooled = [.. _archivePool];
            _archivePool.Clear();
        }

        foreach (ZipArchive archive in pooled)
        {
            archive.Dispose();
        }

        _archive.Dispose();
        _backing.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        ZipArchive[] pooled;
        lock (_poolLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            pooled = [.. _archivePool];
            _archivePool.Clear();
        }

        foreach (ZipArchive archive in pooled)
        {
            await archive.DisposeAsync().ConfigureAwait(false);
        }

        await _archive.DisposeAsync().ConfigureAwait(false);
        await _backing.DisposeAsync().ConfigureAwait(false);
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
