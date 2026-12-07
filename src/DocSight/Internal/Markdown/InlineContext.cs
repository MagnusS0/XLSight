namespace DocSight.Internal.Markdown;

/// <summary>Where an inline run is rendered. It decides which characters can be Markdown syntax.</summary>
internal enum InlineContext : byte
{
    /// <summary>A paragraph.</summary>
    Block,

    /// <summary>A heading. The text follows <c>#</c> markers on one line.</summary>
    Heading,
}
