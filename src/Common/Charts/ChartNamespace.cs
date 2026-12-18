namespace Sight.Common.Charts;

/// <summary>The namespace of an element, as far as <see cref="ChartReader"/> tells them apart.</summary>
internal enum ChartNamespace : byte
{
    /// <summary>Any other namespace. The reader ignores the element.</summary>
    Other,

    /// <summary>DrawingML chart (<c>c:</c>), Transitional or Strict.</summary>
    Chart,

    /// <summary>DrawingML main (<c>a:</c>), the namespace of the rich text of a title.</summary>
    DrawingMain,

    /// <summary>The chart extensions of Office 2013 (<c>c15:</c>), where a filtered list of series is kept.</summary>
    ChartExtension,
}
