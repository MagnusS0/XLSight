namespace PptSight.Internal.Slides;

/// <summary>The kind of media that a picture plays, from the element of its <c>nvPr</c>.</summary>
internal enum MediaKind : byte
{
    None,

    Video,

    Audio,

    /// <summary>A media file that only <c>p14:media</c> names.</summary>
    Other,
}
