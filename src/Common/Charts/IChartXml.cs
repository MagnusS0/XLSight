namespace Sight.Common.Charts;

/// <summary>
/// The XML events of a chart part, as a product's own reader gives them. <see cref="ChartReader"/> reads a chart through this
/// seam, so each product keeps its namespace classes, its text cleaning and its error type. A product passes a struct that wraps its reader.
/// </summary>
internal interface IChartXml
{
    public ChartEventKind Kind { get; }

    public ChartNamespace Namespace { get; }

    /// <summary>Gets the nesting depth of the current event. A start event and its end event have the same depth.</summary>
    public int Depth { get; }

    public ReadOnlySpan<byte> LocalName { get; }

    public ReadOnlySpan<byte> RawText { get; }

    /// <summary>Gets a value that tells whether the current text event is a CDATA section, whose text has no entities.</summary>
    public bool IsCData { get; }

    /// <summary>Moves to the next event.</summary>
    /// <returns><see langword="false"/> at the end of the part, or when the caller wants no more.</returns>
    public bool Read();

    /// <summary>Gets the cleaned text of the current text event (entities decoded, control characters removed).</summary>
    public ReadOnlySpan<byte> CleanText();

    /// <summary>Gets the cleaned form of a text that has no entities left, such as the value of an attribute. It starts a new text.</summary>
    public ReadOnlySpan<byte> CleanLiteral(ReadOnlySpan<byte> text);

    /// <summary>Starts the cleaning of a new text, so that state which spans chunks, such as a split line end, does not carry over.</summary>
    public void ResetText();

    /// <summary>Reads the <c>idx</c> attribute of the current start event, with entities decoded.</summary>
    /// <returns><see langword="false"/> when the element has no <c>idx</c>.</returns>
    public bool TryGetIndex(out ReadOnlySpan<byte> value);

    /// <summary>Reads the <c>formatCode</c> attribute of the current start event, with entities decoded.</summary>
    /// <returns><see langword="false"/> when the element has no <c>formatCode</c>.</returns>
    public bool TryGetFormatCode(out ReadOnlySpan<byte> value);

    /// <summary>Hides the children of the current start event.</summary>
    public void SkipChildren();
}
