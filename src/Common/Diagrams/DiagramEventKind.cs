namespace Sight.Common.Diagrams;

/// <summary>The kind of an XML event that <see cref="DiagramReader"/> reads.</summary>
internal enum DiagramEventKind : byte
{
    /// <summary>An event that the reader ignores.</summary>
    Other,

    Start,

    End,

    Text,
}
