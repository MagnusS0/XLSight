namespace DocSight.Internal.Numbering;

/// <summary>
/// The number format of a numbering level (<c>w:numFmt</c>), reduced to the cases that the contract tells apart
/// (MD-LST-01, MD-LST-03). Every format that DocSight does not know is <see cref="Decimal"/>.
/// </summary>
internal enum NumberFormat : byte
{
    /// <summary>A bullet. This is also the format of a level that the part does not define.</summary>
    Bullet,

    /// <summary>Decimal numbers, and every unknown format.</summary>
    Decimal,

    /// <summary>Lower-case roman numerals (<c>iv</c>).</summary>
    LowerRoman,

    /// <summary>Upper-case roman numerals (<c>IV</c>).</summary>
    UpperRoman,

    /// <summary>Lower-case letters in bijective base 26 (<c>z</c>, <c>aa</c>).</summary>
    LowerLetter,

    /// <summary>Upper-case letters in bijective base 26.</summary>
    UpperLetter,

    /// <summary>No number: the paragraph is not a list item.</summary>
    None,
}
