namespace PptSight.Internal.Slides;

internal enum LinkKind : byte
{
    External,

    /// <summary>A slide of the presentation. The destination is the name <c>slide-N</c>, with the deck number.</summary>
    SlideJump,
}
