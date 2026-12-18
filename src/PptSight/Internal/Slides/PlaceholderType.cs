namespace PptSight.Internal.Slides;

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

    Unknown,
}
