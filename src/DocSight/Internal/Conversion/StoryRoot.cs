namespace DocSight.Internal.Conversion;

/// <summary>The kind of part that a <see cref="BodyReader"/> reads, which decides the root element that it accepts.</summary>
internal enum StoryRoot : byte
{
    Document,

    Footnotes,

    Endnotes,

    /// <summary>A header part, with the root element <c>w:hdr</c> (MD-DOC-10).</summary>
    Header,

    /// <summary>A footer part, with the root element <c>w:ftr</c> (MD-DOC-10).</summary>
    Footer,

    /// <summary>The comments part, with the root element <c>w:comments</c> (MD-NOTE-05).</summary>
    Comments,
}
