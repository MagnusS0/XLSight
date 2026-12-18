namespace DocSight.Internal.Package;

/// <summary>The kind of a relationship, from the last segment of its type URI.</summary>
internal enum RelationshipKind : byte
{
    /// <summary>A type that DocSight does not use, kept only for an external target.</summary>
    Other,

    OfficeDocument,

    Hyperlink,

    Image,

    Chart,

    DiagramData,

    Footnotes,

    Endnotes,

    Styles,

    Numbering,

    /// <summary>A header part (<c>header</c>). The relationship table of a part does not keep it; <see cref="RelationshipTable.ReadStoryTargets"/> reads it.</summary>
    Header,

    Footer,

    Comments,

    /// <summary>The part that links each reply to the comment that it answers (<c>commentsExtended</c>).</summary>
    CommentsExtended,
}
