namespace DocSight.Internal.Conversion;

/// <summary>The kinds of field that the converter treats differently (MD-SPC-05).</summary>
internal enum FieldKind : byte
{
    /// <summary>Any other field. Its result is kept as text.</summary>
    Other,

    /// <summary>A <c>HYPERLINK</c> field, which makes a link.</summary>
    Hyperlink,
}
