namespace DocSight.Internal.Package;

/// <summary>The kind of a relationship, from the last segment of its type URI.</summary>
internal enum RelationshipKind : byte
{
    /// <summary>A type that DocSight does not use, kept only for an external target.</summary>
    Other,

    /// <summary>The main document of the package (<c>officeDocument</c>).</summary>
    OfficeDocument,

    /// <summary>A hyperlink (<c>hyperlink</c>).</summary>
    Hyperlink,

    /// <summary>An image (<c>image</c>).</summary>
    Image,

    /// <summary>A chart part (<c>chart</c>).</summary>
    Chart,

    /// <summary>A diagram data part (<c>diagramData</c>).</summary>
    DiagramData,

    /// <summary>The footnotes part (<c>footnotes</c>).</summary>
    Footnotes,

    /// <summary>The endnotes part (<c>endnotes</c>).</summary>
    Endnotes,

    /// <summary>The styles part (<c>styles</c>).</summary>
    Styles,

    /// <summary>The numbering part (<c>numbering</c>).</summary>
    Numbering,

    /// <summary>A header part (<c>header</c>). The relationship table of a part does not keep it; <see cref="RelationshipTable.ReadStoryTargets"/> reads it.</summary>
    Header,

    /// <summary>A footer part (<c>footer</c>).</summary>
    Footer,

    /// <summary>The comments part (<c>comments</c>).</summary>
    Comments,

    /// <summary>The part that links each reply to the comment that it answers (<c>commentsExtended</c>).</summary>
    CommentsExtended,
}
