namespace Sight.Common.Charts;

/// <summary>The kind of an XML event that <see cref="ChartReader"/> reads.</summary>
internal enum ChartEventKind : byte
{
    /// <summary>An event that the reader ignores.</summary>
    Other,

    Start,

    End,

    Text,
}
