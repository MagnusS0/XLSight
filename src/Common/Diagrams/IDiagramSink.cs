namespace Sight.Common.Diagrams;

/// <summary>
/// Receives the points of a SmartArt data part from <see cref="DiagramReader"/>. The reader gives the text of one point as
/// <see cref="BeginItem"/>, one or more <see cref="Append"/> calls and <see cref="EndItem"/>.
/// </summary>
internal interface IDiagramSink
{
    /// <summary>Gets a value indicating whether the sink wants the structure: <see cref="Point"/> and <see cref="Connection"/> calls.</summary>
    public bool WantsStructure { get; }

    /// <summary>A point (<c>dgm:pt</c>) starts. Only a sink that wants the structure gets it, for every point, with or without text.</summary>
    /// <param name="modelId">The <c>modelId</c> attribute, or empty.</param>
    /// <param name="type">The <c>type</c> attribute, or empty when the point has none (a node).</param>
    public void Point(ReadOnlySpan<byte> modelId, ReadOnlySpan<byte> type);

    /// <summary>A connection (<c>dgm:cxn</c>). Only a sink that wants the structure gets it.</summary>
    /// <param name="type">The <c>type</c> attribute, or empty when the connection has none (<c>parOf</c>).</param>
    /// <param name="sourceId">The <c>srcId</c> attribute, or empty.</param>
    /// <param name="destinationId">The <c>destId</c> attribute, or empty.</param>
    /// <param name="sourceOrder">The <c>srcOrd</c> attribute, or empty.</param>
    public void Connection(ReadOnlySpan<byte> type, ReadOnlySpan<byte> sourceId, ReadOnlySpan<byte> destinationId, ReadOnlySpan<byte> sourceOrder);

    /// <summary>The text of a point starts: the first chunk that has a character other than white space.</summary>
    public void BeginItem();

    /// <summary>Text of the open item, cleaned UTF-8, already cut at the limit of the item.</summary>
    public void Append(ReadOnlySpan<byte> text);

    /// <summary>The text of the open item ended in the part. A text that the end of the part cut does not end.</summary>
    public void EndItem();
}
