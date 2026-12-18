namespace Sight.Common.Diagrams;

/// <summary>
/// The XML events of a SmartArt data part, as a product's own reader gives them. <see cref="DiagramReader"/> reads a diagram through this
/// seam, so each product keeps its namespace classes, its text cleaning and its error type. A product passes a struct that wraps its reader.
/// </summary>
internal interface IDiagramXml
{
    /// <summary>Gets the kind of the current event.</summary>
    public DiagramEventKind Kind { get; }

    /// <summary>Gets a value indicating whether the element of the current start event is in the DrawingML diagram namespace.</summary>
    public bool IsDiagramElement { get; }

    /// <summary>Gets the nesting depth of the current event. A start event and its end event have the same depth.</summary>
    public int Depth { get; }

    /// <summary>Gets the local name of the element of a start event.</summary>
    public ReadOnlySpan<byte> LocalName { get; }

    /// <summary>Gets a value indicating whether the reader closed the current end event itself, because the part ended inside the element.</summary>
    public bool IsRepaired { get; }

    /// <summary>Moves to the next event.</summary>
    /// <returns><see langword="false"/> at the end of the part, or when the caller wants no more.</returns>
    public bool Read();

    /// <summary>Gets the cleaned text of the current text event (entities decoded, control characters removed).</summary>
    public ReadOnlySpan<byte> CleanText();

    /// <summary>Starts the cleaning of a new text, so that state which spans chunks, such as a split line end, does not carry over.</summary>
    public void ResetText();

    /// <summary>Reads an attribute without a namespace of the current start event, with entities decoded.</summary>
    /// <param name="name">The local name of the attribute.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="false"/> when the element has no such attribute.</returns>
    public bool TryGetAttribute(ReadOnlySpan<byte> name, out ReadOnlySpan<byte> value);
}
