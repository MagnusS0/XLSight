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

    /// <summary>
    /// A link that held hidden or deleted content. When nothing else in its text is shown, the link writes nothing, not its destination
    /// (MD-LNK-03).
    /// </summary>
    TextSuppressed = 8,

    /// <summary>A note reference that marks the anchor of a comment (MD-NOTE-04). It renders <c>&lt;!-- comment N --&gt;</c>, not <c>[^N]</c>.</summary>
    Comment = 16,
}
