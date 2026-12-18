namespace PptSight.Internal.Slides;

/// <summary>
/// What a consumer needs from the header of a shape beyond the fields that every consumer reads (hidden flag and placeholder).
/// The header routine skips <c>xfrm</c>, shape style and alt text unless a bit asks for them, so a consumer that needs none of
/// them pays nothing. The Markdown scan of the heading asks for nothing.
/// </summary>
[Flags]
internal enum ShapeNeeds : byte
{
    None = 0,

    /// <summary>The alt text, the title attribute and the decorative flag of the shape. The Markdown writer needs them for every shape that it can describe.</summary>
    AltText = 1,

    /// <summary>The position and size of the shape (<c>a:xfrm</c>). A layout consumer needs them. Not implemented yet.</summary>
    Geometry = 2,

    /// <summary>The shape style: fill, line and the <c>p:style</c> references. A layout consumer needs them. Not implemented yet.</summary>
    Style = 4,

    /// <summary>The media element of a picture (<c>a:videoFile</c>, <c>a:audioFile</c>, <c>p14:media</c>) with its relationship ids. The Markdown writer needs it to write a media line.</summary>
    Media = 8,
}
