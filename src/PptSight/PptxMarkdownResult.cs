namespace PptSight;

/// <summary>The totals of one conversion.</summary>
/// <remarks>A conversion returns a result only when it completes or truncates. After an exception, the counts are lost.</remarks>
public sealed class PptxMarkdownResult
{
    /// <summary>Gets the number of slides in the presentation.</summary>
    /// <value>
    /// The length of the slide list of the presentation. It does not depend on <see cref="PptxMarkdownOptions.Slides"/>
    /// or on <see cref="PptxMarkdownOptions.IncludeHiddenSlides"/>.
    /// </value>
    public required int SlideCount { get; init; }

    /// <summary>Gets the number of slides whose heading the conversion wrote.</summary>
    public required int SlidesWritten { get; init; }

    /// <summary>Gets the number of the last slide that the conversion wrote in full, including its notes.</summary>
    /// <value>
    /// A slide number of the presentation, not a count, or 0 when no slide was written in full. After a
    /// truncation, continue from the slide that follows this one.
    /// </value>
    public required int LastCompleteSlide { get; init; }

    /// <summary>Gets the number of written slides that PptSight could not read completely.</summary>
    /// <value>
    /// The number of slides before the end of the output that carry the damage notice. A damaged slide still has its heading and the
    /// content that PptSight could read. After a truncation, the slide that the truncation notice names is not counted.
    /// </value>
    public required int DamagedSlideCount { get; init; }

    /// <summary>Gets the number of bytes written to the output, including a truncation notice.</summary>
    public required long BytesWritten { get; init; }

    /// <summary>Gets the number of blocks written.</summary>
    /// <value>
    /// The next free block ordinal: the blocks have the ordinals 0 to <c>BlockCount - 1</c>.
    /// </value>
    public required int BlockCount { get; init; }

    /// <summary>
    /// Gets a value that indicates whether <see cref="PptxMarkdownOptions.MaxOutputBytes"/>
    /// stopped the output before the end of the selected slides.
    /// </summary>
    public required bool IsTruncated { get; init; }
}
