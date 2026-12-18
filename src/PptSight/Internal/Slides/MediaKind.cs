namespace PptSight.Internal.Slides;

internal enum MediaKind : byte
{
    None,

    Video,

    Audio,

    /// <summary>A media file that only <c>p14:media</c> names.</summary>
    Other,
}
