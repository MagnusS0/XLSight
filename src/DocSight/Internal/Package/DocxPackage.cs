using System.IO.Compression;
using DocSight.Internal.Numbering;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using Microsoft.Win32.SafeHandles;
using Sight.Common;
using Sight.Common.Archives;
using Sight.Common.Images;
using Sight.Common.Office;
using Sight.Common.Packaging;
using Sight.Common.Xml;

namespace DocSight.Internal.Package;

/// <summary>
/// An open .docx package. It finds the main document part, opens part streams with the reading
/// limits applied, and reads relationship parts.
/// </summary>
/// <remarks>
/// <para>
/// Opening fails with <see cref="DocSightException"/> when the input is not a usable Word package:
/// <see cref="DocSightErrorKind.Encrypted"/> for a password-protected file,
/// <see cref="DocSightErrorKind.InvalidPackage"/> for anything else that is not a Word document,
/// and <see cref="DocSightErrorKind.LimitExceeded"/> when a part passes a limit.
/// </para>
/// <para>
/// The package finds the main part through the <c>officeDocument</c> relationship in
/// <c>_rels/.rels</c>, and falls back to <c>word/document.xml</c> when that relationship is absent
/// or its target does not exist. It does not read <c>[Content_Types].xml</c>. Instead it requires
/// the root element of the main part to be <c>document</c> in the WordprocessingML namespace
/// (Transitional or Strict), which also rejects Excel and PowerPoint packages.
/// </para>
/// <para>
/// All reads of a package share one zip archive, so callers read one part at a time.
/// <see cref="CreateView"/> gives another archive of the same file its own package. The package disposes a
/// stream that it opened itself, such as a file stream for a path, and leaves a caller's stream
/// open.
/// </para>
/// </remarks>
internal sealed class DocxPackage : IDisposable, IAsyncDisposable, IPooledPackage<DocxPackage>
{
    private const string FallbackMainPartPath = "word/document.xml";
    private const string PackageRelationshipsPath = "_rels/.rels";


    private readonly ZipParts _package;
    private readonly Stream? _ownedStream;

    // The stream that the package reads, or null for a view, which reads an archive that another package or a pool owns.
    private readonly Stream? _source;

    private DocxPackage(ZipParts package, Stream? source, Stream? ownedStream, DocxLimits limits, string mainPartPath)
    {
        _package = package;
        _ownedStream = ownedStream;
        Limits = limits;
        MainPartPath = mainPartPath;
        _source = source;
    }

    /// <summary>Gets the part name of the main document part, without a leading slash.</summary>
    public string MainPartPath { get; }

    public DocxLimits Limits { get; }

    /// <summary>Gets a value indicating whether the sizes that the zip directory declares for an entry are possible. See <see cref="ZipParts.EntryFits(ZipArchiveEntry)"/>.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns><see langword="false"/> when the entry cannot be opened.</returns>
    public bool EntryFits(ZipArchiveEntry entry) => _package.EntryFits(entry);

    /// <summary>Opens the package at <paramref name="path"/>.</summary>
    /// <param name="path">The path of a .docx file.</param>
    /// <param name="limits">The reading limits. <see langword="null"/> selects <see cref="DocxLimits.Default"/>.</param>
    /// <returns>The open package. The caller disposes it, which closes the file.</returns>
    /// <exception cref="DocSightException">The file is not a usable Word package.</exception>
    public static DocxPackage Open(string path, DocxLimits? limits = null)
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
    /// <param name="stream">A seekable stream with the .docx bytes. The caller keeps ownership.</param>
    /// <param name="limits">The reading limits. <see langword="null"/> selects <see cref="DocxLimits.Default"/>.</param>
    /// <returns>The open package. Keep <paramref name="stream"/> open until the package is disposed.</returns>
    /// <exception cref="InvalidOperationException">The stream is not seekable.</exception>
    /// <exception cref="DocSightException">The stream is not a usable Word package.</exception>
    public static DocxPackage Open(Stream stream, DocxLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return Open(stream, ownedStream: null, limits);
    }

    /// <summary>Opens the package at <paramref name="path"/> asynchronously.</summary>
    /// <param name="path">The path of a .docx file.</param>
    /// <param name="limits">The reading limits. <see langword="null"/> selects <see cref="DocxLimits.Default"/>.</param>
    /// <param name="cancellationToken">A token that cancels the open.</param>
    /// <returns>The open package. The caller disposes it, which closes the file.</returns>
    /// <exception cref="DocSightException">The file is not a usable Word package.</exception>
    public static async ValueTask<DocxPackage> OpenAsync(string path, DocxLimits? limits = null, CancellationToken cancellationToken = default)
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
    /// <param name="stream">The .docx bytes. A stream that is not seekable is copied into memory. The caller keeps ownership.</param>
    /// <param name="limits">The reading limits. <see langword="null"/> selects <see cref="DocxLimits.Default"/>.</param>
    /// <param name="cancellationToken">A token that cancels the open.</param>
    /// <returns>The open package. Keep <paramref name="stream"/> open until the package is disposed.</returns>
    /// <exception cref="DocSightException">The stream is not a usable Word package.</exception>
    public static async ValueTask<DocxPackage> OpenAsync(Stream stream, DocxLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (stream.CanSeek)
        {
            return await OpenAsync(stream, ownedStream: null, limits, cancellationToken).ConfigureAwait(false);
        }

        limits ??= DocxLimits.Default;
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

    // Copies at most maxBytes. The copy stops at the first byte past the limit, so a stream of any length costs at most maxBytes of memory.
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
                    throw new DocSightException(
                        DocSightErrorKind.LimitExceeded,
                        $"The input stream cannot seek and is larger than {maxBytes} bytes, the most that DocSight copies into memory. Pass a seekable stream or a file path.");
                }

                destination.Write(chunk, 0, read);
            }
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    /// <summary>Opens a part for reading as XML, with the auxiliary part-size limit.</summary>
    /// <param name="path">The part name, without a leading slash.</param>
    /// <returns>The part, or <see langword="null"/> when the package has no such part. The caller disposes it.</returns>
    /// <exception cref="DocSightException">The part is damaged or exceeds a limit.</exception>
    public XmlPart? OpenPart(string path) => OpenPart(path, Limits.MaxAuxiliaryPartBytes);

    /// <summary>Tests whether the package holds a part, without opening it.</summary>
    /// <param name="path">The part name, without a leading slash.</param>
    /// <returns><see langword="true"/> when the part is in the zip directory.</returns>
    public bool HasPart(string path) => _package.GetEntry(path) is not null;

    /// <summary>
    /// Gets a value indicating whether the package reads a seekable <see cref="FileStream"/>: the one that it opened for a path, or a caller's.
    /// Positional reads of its handle can then run beside the reads of the package.
    /// </summary>
    /// <remarks>
    /// Only <see cref="FileStream"/> itself qualifies, never a subclass. A subclass can show a logical view through <see cref="Stream.Read(byte[], int, int)"/>
    /// and <see cref="Stream.Seek"/>, such as a window into a larger file, which positional reads of the handle would bypass.
    /// </remarks>
    public bool IsPositionalFile => _source is { CanRead: true, CanSeek: true } file && file.GetType() == typeof(FileStream);

    /// <summary>Gets the handle of the file that the package reads, when <see cref="IsPositionalFile"/> is <see langword="true"/>.</summary>
    /// <returns>The handle.</returns>
    /// <remarks>
    /// Reading <see cref="FileStream.SafeFileHandle"/> drops the read buffer of the stream and moves the position of the handle to the
    /// position of the stream. Call it only while no read of the package runs.
    /// </remarks>
    public SafeFileHandle GetFileHandle() =>
        IsPositionalFile ? ((FileStream)_source!).SafeFileHandle : throw new InvalidOperationException("The package does not read a file.");

    /// <summary>Gets the zip archive that the package reads.</summary>
    public ZipArchive Archive => _package.Archive;

    /// <inheritdoc/>
    static string IPooledPackage<DocxPackage>.ConcurrencyMessage =>
        "A stream-backed DocxDocument does not support concurrent operations. Open it from a file path, or call it from one thread at a time.";

    /// <inheritdoc/>
    static bool IPooledPackage<DocxPackage>.IsProductException(Exception exception) => exception is DocSightException;

    /// <inheritdoc/>
    void IPooledPackage<DocxPackage>.CheckDirectory(Stream stream) => ZipDirectoryGuard.Check(stream, Limits);

    /// <summary>
    /// Creates a package that reads another archive of the same file, with the main part and the limits of this package. Nothing is read: the
    /// archive must have the zip directory of this package. Disposing the view does nothing, and the caller keeps ownership of the archive.
    /// </summary>
    /// <param name="archive">An archive over the same bytes.</param>
    /// <returns>The view.</returns>
    public DocxPackage CreateView(ZipArchive archive) => new(new ZipParts(archive, _package.Names, _package.ArchiveLength), source: null, ownedStream: null, Limits, MainPartPath);

    /// <summary>Gets the entries of the zip directory, in directory order.</summary>
    public IReadOnlyList<ZipArchiveEntry> Entries => _package.Entries;

    /// <summary>
    /// Finds the zip entry of the image part that a relationship names (MD-LNK-05). The converter and <see cref="DocxDocument"/> both use this
    /// method, so every part destination in the Markdown names an image that <see cref="DocxDocument.TryGetImage"/> finds.
    /// </summary>
    /// <param name="ownerPartPath">The name of the part that holds the relationship.</param>
    /// <param name="relationship">The relationship.</param>
    /// <returns>
    /// The entry, or <see langword="null"/> when the relationship is not an internal image relationship, the target is empty or leaves the
    /// package root, the package has no such entry, the entry name ends in <c>.xml</c> or <c>.rels</c>, or it contains <c>:</c>. The
    /// suffix rule refuses <c>[Content_Types].xml</c>, the document part and every other XML part that a hostile package labels as an image.
    /// The colon rule refuses a name such as <c>C:/x.png</c>, which a host could take for an absolute path on Windows. Word never writes
    /// either kind of name for an image.
    /// </returns>
    /// <remarks>The lookup ignores case, as OPC part names do. The method never opens the entry.</remarks>
    public ZipArchiveEntry? ResolveImagePart(string ownerPartPath, in Relationship relationship)
    {
        if (relationship.Kind != RelationshipKind.Image || relationship.IsExternal)
        {
            return null;
        }

        string? path = PartPath.Resolve(ownerPartPath, System.Text.Encoding.UTF8.GetString(relationship.Target));
        if (path is null || _package.GetEntry(path) is not { } entry)
        {
            return null;
        }

        string name = ImagePartName(entry);
        bool isXmlPart = name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
        return isXmlPart || name.Contains(':', StringComparison.Ordinal) ? null : entry;
    }

    /// <summary>Gets the part name that DocSight writes for an image entry: the entry name as the zip directory spells it, with <c>\</c> written as <c>/</c>.</summary>
    /// <param name="entry">An entry from <see cref="ResolveImagePart"/>.</param>
    /// <returns>The part name.</returns>
    public static string ImagePartName(ZipArchiveEntry entry) => ImagePartNames.Of(entry);

    /// <summary>Opens a chart or diagram part for reading as XML, with the auxiliary part-size limit and a share of the drawing budget (MD-LIM-08).</summary>
    /// <param name="path">The part name, without a leading slash.</param>
    /// <param name="budgetBytes">The bytes that the part may still inflate for the budget. The part ends there without an error.</param>
    /// <returns>The part, or <see langword="null"/> when the package has no such part. The caller disposes it.</returns>
    /// <exception cref="DocSightException">The part is damaged or exceeds a limit.</exception>
    public XmlPart? OpenDrawingPart(string path, long budgetBytes) => OpenPart(_package, path, Limits.MaxAuxiliaryPartBytes, Limits, budgetBytes);

    /// <summary>Opens the main document part for reading as XML, with the main part-size limit.</summary>
    /// <returns>The part. The caller disposes it.</returns>
    /// <exception cref="DocSightException">The part is damaged or exceeds a limit.</exception>
    public XmlPart OpenMainPart() =>
        OpenPart(MainPartPath, Limits.MaxMainPartBytes)
        ?? throw new DocSightException(DocSightErrorKind.InvalidPackage, "The package has no main document part.");

    /// <summary>Reads the relationships of the main document part.</summary>
    /// <returns>The table. It is empty and incomplete when the part is damaged, and empty when the part is absent.</returns>
    /// <exception cref="DocSightException">The part exceeds a limit.</exception>
    public RelationshipTable ReadMainRelationships() => ReadRelationships(MainPartPath);

    /// <summary>Reads the relationships of a part.</summary>
    /// <param name="ownerPartPath">The part name of the owner of the relationships.</param>
    /// <returns>
    /// The table. It is empty when the owner has no relationships part. A damaged relationships part
    /// gives an empty table with <see cref="RelationshipTable.IsIncomplete"/> set, because the
    /// document can still be read without its relationships.
    /// </returns>
    /// <exception cref="DocSightException">The part exceeds a limit.</exception>
    public RelationshipTable ReadRelationships(string ownerPartPath) =>
        ReadRelationshipsPart(OpcPackage.BuildRelationshipsPath(ownerPartPath), Limits);

    /// <summary>Reads the styles of the document and links them.</summary>
    /// <param name="mainRelationships">The relationships of the main part, from <see cref="ReadMainRelationships"/>.</param>
    /// <param name="reader">A reader to reuse for the part, or <see langword="null"/> to create one.</param>
    /// <returns>
    /// The linked table. It is empty when the package has no styles part. A damaged styles part gives an
    /// empty table with <see cref="StyleTable.IsIncomplete"/> set, because the text can still be read without styles.
    /// </returns>
    /// <remarks>
    /// The styles part is the target of the <c>styles</c> relationship of the main part. When that
    /// relationship is missing, or its target does not exist, the method uses <c>styles.xml</c> next
    /// to the main part, which is where Word writes it.
    /// </remarks>
    /// <exception cref="DocSightException">The part exceeds a limit.</exception>
    public StyleTable ReadStyles(RelationshipTable mainRelationships, OoxmlReader? reader = null)
    {
        ArgumentNullException.ThrowIfNull(mainRelationships);

        try
        {
            using XmlPart? part = OpenRelatedPart(mainRelationships, RelationshipKind.Styles, "styles.xml");
            return part is null ? StyleTable.Empty : StyleTable.Read(part, Limits, reader);
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            // A document without its styles still has text, so damage here is not fatal.
            return StyleTable.Unreadable;
        }
    }

    /// <summary>Reads the numbering definitions of the document and links them (MD-LST-14).</summary>
    /// <param name="mainRelationships">The relationships of the main part, from <see cref="ReadMainRelationships"/>.</param>
    /// <param name="styles">The styles from <see cref="ReadStyles"/>, for the style links of the definitions.</param>
    /// <param name="reader">A reader to reuse for the part, or <see langword="null"/> to create one.</param>
    /// <returns>
    /// The linked table. It is empty when the package has no numbering part. A damaged numbering part gives an
    /// empty table with <see cref="NumberingTable.IsIncomplete"/> set, because the text can still be read without numbers.
    /// </returns>
    /// <remarks>
    /// The numbering part is the target of the <c>numbering</c> relationship of the main part. When that
    /// relationship is missing, or its target does not exist, the method uses <c>numbering.xml</c> next to the main part.
    /// </remarks>
    /// <exception cref="DocSightException">The part exceeds a reading limit or a numbering limit (MD-LIM-07).</exception>
    public NumberingTable ReadNumbering(RelationshipTable mainRelationships, StyleTable styles, OoxmlReader? reader = null)
    {
        ArgumentNullException.ThrowIfNull(mainRelationships);
        ArgumentNullException.ThrowIfNull(styles);

        try
        {
            using XmlPart? part = OpenRelatedPart(mainRelationships, RelationshipKind.Numbering, "numbering.xml");
            return part is null ? NumberingTable.Empty : NumberingTable.Read(part, Limits, styles, reader);
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            // A document without its numbers still has text, so damage here is not fatal.
            return NumberingTable.Unreadable;
        }
    }

    /// <summary>Opens the footnotes or endnotes part for reading as XML, with the main part-size limit.</summary>
    /// <param name="mainRelationships">The relationships of the main part, from <see cref="ReadMainRelationships"/>.</param>
    /// <param name="kind"><see cref="RelationshipKind.Footnotes"/> or <see cref="RelationshipKind.Endnotes"/>.</param>
    /// <returns>
    /// The part, or <see langword="null"/> when the main part has no such relationship, the target is missing, or the target is the
    /// main part itself. The caller disposes the part. <see cref="XmlPart.PartPath"/> names the part, which is the owner of its own relationships.
    /// </returns>
    /// <remarks>
    /// A note part holds as much text as a document, so it has the limit of the main part. Only the relationship finds the part: Word always
    /// writes it, and no file name is assumed.
    /// </remarks>
    /// <exception cref="DocSightException">The part is damaged or exceeds a limit.</exception>
    public XmlPart? OpenNotesPart(RelationshipTable mainRelationships, RelationshipKind kind) =>
        NotesPartPath(mainRelationships, kind) is { } path ? OpenPart(path, Limits.MaxMainPartBytes) : null;

    /// <summary>Finds the footnotes or endnotes part that <see cref="OpenNotesPart"/> opens, without opening it.</summary>
    /// <param name="mainRelationships">The relationships of the main part, from <see cref="ReadMainRelationships"/>.</param>
    /// <param name="kind"><see cref="RelationshipKind.Footnotes"/> or <see cref="RelationshipKind.Endnotes"/>.</param>
    /// <returns>
    /// The target of the first internal relationship of the kind, or <see langword="null"/> when there is none, the target does not resolve,
    /// or the target is the main part. The package need not hold the part.
    /// </returns>
    public string? NotesPartPath(RelationshipTable mainRelationships, RelationshipKind kind)
    {
        ArgumentNullException.ThrowIfNull(mainRelationships);
        string? target = ResolveFirst(mainRelationships, kind, MainPartPath);
        return target is null || string.Equals(target, MainPartPath, StringComparison.OrdinalIgnoreCase) ? null : target;
    }

    /// <summary>
    /// Finds the header, footer and comments parts that the relationships of the main part name. The main relationship table does not keep these
    /// relationships, so the method reads the relationships part again.
    /// </summary>
    /// <returns>
    /// The part names. The headers and the footers are in the order of their relationships, and each part name appears once. A target that does
    /// not resolve, or that is the main part, is left out. A damaged relationships part gives no part names.
    /// </returns>
    /// <exception cref="DocSightException">The relationships part exceeds a limit.</exception>
    public StoryPartPaths ReadStoryParts()
    {
        List<(RelationshipKind Kind, string Target)> targets;
        try
        {
            using XmlPart? part = OpenPart(OpcPackage.BuildRelationshipsPath(MainPartPath));
            targets = part is null ? [] : RelationshipTable.ReadStoryTargets(part, Limits);
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            targets = [];
        }

        var headers = new List<string>();
        var footers = new List<string>();
        string? comments = null;
        string? commentsExtended = null;
        foreach ((RelationshipKind kind, string target) in targets)
        {
            string? path = PartPath.Resolve(MainPartPath, target);
            if (path is null || string.Equals(path, MainPartPath, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            switch (kind)
            {
                case RelationshipKind.Header when !headers.Contains(path, StringComparer.OrdinalIgnoreCase):
                    headers.Add(path);
                    break;
                case RelationshipKind.Footer when !footers.Contains(path, StringComparer.OrdinalIgnoreCase):
                    footers.Add(path);
                    break;
                case RelationshipKind.Comments:
                    comments ??= path;
                    break;
                case RelationshipKind.CommentsExtended:
                    commentsExtended ??= path;
                    break;
            }
        }

        return new StoryPartPaths(headers, footers, comments, commentsExtended);
    }

    /// <summary>Opens a header or footer part for reading as XML, with the auxiliary part-size limit and a share of the budget of these parts.</summary>
    /// <param name="path">The part name, without a leading slash.</param>
    /// <param name="budgetBytes">The bytes that the part may still inflate for the budget. The part ends there without an error.</param>
    /// <returns>The part, or <see langword="null"/> when the package has no such part. The caller disposes it.</returns>
    /// <exception cref="DocSightException">The part is damaged or exceeds a limit.</exception>
    public XmlPart? OpenStoryPart(string path, long budgetBytes) => OpenPart(_package, path, Limits.MaxAuxiliaryPartBytes, Limits, budgetBytes);

    /// <summary>Opens the comments part for reading as XML. A comments part holds as much text as a notes part, so it has the same limit.</summary>
    /// <param name="path">The part name, without a leading slash.</param>
    /// <returns>The part, or <see langword="null"/> when the package has no such part. The caller disposes it.</returns>
    /// <exception cref="DocSightException">The part is damaged or exceeds a limit.</exception>
    public XmlPart? OpenCommentsPart(string path) => OpenPart(path, Limits.MaxMainPartBytes);

    /// <summary>Reads the relationships of a header or footer part, with a share of the budget of these parts.</summary>
    /// <param name="ownerPartPath">The part name of the owner of the relationships.</param>
    /// <param name="budgetBytes">The bytes that the relationships part may still inflate for the budget.</param>
    /// <param name="bytesRead">The bytes that the method inflated.</param>
    /// <param name="budgetEnded">Whether the relationships part stopped at the budget, so that the table is incomplete.</param>
    /// <returns>The table, as <see cref="ReadRelationships(string)"/> returns it.</returns>
    /// <exception cref="DocSightException">The part exceeds a limit.</exception>
    public RelationshipTable ReadStoryRelationships(string ownerPartPath, long budgetBytes, out long bytesRead, out bool budgetEnded)
    {
        bytesRead = 0;
        budgetEnded = false;
        try
        {
            using XmlPart? part = OpenPart(_package, OpcPackage.BuildRelationshipsPath(ownerPartPath), Limits.MaxAuxiliaryPartBytes, Limits, budgetBytes);
            if (part is null)
            {
                return RelationshipTable.Empty;
            }

            RelationshipTable table = RelationshipTable.Read(part, Limits);
            bytesRead = part.Source!.BytesRead;
            budgetEnded = part.Source.BudgetEnded;
            return table;
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            return RelationshipTable.Unreadable;
        }
    }

    private XmlPart? OpenRelatedPart(RelationshipTable mainRelationships, RelationshipKind kind, string siblingName)
    {
        string? target = ResolveFirst(mainRelationships, kind, MainPartPath);
        if (target is not null && OpenPart(target) is { } part)
        {
            return part;
        }

        string? sibling = PartPath.Resolve(MainPartPath, siblingName);
        return sibling is null ? null : OpenPart(sibling);
    }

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

    private static DocxPackage Open(Stream stream, Stream? ownedStream, DocxLimits? limits)
    {
        limits ??= DocxLimits.Default;

        ZipArchive archive;
        try
        {
            if (!stream.CanSeek)
            {
                throw CommonThrow.NonSeekableStream();
            }

            ZipDirectoryGuard.Check(stream, limits);
            archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException ex)
        {
            throw ClassifyNonZip(stream, ex);
        }

        return Finish(new ZipParts(archive, new PartNameIndex(), stream.Length), stream, ownedStream, limits);
    }

    private static async ValueTask<DocxPackage> OpenAsync(Stream stream, Stream? ownedStream, DocxLimits? limits, CancellationToken cancellationToken)
    {
        limits ??= DocxLimits.Default;

        ZipArchive archive;
        try
        {
            // DocxPackage.OpenAsync(Stream) copies a stream that cannot seek into memory first.
            ZipDirectoryGuard.Check(stream, limits);
            archive = await ZipArchive.CreateAsync(stream, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: null, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidDataException ex)
        {
            throw ClassifyNonZip(stream, ex);
        }

        return Finish(new ZipParts(archive, new PartNameIndex(), stream.Length), stream, ownedStream, limits);
    }

    // Disposes the package when no usable main part exists, so a failed open leaks nothing.
    private static DocxPackage Finish(ZipParts package, Stream source, Stream? ownedStream, DocxLimits limits)
    {
        try
        {
            string mainPartPath = FindMainPart(package, limits);
            var result = new DocxPackage(package, source, ownedStream, limits, mainPartPath);
            result.RequireWordDocumentRoot();
            return result;
        }
        catch (InvalidDataException ex)
        {
            // ZipArchive reads parts of the central directory on first lookup, so a damaged directory can fail here.
            package.Archive.Dispose();
            throw new DocSightException(DocSightErrorKind.InvalidPackage, "The zip directory of the package is damaged.", ex);
        }
        catch
        {
            package.Archive.Dispose();
            throw;
        }
    }

    private static DocSightException ClassifyNonZip(Stream stream, InvalidDataException inner) =>
        OfficeFileProbe.IsEncryptedOfficeFile(stream)
            ? new DocSightException(DocSightErrorKind.Encrypted, "The file is encrypted or password-protected. DocSight cannot read it.", inner)
            : new DocSightException(DocSightErrorKind.InvalidPackage, "The input is not a zip-based Office Open XML package.", inner);

    private static string FindMainPart(ZipParts package, DocxLimits limits)
    {
        string? fromRelationship = ReadMainPartTarget(package, limits);
        if (fromRelationship is not null && package.GetEntry(fromRelationship) is not null)
        {
            return fromRelationship;
        }

        return package.GetEntry(FallbackMainPartPath) is not null
            ? FallbackMainPartPath
            : throw new DocSightException(DocSightErrorKind.InvalidPackage, "The package has no main document part.");
    }

    private static string? ReadMainPartTarget(ZipParts package, DocxLimits limits) =>
        ResolveFirst(ReadRelationshipsPart(package, PackageRelationshipsPath, limits), RelationshipKind.OfficeDocument, string.Empty);

    // The path of the target of the first internal relationship of the kind, or null when there is none or the target does not resolve.
    private static string? ResolveFirst(RelationshipTable table, RelationshipKind kind, string sourcePath) =>
        table.TryGetFirst(kind, internalOnly: true, out Relationship relationship)
            ? PartPath.Resolve(sourcePath, System.Text.Encoding.UTF8.GetString(relationship.Target))
            : null;

    private RelationshipTable ReadRelationshipsPart(string relationshipsPath, DocxLimits limits) =>
        ReadRelationshipsPart(_package, relationshipsPath, limits);

    private static RelationshipTable ReadRelationshipsPart(ZipParts package, string relationshipsPath, DocxLimits limits)
    {
        try
        {
            using XmlPart? part = OpenPart(package, relationshipsPath, limits.MaxAuxiliaryPartBytes, limits);
            return part is null ? RelationshipTable.Empty : RelationshipTable.Read(part, limits);
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            // A document without its relationships still has text, so damage here is not fatal.
            return RelationshipTable.Unreadable;
        }
    }

    private XmlPart? OpenPart(string path, long maxBytes) => OpenPart(_package, path, maxBytes, Limits);

    private static XmlPart? OpenPart(ZipParts package, string path, long maxBytes, DocxLimits limits, long budgetBytes = long.MaxValue)
    {
        ZipArchiveEntry? entry = package.GetEntry(path);
        if (entry is null)
        {
            return null;
        }

        if (!package.EntryFits(entry))
        {
            throw new DocSightException(DocSightErrorKind.InvalidPackage, $"The part '{path}' is larger than the package.");
        }

        Stream inflated;
        try
        {
            inflated = entry.Open();
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
        {
            throw new DocSightException(DocSightErrorKind.InvalidPackage, $"The part '{path}' cannot be opened.", ex);
        }

        try
        {
            return new XmlPart(path, new LimitedPartStream(inflated, entry, maxBytes, limits, budgetBytes), limits.LexerReadSize);
        }
        catch
        {
            inflated.Dispose();
            throw;
        }
    }

    // The first start tag must be w:document, and its prefix (or the default namespace) must be
    // bound to the WordprocessingML namespace on that same tag. Word always declares it there.
    private void RequireWordDocumentRoot()
    {
        using XmlPart part = OpenMainPart();
        XmlLexer lexer = part.Lexer;
        while (part.Read())
        {
            if (lexer.Kind != XmlTokenKind.StartElement)
            {
                continue;
            }

            if (lexer.LocalName.SequenceEqual("document"u8) && DeclaresWordNamespace(lexer))
            {
                return;
            }

            break;
        }

        throw new DocSightException(
            DocSightErrorKind.InvalidPackage,
            $"The main part '{MainPartPath}' is not a WordprocessingML document. This is not a Word (.docx) file.");
    }

    private static bool DeclaresWordNamespace(XmlLexer lexer)
    {
        ReadOnlySpan<byte> prefix = lexer.Prefix;
        XmlAttributeReader attributes = lexer.Attributes;
        while (attributes.MoveNext())
        {
            bool declaresPrefix = prefix.IsEmpty
                ? attributes.Name.SequenceEqual("xmlns"u8)
                : attributes.Prefix.SequenceEqual("xmlns"u8) && attributes.LocalName.SequenceEqual(prefix);
            if (declaresPrefix
                && NamespaceClassifier.FromRawValue(attributes.RawValue) == NsClass.W)
            {
                return true;
            }
        }

        return false;
    }
}
