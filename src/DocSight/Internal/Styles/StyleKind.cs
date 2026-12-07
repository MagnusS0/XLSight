namespace DocSight.Internal.Styles;

/// <summary>The <c>w:type</c> of a style.</summary>
internal enum StyleKind : byte
{
    /// <summary>A paragraph style. A style with no <c>w:type</c> is a paragraph style.</summary>
    Paragraph,

    /// <summary>A character style.</summary>
    Character,

    /// <summary>A table style.</summary>
    Table,

    /// <summary>A numbering style.</summary>
    Numbering,

    /// <summary>A <c>w:type</c> value that Word does not define.</summary>
    Other,
}
