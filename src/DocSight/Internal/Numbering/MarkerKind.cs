namespace DocSight.Internal.Numbering;

/// <summary>How a list item or a numbered heading shows its number.</summary>
internal enum MarkerKind : byte
{
    /// <summary>A bullet: <c>- </c> in a block, <c>• </c> in a table cell.</summary>
    Bullet,

    /// <summary>A decimal number that Markdown numbering reproduces (<c>3.</c>) (MD-LST-01).</summary>
    Number,

    /// <summary>
    /// A marker that Markdown cannot reproduce: roman, alphabetic, composite or a number above nine digits. The item is a
    /// bullet that carries <see cref="ListItemMarker.Label"/> (MD-LST-03, MD-LST-04, MD-LST-11).
    /// </summary>
    Literal,
}
