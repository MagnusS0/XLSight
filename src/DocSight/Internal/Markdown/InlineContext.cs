namespace DocSight.Internal.Markdown;

/// <summary>Where an inline run is rendered. It decides which characters can be Markdown syntax.</summary>
internal enum InlineContext : byte
{
    /// <summary>A paragraph.</summary>
    Block,

    /// <summary>A heading. The text follows <c>#</c> markers on one line.</summary>
    Heading,

    /// <summary>
    /// A table cell (MD-TBL-05 to MD-TBL-07). The text is one line inside <c>| ... |</c>. A hard break is <c>&lt;br&gt;</c>,
    /// <c>|</c> is escaped, and no character starts block syntax.
    /// </summary>
    Cell,
}
