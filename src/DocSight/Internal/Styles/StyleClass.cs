namespace DocSight.Internal.Styles;

/// <summary>What a paragraph style means for the Markdown output.</summary>
internal enum StyleClass : byte
{
    /// <summary>The style has no special meaning.</summary>
    None,

    /// <summary>A heading, from the style name <c>heading N</c> or from <c>outlineLvl</c> (MD-BLK-01).</summary>
    Heading,

    /// <summary>The <c>Title</c> style. It is a level 1 heading (MD-BLK-05).</summary>
    Title,

    /// <summary>A block quote style (MD-BLK-11).</summary>
    Quote,

    /// <summary>A preformatted or source code style (MD-BLK-12).</summary>
    Code,

    /// <summary>A built-in table of contents entry style, <c>toc 1</c> to <c>toc 9</c>. It is never a heading (MD-BLK-01).</summary>
    TocEntry,
}
