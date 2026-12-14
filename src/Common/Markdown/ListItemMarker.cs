namespace Sight.Common.Markdown;

/// <summary>
/// The list marker of one paragraph. The caller owns the marker and fills it, so the marker stays valid while other
/// paragraphs are resolved.
/// </summary>
internal sealed class ListItemMarker
{
    /// <summary>The most bytes of a label. A longer label is cut at a character boundary.</summary>
    public const int MaxLabelBytes = 64;

    /// <summary>The number of list levels, 0 to <c>MaxLevels - 1</c>.</summary>
    public const int MaxLevels = 9;

    /// <summary>
    /// The <see cref="NumId"/> of the bullets of a SmartArt diagram (MD-SPC-09). A list identifier of a document is never
    /// negative, so no list of the document has this value.
    /// </summary>
    public const int SmartArtNumId = -1;

    private readonly byte[] _label = new byte[MaxLabelBytes];

    public MarkerKind Kind { get; internal set; }

    public int NumId { get; internal set; }

    /// <summary>Gets the level 0 to 8.</summary>
    public int Level { get; internal set; }

    /// <summary>Gets the number of the item, which saturates at <see cref="int.MaxValue"/>. It is 0 for a bullet.</summary>
    public int Number { get; internal set; }

    /// <summary>Gets a value indicating whether the level has an ordered number format (not a bullet).</summary>
    public bool IsOrdered => Kind != MarkerKind.Bullet;

    /// <summary>
    /// Gets the full number text of an ordered level, such as <c>3.</c>, <c>iv)</c> or <c>1.2</c>, without control characters.
    /// A numbered heading writes it before its text (MD-BLK-04). It is empty for a bullet.
    /// </summary>
    public ReadOnlySpan<byte> Label => _label.AsSpan(0, LabelLength);

    internal int LabelLength { get; set; }

    internal Span<byte> LabelBuffer => _label;
}
