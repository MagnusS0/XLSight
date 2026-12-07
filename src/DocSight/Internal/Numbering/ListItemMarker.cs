namespace DocSight.Internal.Numbering;

/// <summary>
/// The marker of the paragraph that <see cref="ListNumbering"/> resolved last. The numbering code reuses one instance for
/// every paragraph of a conversion, so the values are valid until the next paragraph is resolved.
/// </summary>
internal sealed class ListItemMarker
{
    /// <summary>The most bytes of a label. A longer label is cut at a character boundary.</summary>
    public const int MaxLabelBytes = 64;

    private readonly byte[] _label = new byte[MaxLabelBytes];

    /// <summary>Gets the kind of the marker.</summary>
    public MarkerKind Kind { get; internal set; }

    /// <summary>Gets the <c>numId</c> of the list.</summary>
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
