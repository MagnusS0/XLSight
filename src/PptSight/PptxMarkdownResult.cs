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
    /// A slide number of the presentation, not a count, or 0 when no slide was written in full. To continue
    /// after a truncation, use <see cref="NextSlide"/>, not the slide after this one: with a range that starts
    /// at slide 12, a cut inside slide 12 leaves this value at 0.
    /// </value>
    public required int LastCompleteSlide { get; init; }

    /// <summary>Gets the slide number to continue from after a truncation.</summary>
    /// <value>
    /// The slide that the truncation notice names, which is the first slide that the output does not contain in full,
    /// or 0 when <see cref="IsTruncated"/> is <see langword="false"/>. Pass it to <see cref="SlideRange.From(int)"/> to write the rest.
    /// </value>
    /// <remarks>
    /// A slide that is larger than <see cref="PptxMarkdownOptions.MaxOutputBytes"/> on its own is cut every time,
    /// so <see cref="NextSlide"/> names it again. A caller that continues in a loop must stop, or raise the limit,
    /// when <see cref="NextSlide"/> equals the first slide of the range that it passed.
    /// </remarks>
    public required int NextSlide { get; init; }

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
