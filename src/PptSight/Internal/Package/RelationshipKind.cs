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
}
