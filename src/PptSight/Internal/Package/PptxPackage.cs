using System.IO.Compression;
using Microsoft.Win32.SafeHandles;
using Sight.Common;
using Sight.Common.Archives;
using Sight.Common.Images;
using Sight.Common.Markdown;
using Sight.Common.Office;
using Sight.Common.Packaging;

namespace PptSight.Internal.Package;

/// <summary>
/// An open PowerPoint package. It finds the presentation part, reads the slide list, opens part streams with the
/// reading limits applied, and reads relationship parts.
/// </summary>
/// <remarks>
/// <para>
/// Opening fails with <see cref="PptSightException"/> when the input is not a usable PowerPoint package:
/// <see cref="PptSightErrorKind.Encrypted"/> for a password-protected file,
/// <see cref="PptSightErrorKind.InvalidPackage"/> for anything else that is not a presentation, and
/// <see cref="PptSightErrorKind.LimitExceeded"/> when the package passes a limit.
/// </para>
/// <para>
/// The package finds the main part through the <c>officeDocument</c> relationship in <c>_rels/.rels</c>, and falls back to
/// <c>ppt/presentation.xml</c> when that relationship is absent or its target does not exist. It does not read
/// <c>[Content_Types].xml</c>: the root element of the main part must be <c>presentation</c> in the PresentationML
/// namespace (Transitional or Strict), which accepts every variant (.pptx, .pptm, .potx, .potm, .ppsx, .ppsm) and rejects
/// Word and Excel packages.
/// </para>
/// <para>
/// All reads of a package share one zip archive, so callers read one part at a time. <see cref="CreateView"/> gives another
/// archive of the same file its own package. The package disposes a stream that it opened itself, such as a file stream for
/// a path, and leaves a caller's stream open.
/// </para>
/// </remarks>
internal sealed class PptxPackage : IDisposable, IAsyncDisposable, IPooledPackage<PptxPackage>
{
    private const string FallbackMainPartPath = "ppt/presentation.xml";
    private const string PackageRelationshipsPath = "_rels/.rels";

    private readonly ZipParts _package;
    private readonly Stream? _ownedStream;
    private readonly long _archiveLength;

    // The stream that the package reads, or null for a view, which reads an archive that another package or a pool owns.
    private readonly Stream? _source;

    private PptxPackage(ZipParts package, Stream? source, Stream? ownedStream, long archiveLength, PptxLimits limits, string mainPartPath, PresentationIndex? presentation)
    {
        _package = package;
        _archiveLength = archiveLength;
        _ownedStream = ownedStream;
        Limits = limits;
        MainPartPath = mainPartPath;
        _source = source;
        Presentation = presentation!;
    }

    /// <summary>Gets the part name of the presentation part, without a leading slash.</summary>
    public string MainPartPath { get; }

    public PptxLimits Limits { get; }

    /// <summary>Gets the slide list and the sections, which the open read from the presentation part.</summary>
    public PresentationIndex Presentation { get; private set; }

    /// <summary>Opens the package at <paramref name="path"/>.</summary>
    /// <param name="path">The path of a .pptx file.</param>
    /// <param name="limits">The reading limits. <see langword="null"/> selects <see cref="PptxLimits.Default"/>.</param>
    /// <returns>The open package. The caller disposes it, which closes the file.</returns>
    /// <exception cref="PptSightException">The file is not a usable PowerPoint package.</exception>
    public static PptxPackage Open(string path, PptxLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(path);

        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            return Open(file, ownedStream: file, limits);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>Opens the package in a seekable stream.</summary>
    /// <param name="stream">A seekable stream with the .pptx bytes. The caller keeps ownership.</param>
    /// <param name="limits">The reading limits. <see langword="null"/> selects <see cref="PptxLimits.Default"/>.</param>
    /// <returns>The open package. Keep <paramref name="stream"/> open until the package is disposed.</returns>
    /// <exception cref="InvalidOperationException">The stream is not seekable.</exception>
    /// <exception cref="PptSightException">The stream is not a usable PowerPoint package.</exception>
    public static PptxPackage Open(Stream stream, PptxLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return Open(stream, ownedStream: null, limits);
    }

    /// <summary>Opens the package at <paramref name="path"/> asynchronously.</summary>
    /// <param name="path">The path of a .pptx file.</param>
    /// <param name="limits">The reading limits. <see langword="null"/> selects <see cref="PptxLimits.Default"/>.</param>
    /// <param name="cancellationToken">A token that cancels the open.</param>
    /// <returns>The open package. The caller disposes it, which closes the file.</returns>
    /// <exception cref="PptSightException">The file is not a usable PowerPoint package.</exception>
    public static async ValueTask<PptxPackage> OpenAsync(string path, PptxLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);

        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            return await OpenAsync(file, ownedStream: file, limits, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await file.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Opens the package in a stream asynchronously.</summary>
    /// <param name="stream">The .pptx bytes. A stream that is not seekable is copied into memory. The caller keeps ownership.</param>
    /// <param name="limits">The reading limits. <see langword="null"/> selects <see cref="PptxLimits.Default"/>.</param>
    /// <param name="cancellationToken">A token that cancels the open.</param>
    /// <returns>The open package. Keep <paramref name="stream"/> open until the package is disposed.</returns>
    /// <exception cref="PptSightException">The stream is not a usable PowerPoint package.</exception>
    public static async ValueTask<PptxPackage> OpenAsync(Stream stream, PptxLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (stream.CanSeek)
        {
            return await OpenAsync(stream, ownedStream: null, limits, cancellationToken).ConfigureAwait(false);
        }

        limits ??= PptxLimits.Default;
        var copy = new MemoryStream();
        try
        {
            await CopyWithinLimitAsync(stream, copy, limits.MaxBufferedInputBytes, cancellationToken).ConfigureAwait(false);
            return await OpenAsync(copy, ownedStream: copy, limits, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await copy.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    // Copies at most maxBytes. The copy stops at the first byte past the limit. The MemoryStream doubles its buffer as it grows, so the copy can
    // hold up to twice the bytes that it has read.
    private static async ValueTask CopyWithinLimitAsync(Stream source, MemoryStream destination, long maxBytes, CancellationToken cancellationToken)
    {
        byte[] chunk = System.Buffers.ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            int read;
            while ((read = await source.ReadAsync(chunk.AsMemory(0, 81920), cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (destination.Length + read > maxBytes)
                {
                    throw new PptSightException(
                        PptSightErrorKind.LimitExceeded,
                        $"The input stream cannot seek and is larger than {maxBytes} bytes, the most that PptSight copies into memory. Pass a seekable stream or a file path.");
                }

                destination.Write(chunk, 0, read);
            }
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    /// <summary>Opens a part for reading as XML.</summary>
    /// <param name="path">The part name, without a leading slash.</param>
    /// <param name="maxBytes">The most inflated bytes of the part.</param>
    /// <param name="budget">The inflate budget that the part charges.</param>
    /// <returns>The part, or <see langword="null"/> when the package has no such part. The caller disposes it.</returns>
    /// <exception cref="PptSightException">The part is damaged or exceeds a limit.</exception>
    public XmlPart? OpenPart(string path, long maxBytes, InflateBudget budget) => OpenPart(_package, _archiveLength, path, maxBytes, Limits, budget);

    /// <summary>Opens the zip entry at a position of the directory for reading as XML.</summary>
    /// <param name="entryIndex">The position, from <see cref="SlideEntry.EntryIndex"/>.</param>
    /// <param name="maxBytes">The most inflated bytes of the part.</param>
    /// <param name="budget">The inflate budget that the part charges.</param>
    /// <returns>The part. The caller disposes it.</returns>
    /// <exception cref="PptSightException">The part is damaged or exceeds a limit.</exception>
    public XmlPart OpenEntry(int entryIndex, long maxBytes, InflateBudget budget)
    {
        ZipArchiveEntry entry = _package.Entries[entryIndex];
        return OpenPart(entry, _archiveLength, entry.FullName, maxBytes, Limits, budget);
    }

    /// <summary>Gets a value indicating whether the package reads a seekable <see cref="FileStream"/>: the one that it opened for a path, or a caller's.</summary>
    /// <remarks>
    /// Only <see cref="FileStream"/> itself qualifies, never a subclass. A subclass can show a logical view through <see cref="Stream.Read(byte[], int, int)"/>
    /// and <see cref="Stream.Seek"/>, such as a window into a larger file, which positional reads of the handle would bypass.
    /// </remarks>
    public bool IsPositionalFile => _source is { CanRead: true, CanSeek: true } file && file.GetType() == typeof(FileStream);

    /// <summary>Gets the handle of the file that the package reads, when <see cref="IsPositionalFile"/> is <see langword="true"/>.</summary>
    /// <remarks>
    /// Reading <see cref="FileStream.SafeFileHandle"/> drops the read buffer of the stream and moves the position of the handle to the
    /// position of the stream. Call it only while no read of the package runs.
    /// </remarks>
    public SafeFileHandle GetFileHandle() =>
        IsPositionalFile ? ((FileStream)_source!).SafeFileHandle : throw new InvalidOperationException("The package does not read a file.");

    /// <summary>Gets the zip archive that the package reads.</summary>
    public ZipArchive Archive => _package.Archive;

    /// <inheritdoc/>
    static string IPooledPackage<PptxPackage>.ConcurrencyMessage =>
        "A stream-backed PptxDocument does not support concurrent operations. Open it from a file path, or call it from one thread at a time.";

    /// <inheritdoc/>
    static bool IPooledPackage<PptxPackage>.IsProductException(Exception exception) => exception is PptSightException;

    /// <inheritdoc/>
    void IPooledPackage<PptxPackage>.CheckDirectory(Stream stream) => ZipDirectoryGuard.Check(stream, Limits);

    /// <summary>
    /// Creates a package that reads another archive of the same file, with the main part, the slide list and the limits of this
    /// package. Nothing is read: the archive must have the zip directory of this package. Disposing the view does nothing, and the
    /// caller keeps ownership of the archive.
    /// </summary>
    /// <param name="archive">An archive over the same bytes.</param>
    /// <returns>The view.</returns>
    public PptxPackage CreateView(ZipArchive archive) =>
        new(new ZipParts(archive, _package.Names), source: null, ownedStream: null, _archiveLength, Limits, MainPartPath, Presentation);

    /// <summary>Finds the position of the zip entry of a part.</summary>
    /// <param name="path">The part name, without a leading slash.</param>
    /// <returns>The position in the zip directory, or -1 when the package has no such part.</returns>
    public int IndexOfEntry(string path)
    {
        return _package.Names.IndexOf(_package.Archive, path);
    }

    /// <summary>
    /// Finds the zip entry that an internal image relationship names, by the rule with which a conversion writes a picture destination (PS-IMG-03).
    /// </summary>
    /// <param name="ownerPartPath">The part name of the owner of the relationship.</param>
    /// <param name="relationship">The relationship.</param>
    /// <returns>The position of the entry in the zip directory, or -1 when the relationship names no usable image part.</returns>
    public int ResolveImagePart(string ownerPartPath, in Relationship relationship) =>
        relationship.Kind != RelationshipKind.Image || relationship.IsExternal ? -1 : ResolveImagePart(ownerPartPath, relationship.Target);

    /// <summary>
    /// Finds the zip entry that a relationship target names, by the rule with which a conversion writes the destination of a picture or a media
    /// file (PS-IMG-03): the target resolved against the owner part, the entry found without regard to case, and a name that is not an XML or
    /// relationships part, has no colon, and fits the destination limit after <paramref name="prefixBytes"/> bytes of base URL.
    /// </summary>
    /// <param name="ownerPartPath">The part name of the owner of the relationship.</param>
    /// <param name="target">The target of the relationship, as UTF-8.</param>
    /// <param name="prefixBytes">The length of the base URL that the destination starts with.</param>
    /// <returns>The position of the entry in the zip directory, or -1 when the target names no usable part.</returns>
    public int ResolveImagePart(string ownerPartPath, ReadOnlySpan<byte> target, int prefixBytes = 0)
    {
        if (PartPath.Resolve(ownerPartPath, System.Text.Encoding.UTF8.GetString(target)) is not { } path)
        {
            return -1;
        }

        int index = IndexOfEntry(path);
        if (index < 0)
        {
            return -1;
        }

        string name = ImagePartNames.Of(Archive.Entries[index]);
        bool isXmlPart = name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
        return isXmlPart || name.Contains(':', StringComparison.Ordinal) || prefixBytes + System.Text.Encoding.UTF8.GetByteCount(name) > InlineBuffer.MaxDestinationBytes
            ? -1
            : index;
    }

    /// <summary>Reads the relationships of a part.</summary>
    /// <param name="ownerPartPath">The part name of the owner of the relationships.</param>
    /// <param name="budget">The inflate budget that the relationships part charges.</param>
    /// <returns>
    /// The table. It is empty when the owner has no relationships part. A damaged relationships part gives an empty table with
    /// <see cref="RelationshipTable.IsIncomplete"/> set, because the slide can still be read without its relationships.
    /// </returns>
    /// <exception cref="PptSightException">The part exceeds a limit.</exception>
    public RelationshipTable ReadRelationships(string ownerPartPath, InflateBudget budget) =>
        ReadRelationshipsPart(_package, _archiveLength, OpcPackage.BuildRelationshipsPath(ownerPartPath), Limits, budget);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_source is null)
        {
            return;
        }

        _package.Archive.Dispose();
        _ownedStream?.Dispose();
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_source is null)
        {
            return;
        }

        await _package.Archive.DisposeAsync().ConfigureAwait(false);
        if (_ownedStream is not null)
        {
            await _ownedStream.DisposeAsync().ConfigureAwait(false);
        }
    }

    // A file stream reports its length with a system call, and the zip archive asks for it each time that it opens an entry.
    private static Stream ArchiveStream(Stream stream) =>
        stream is { CanRead: true, CanSeek: true } && stream.GetType() == typeof(FileStream) ? new FixedLengthStream(stream) : stream;

    private static PptxPackage Open(Stream stream, Stream? ownedStream, PptxLimits? limits)
    {
        limits ??= PptxLimits.Default;

        ZipArchive archive;
        try
        {
            if (!stream.CanSeek)
            {
                throw CommonThrow.NonSeekableStream();
            }

            ZipDirectoryGuard.Check(stream, limits);
            archive = new ZipArchive(ArchiveStream(stream), ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException ex)
        {
            throw ClassifyNonZip(stream, ex);
        }

        return Finish(new ZipParts(archive, new PartNameIndex()), stream, ownedStream, limits);
    }

    private static async ValueTask<PptxPackage> OpenAsync(Stream stream, Stream? ownedStream, PptxLimits? limits, CancellationToken cancellationToken)
    {
        limits ??= PptxLimits.Default;

        ZipArchive archive;
        try
        {
            // OpenAsync(Stream) copies a stream that cannot seek into memory first.
            ZipDirectoryGuard.Check(stream, limits);
            archive = await ZipArchive.CreateAsync(ArchiveStream(stream), ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: null, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidDataException ex)
        {
            throw ClassifyNonZip(stream, ex);
        }

        return Finish(new ZipParts(archive, new PartNameIndex()), stream, ownedStream, limits);
    }

    // Disposes the package when no usable presentation exists, so a failed open leaks nothing.
    private static PptxPackage Finish(ZipParts package, Stream source, Stream? ownedStream, PptxLimits limits)
    {
        try
        {
            var budget = new InflateBudget(limits.MaxInflateBytes);
            long archiveLength = source.Length;
            string mainPartPath = FindMainPart(package, archiveLength, limits, budget);
            var result = new PptxPackage(package, source, ownedStream, archiveLength, limits, mainPartPath, presentation: null);
            result.Presentation = PresentationReader.Read(result, budget);
            return result;
        }
        catch (InvalidDataException ex)
        {
            // ZipArchive reads parts of the central directory on first lookup, so a damaged directory can fail here.
            package.Archive.Dispose();
            throw new PptSightException(PptSightErrorKind.InvalidPackage, "The zip directory of the package is damaged.", ex);
        }
        catch
        {
            package.Archive.Dispose();
            throw;
        }
    }

    private static PptSightException ClassifyNonZip(Stream stream, InvalidDataException inner) =>
        OfficeFileProbe.IsEncryptedOfficeFile(stream)
            ? new PptSightException(PptSightErrorKind.Encrypted, "The file is encrypted or password-protected. PptSight cannot read it.", inner)
            : new PptSightException(PptSightErrorKind.InvalidPackage, "The input is not a zip-based Office Open XML package.", inner);

    private static string FindMainPart(ZipParts package, long archiveLength, PptxLimits limits, InflateBudget budget)
    {
        string? fromRelationship = ReadMainPartTarget(package, archiveLength, limits, budget);
        if (fromRelationship is not null && package.GetEntry(fromRelationship) is not null)
        {
            return fromRelationship;
        }

        return package.GetEntry(FallbackMainPartPath) is not null
            ? FallbackMainPartPath
            : throw new PptSightException(PptSightErrorKind.InvalidPackage, "The package has no presentation part.");
    }

    private static string? ReadMainPartTarget(ZipParts package, long archiveLength, PptxLimits limits, InflateBudget budget) =>
        ReadRelationshipsPart(package, archiveLength, PackageRelationshipsPath, limits, budget) is var table
        && table.TryGetFirst(RelationshipKind.OfficeDocument, internalOnly: true, out Relationship relationship)
            ? PartPath.Resolve(string.Empty, System.Text.Encoding.UTF8.GetString(relationship.Target))
            : null;

    private static RelationshipTable ReadRelationshipsPart(ZipParts package, long archiveLength, string relationshipsPath, PptxLimits limits, InflateBudget budget)
    {
        try
        {
            using XmlPart? part = OpenPart(package, archiveLength, relationshipsPath, limits.MaxAuxiliaryPartBytes, limits, budget);
            return part is null ? RelationshipTable.Empty : RelationshipTable.Read(part, limits);
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            // A presentation without its relationships still opens: its slides are then dangling, and each one still has its heading.
            return RelationshipTable.Unreadable;
        }
    }

    private static XmlPart? OpenPart(ZipParts package, long archiveLength, string path, long maxBytes, PptxLimits limits, InflateBudget budget)
    {
        ZipArchiveEntry? entry = package.GetEntry(path);
        return entry is null ? null : OpenPart(entry, archiveLength, path, maxBytes, limits, budget);
    }

    /// <summary>
    /// Gets a value indicating whether the sizes that the zip directory declares for an entry are possible: neither is negative, and the compressed
    /// size fits in the file. A zip64 field can state any size, also a negative one, and <see cref="System.IO.Compression.ZipArchive"/> adds it to the start of the data without a check.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns><see langword="false"/> when the entry cannot be opened.</returns>
    public bool EntryFits(ZipArchiveEntry entry) => EntryFits(entry, _archiveLength);

    private static bool EntryFits(ZipArchiveEntry entry, long archiveLength) =>
        entry.CompressedLength >= 0 && entry.CompressedLength <= archiveLength && entry.Length >= 0;

    // The zip directory declares the uncompressed size, and ZipArchive ends the entry there. The checks on the declared size make
    // the errors depend on the file alone, not on how far a reader inflates. The checks on the inflated bytes guard the rest.
    private static XmlPart OpenPart(ZipArchiveEntry entry, long archiveLength, string path, long maxBytes, PptxLimits limits, InflateBudget budget)
    {
        if (!EntryFits(entry, archiveLength))
        {
            throw new PptSightException(PptSightErrorKind.InvalidPackage, $"The part '{path}' is larger than the package.");
        }

        long declared = entry.Length;
        if (declared > maxBytes)
        {
            throw new PptSightException(PptSightErrorKind.LimitExceeded, $"The part '{path}' is larger than the limit of {maxBytes} bytes.");
        }

        if (declared > limits.RatioCheckThresholdBytes && declared > entry.CompressedLength * limits.MaxInflateRatio)
        {
            throw new PptSightException(PptSightErrorKind.LimitExceeded, $"The part '{path}' inflates by more than the allowed ratio of its compressed size.");
        }

        budget.Charge(declared);
        Stream inflated;
        try
        {
            inflated = entry.Open();
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
        {
            throw new PptSightException(PptSightErrorKind.InvalidPackage, $"The part '{path}' cannot be opened.", ex);
        }

        try
        {
            return new XmlPart(path, new LimitedPartStream(inflated, entry, maxBytes, limits), limits.LexerReadSize, limits.MaxTagBytes);
        }
        catch
        {
            inflated.Dispose();
            throw;
        }
    }
}
