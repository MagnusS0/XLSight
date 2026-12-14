namespace PptSight.Internal.Slides;

/// <summary>What the destination of a link names.</summary>
internal enum LinkKind : byte
{
    /// <summary>A URL or a path outside the presentation.</summary>
    External,

    /// <summary>A slide of the presentation. The destination is the name <c>slide-N</c>, with the deck number.</summary>
    SlideJump,
}
