using System.Diagnostics.CodeAnalysis;
using System.Text;
using DocSight.Internal.Xml;
using Sight.Common.Office;

namespace DocSight.Internal.Package;

/// <summary>
/// Opens chart and diagram parts while the main part is open, and keeps the budget of MD-LIM-08. It owns a second <see cref="OoxmlReader"/> that
/// it creates at the first part and points at each later part. One part is open at a time. It also names image parts, which it never opens.
/// </summary>
/// <remarks>
/// A drawing is charged the bytes that were inflated for its part, never the size that the zip directory declares, because a hostile package can
/// declare any size. A part that passes the auxiliary limit or the inflate ratio is a limit error, as for any part. A part that passes the
/// budget ends at the budget instead.
/// </remarks>
internal sealed class DrawingPartSource : IDisposable
{
    /// <summary>The least that a drawing is charged, so that many drawings of one small part cannot make the conversion read the part without end.</summary>
    public const long MinimumCharge = 4 * 1024;

    private readonly DocxPackage _package;
    private OoxmlReader? _reader;
    private XmlPart? _part;
    private Dictionary<string, bool>? _known;

    /// <summary>Creates a source over <paramref name="package"/>, which the caller keeps.</summary>
    /// <param name="package">The package. Its limits give the budget.</param>
    public DrawingPartSource(DocxPackage package)
    {
        _package = package;
        Remaining = package.Limits.MaxDrawingPartBytes;
    }

    /// <summary>Gets the bytes of the budget that no drawing has been charged.</summary>
    public long Remaining { get; private set; }

    /// <summary>Opens the target of a relationship, resolved against the part that holds the relationship.</summary>
    /// <param name="ownerPartPath">The name of the part that holds the drawing: the main part or a notes part.</param>
    /// <param name="relationship">An internal relationship of the right kind.</param>
    /// <returns>
    /// The reader, bound to the part. It is <see langword="null"/> when the target is missing, when the part cannot be opened,
    /// or when the budget is spent. Call <see cref="Close"/> after reading a part.
    /// </returns>
    /// <exception cref="DocSightException">The part exceeds a limit.</exception>
    public OoxmlReader? Open(string ownerPartPath, in Relationship relationship)
    {
        if (Remaining <= 0)
        {
            // The budget is checked before the target is resolved, so a spent budget costs no lookup in the zip directory.
            return null;
        }

        string? path = Resolve(ownerPartPath, in relationship);
        if (path is null)
        {
            Remaining -= MinimumCharge;
            return null;
        }

        try
        {
            _part = _package.OpenDrawingPart(path, Remaining);
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            // A damaged entry costs a header parse for every drawing that names it, so it is charged like a small part.
            Remaining -= MinimumCharge;
            return null;
        }

        if (_part is null)
        {
            // A missing target costs a scan of the zip directory, so it is charged like a small part.
            Remaining -= MinimumCharge;
            return null;
        }

        _reader = OoxmlReader.Bind(_reader, _part);
        return _reader;
    }

    /// <summary>
    /// Tests whether the target of a relationship names a part of the package, without opening the part. It charges no budget. A part that is
    /// not in the package costs a scan of the zip directory, so the source remembers the answer for each part name.
    /// </summary>
    /// <param name="ownerPartPath">The name of the part that holds the drawing.</param>
    /// <param name="relationship">An internal relationship of the right kind.</param>
    /// <param name="path">The name of the part, when the package holds it.</param>
    /// <returns><see langword="true"/> when the package holds the part.</returns>
    public bool Exists(string ownerPartPath, in Relationship relationship, [NotNullWhen(true)] out string? path)
    {
        path = Resolve(ownerPartPath, in relationship);
        if (path is null)
        {
            return false;
        }

        _known ??= new Dictionary<string, bool>(StringComparer.Ordinal);
        if (!_known.TryGetValue(path, out bool exists))
        {
            exists = _package.HasPart(path);
            _known[path] = exists;
        }

        if (!exists)
        {
            path = null;
        }

        return exists;
    }

    /// <summary>Gets the zip entry name of the part that an image relationship names, without opening the part (MD-LNK-05). It charges no budget.</summary>
    /// <param name="ownerPartPath">The name of the part that holds the drawing.</param>
    /// <param name="relationship">An internal image relationship.</param>
    /// <returns>
    /// The entry name as UTF-8, or <see langword="null"/> when <see cref="DocxPackage.ResolveImagePart"/> finds no image part.
    /// A missing part costs a scan of the zip directory, so the caller keeps the answer.
    /// </returns>
    public byte[]? EntryName(string ownerPartPath, in Relationship relationship) =>
        _package.ResolveImagePart(ownerPartPath, in relationship) is { } entry ? Encoding.UTF8.GetBytes(DocxPackage.ImagePartName(entry)) : null;

    private static string? Resolve(string ownerPartPath, in Relationship relationship) =>
        PartPath.Resolve(ownerPartPath, Encoding.UTF8.GetString(relationship.Target));

    /// <summary>Closes the open part and charges the budget with the bytes that were inflated, and at least <see cref="MinimumCharge"/>.</summary>
    /// <returns><see langword="true"/> when the part stopped because the budget ended, not because the part ended.</returns>
    public bool Close()
    {
        XmlPart? part = _part;
        if (part is null)
        {
            return false;
        }

        _part = null;
        LimitedPartStream source = part.Source!;
        Remaining -= Math.Max(MinimumCharge, source.BytesRead);
        part.Dispose();
        return source.BudgetEnded;
    }

    /// <inheritdoc/>
    public void Dispose() => Close();
}
