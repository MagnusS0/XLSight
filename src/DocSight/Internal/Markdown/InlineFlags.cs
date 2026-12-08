namespace DocSight.Internal.Markdown;

/// <summary>Properties of an <see cref="InlineItem"/> that are not text or emphasis.</summary>
[Flags]
internal enum InlineFlags : byte
{
    None = 0,

    /// <summary>A link whose destination is a bookmark name (MD-LNK-04), not a URL.</summary>
    InternalLink = 1,

    /// <summary>A link from a <c>HYPERLINK</c> field. A field with no result writes no link (MD-LNK-07).</summary>
    FromField = 2,

    Checked = 4,
}
