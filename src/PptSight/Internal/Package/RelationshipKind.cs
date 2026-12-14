namespace PptSight.Internal.Package;

/// <summary>The kind of a relationship, from the last segment of its type URI.</summary>
internal enum RelationshipKind : byte
{
    /// <summary>A type that PptSight does not use, kept only for an external target.</summary>
    Other,

    /// <summary>The main part of the package (<c>officeDocument</c>).</summary>
    OfficeDocument,

    /// <summary>A slide (<c>slide</c>).</summary>
    Slide,

    /// <summary>The layout of a slide (<c>slideLayout</c>).</summary>
    SlideLayout,

    /// <summary>The master of a layout (<c>slideMaster</c>).</summary>
    SlideMaster,

    /// <summary>A picture (<c>image</c>).</summary>
    Image,

    /// <summary>A video file (<c>video</c>).</summary>
    Video,

    /// <summary>An audio file (<c>audio</c>).</summary>
    Audio,

    /// <summary>A media file of the 2007 extension (<c>media</c>), the relationship of <c>p14:media</c>.</summary>
    Media,

    /// <summary>The notes page of a slide (<c>notesSlide</c>).</summary>
    NotesSlide,

    /// <summary>The notes master of a notes page (<c>notesMaster</c>).</summary>
    NotesMaster,

    /// <summary>A chart part (<c>chart</c>).</summary>
    Chart,

    /// <summary>An extended chart part (<c>chartEx</c>).</summary>
    ChartEx,

    /// <summary>A SmartArt diagram data part (<c>diagramData</c>).</summary>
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
