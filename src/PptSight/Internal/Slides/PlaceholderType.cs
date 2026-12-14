namespace PptSight.Internal.Slides;

/// <summary>The <c>type</c> of a placeholder (<c>p:ph</c>). A placeholder without a type has the type <see cref="Obj"/>.</summary>
internal enum PlaceholderType : byte
{
    /// <summary>A content placeholder. This is the schema default when <c>type</c> is absent.</summary>
    Obj,
    Title,
    CtrTitle,
    SubTitle,
    Body,
    Date,
    SlideNumber,
    Footer,
    Header,
    Chart,
    Table,
    ClipArt,
    Diagram,
    Media,
    SlideImage,
    Picture,

    /// <summary>A type that PresentationML does not define.</summary>
    Unknown,
}
