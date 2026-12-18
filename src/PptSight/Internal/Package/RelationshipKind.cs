namespace PptSight.Internal.Package;

/// <summary>The kind of a relationship, from the last segment of its type URI.</summary>
internal enum RelationshipKind : byte
{
    /// <summary>A type that PptSight does not use, kept only for an external target.</summary>
    Other,

    OfficeDocument,

    Slide,

    SlideLayout,

    SlideMaster,

    Image,

    Video,

    Audio,

    /// <summary>A media file of the 2007 extension (<c>media</c>), the relationship of <c>p14:media</c>.</summary>
    Media,

    NotesSlide,

    NotesMaster,

    Chart,

    ChartEx,

    DiagramData,

    /// <summary>The comments of a slide in the legacy format (<c>comments</c>).</summary>
    Comments,

    /// <summary>The comments of a slide in the modern format: <c>comments</c> with a type URI of the 2018 Office namespace.</summary>
    ModernComments,

    /// <summary>The authors of the legacy comments (<c>commentAuthors</c>).</summary>
    CommentAuthors,

    /// <summary>The authors of the modern comments (<c>authors</c>).</summary>
    Authors,
}
