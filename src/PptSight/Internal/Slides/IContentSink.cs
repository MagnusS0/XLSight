namespace PptSight.Internal.Slides;

/// <summary>
/// Receives the content of a slide in z-order from <see cref="SlideRenderer{TSink}"/>. A sink is a struct that the renderer takes by type
/// argument, so each event is a direct call. The Markdown writer is one sink. Another sink can ask for every shape, for example one that
/// keeps the title in place.
/// </summary>
internal interface IContentSink
{
    /// <summary>Gets a value indicating whether the sink wants no more content, for example because the output limit was reached.</summary>
    public bool Stopped { get; }

    /// <summary>A shape with text starts.</summary>
    /// <param name="header">The header of the shape.</param>
    /// <returns><see langword="false"/> when the sink does not want the content of the shape. The renderer skips it.</returns>
    public bool BeginShape(in ShapeHeader header);

    /// <summary>The shape that <see cref="BeginShape"/> accepted ends.</summary>
    public void EndShape();

    /// <summary>The filter policy dropped a shape.</summary>
    public void Skipped(SkipReason reason, in ShapeHeader header);

    /// <summary>A paragraph starts.</summary>
    /// <param name="list">The list properties of the paragraph after the cascade, and its number when it has one.</param>
    public void BeginParagraph(in ParagraphList list);

    /// <summary>The paragraph ends.</summary>
    public void EndParagraph();

    /// <summary>Text of a run. The text is cleaned UTF-8. One run can arrive in several calls.</summary>
    public void Text(ReadOnlySpan<byte> text, RunFlags flags);

    /// <summary>A line break (<c>a:br</c>).</summary>
    public void LineBreak();

    /// <summary>The text that follows is link text, until <see cref="EndLink"/>. A link never nests.</summary>
    public void BeginLink(ReadOnlySpan<byte> destination, LinkKind kind);

    /// <summary>The link text ends.</summary>
    public void EndLink();
}
