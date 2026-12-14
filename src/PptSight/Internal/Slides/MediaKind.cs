namespace PptSight.Internal.Slides;

/// <summary>The kind of media that a picture plays, from the element of its <c>nvPr</c>.</summary>
internal enum MediaKind : byte
{
    /// <summary>The picture plays nothing.</summary>
    None,

    /// <summary>A video file (<c>a:videoFile</c>).</summary>
    Video,

    /// <summary>An audio file (<c>a:audioFile</c>).</summary>
    Audio,

    /// <summary>A media file that only <c>p14:media</c> names.</summary>
    Other,
}
