namespace Sight.Common.Charts;

/// <summary>The kind of an XML event that <see cref="ChartReader"/> reads.</summary>
internal enum ChartEventKind : byte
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
