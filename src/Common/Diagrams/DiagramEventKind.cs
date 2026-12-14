namespace Sight.Common.Diagrams;

/// <summary>The kind of an XML event that <see cref="DiagramReader"/> reads.</summary>
internal enum DiagramEventKind : byte
{
    /// <summary>An event that the reader ignores.</summary>
    Other,

    /// <summary>An element starts.</summary>
    Start,

    /// <summary>An element ends.</summary>
    End,

    /// <summary>Character data.</summary>
    Text,
}
