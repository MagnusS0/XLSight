namespace PptSight.Internal.Slides;

/// <summary>
/// The content sink of the Markdown output. It skips the shape of the slide title, because the heading has written its text
/// (PS-SLD-02), and ignores <see cref="IContentSink.Skipped"/>. A sink for another output sees the same events and can keep the title in place.
/// </summary>
/// <param name="writer">The paragraph writer.</param>
/// <param name="titleOrdinal">The ordinal of the title shape that the heading scan found, or -1.</param>
internal readonly struct MarkdownSink(SlideTextWriter writer, int titleOrdinal) : IContentSink
{
    public bool Stopped => writer.Stopped;

    public bool BeginShape(in ShapeHeader header) => header.Ordinal != titleOrdinal;

    public void EndShape() => writer.EndShape();

    public void Skipped(SkipReason reason, in ShapeHeader header)
    {
    }

    public void BeginParagraph(in ParagraphList list) => writer.BeginParagraph(in list);

    public void EndParagraph() => writer.EndParagraph();

    public void Text(ReadOnlySpan<byte> text, RunFlags flags) => writer.Text(text, flags);

    public void Equation(ReadOnlySpan<byte> latex) => writer.WriteEquation(latex);

    public void LineBreak() => writer.LineBreak();

    public void BeginLink(ReadOnlySpan<byte> destination, LinkKind kind) => writer.BeginLink(destination, kind);

    public void EndLink() => writer.EndLink();

    public void AltText(ReadOnlySpan<byte> text) => writer.WritePlain(text);

    public void Image(ReadOnlySpan<byte> alt, ReadOnlySpan<byte> destination) => writer.WriteImage(alt, destination);

    public void MediaLink(ReadOnlySpan<byte> text, ReadOnlySpan<byte> destination) => writer.WriteMediaLink(text, destination);

    public void LinkLine(ReadOnlySpan<byte> destination, LinkKind kind) => writer.WriteLinkLine(destination, kind);

    public void Statement(ReadOnlySpan<byte> line) => writer.WriteStatement(line);

    public void BeginTable() => writer.BeginTable();

    public void SetGrid(int columns) => writer.SetGrid(columns);

    public void BeginRow(bool isHeader) => writer.BeginRow(isHeader);

    public bool BeginCell(bool continuesRight, bool continuesDown) => writer.BeginCell(continuesRight, continuesDown);

    public void EndCell() => writer.EndCell();

    public void EndRow() => writer.EndRow();

    public void EndTable() => writer.EndTable();
}
