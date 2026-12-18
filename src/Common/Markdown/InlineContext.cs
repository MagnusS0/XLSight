namespace Sight.Common.Markdown;

/// <summary>Where an inline run is rendered. It decides which characters can be Markdown syntax.</summary>
internal enum InlineContext : byte
{
    Block,

    Heading,

    /// <summary>
    /// A table cell (MD-TBL-05 to MD-TBL-07). The text is one line inside <c>| ... |</c>. A hard break is <c>&lt;br&gt;</c>,
    /// <c>|</c> is escaped, and no character starts block syntax.
    /// </summary>
    Cell,
}
