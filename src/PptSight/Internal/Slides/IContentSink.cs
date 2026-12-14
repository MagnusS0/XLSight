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

    /// <summary>An equation of the open paragraph at its position (PS-MTH-01). The LaTeX is not cleaned or escaped.</summary>
    public void Equation(ReadOnlySpan<byte> latex);

    /// <summary>A line break (<c>a:br</c>).</summary>
    public void LineBreak();

    /// <summary>The text that follows is link text, until <see cref="EndLink"/>. A link never nests.</summary>
    public void BeginLink(ReadOnlySpan<byte> destination, LinkKind kind);

    /// <summary>The link text ends.</summary>
    public void EndLink();

    /// <summary>The description of a shape that has no picture to show, as a paragraph of plain text. It comes before the content of the shape (PS-EXC-14).</summary>
    public void AltText(ReadOnlySpan<byte> text);

    /// <summary>A picture. The destination is the part name with the base URL, or an external target. The alt text can be empty (PS-IMG-01).</summary>
    public void Image(ReadOnlySpan<byte> alt, ReadOnlySpan<byte> destination);

    /// <summary>A video or audio file, as a link line (PS-IMG-05).</summary>
    public void MediaLink(ReadOnlySpan<byte> text, ReadOnlySpan<byte> destination);

    /// <summary>The click link of the shape that ends, as a line of its own. <see cref="LinkKind.SlideJump"/> has the destination <c>slide-N</c> (PS-EXC-18).</summary>
    public void LinkLine(ReadOnlySpan<byte> destination, LinkKind kind);

    /// <summary>A statement of PptSight about a shape, as a line of its own, such as the line for the series that a chart table does not show (PS-CHT-01).</summary>
    /// <param name="line">The whole line, as UTF-8, without a line end.</param>
    public void Statement(ReadOnlySpan<byte> line);

    /// <summary>A table starts. Its grid, rows and cells follow, then <see cref="EndTable"/>.</summary>
    public void BeginTable();

    /// <summary>The grid of the table ends.</summary>
    /// <param name="columns">The number of <c>a:gridCol</c> elements.</param>
    public void SetGrid(int columns);

    /// <summary>A row of the table starts.</summary>
    /// <param name="isHeader">The row is the header row that the table flags (<c>firstRow</c>).</param>
    public void BeginRow(bool isHeader);

    /// <summary>A cell starts. Its paragraphs follow as <see cref="BeginParagraph"/> events, then <see cref="EndCell"/>.</summary>
    /// <param name="continuesRight">The cell is covered by the horizontal merge of the cell before it (<c>hMerge</c>).</param>
    /// <param name="continuesDown">The cell is covered by the vertical merge of the cell above it (<c>vMerge</c>).</param>
    /// <returns><see langword="true"/> when the sink wants no content for the cell. The renderer skips it.</returns>
    public bool BeginCell(bool continuesRight, bool continuesDown);

    /// <summary>The cell ends.</summary>
    public void EndCell();

    /// <summary>The row ends.</summary>
    public void EndRow();

    /// <summary>The table ends.</summary>
    public void EndTable();
}
