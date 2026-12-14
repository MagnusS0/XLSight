namespace DocSight.Internal.Markdown;

/// <summary>
/// The emphasis of a text run that the Markdown writer can express. A caller combines the flags, and
/// <see cref="InlineBuffer.AppendText"/> stores them with the text.
/// </summary>
[Flags]
internal enum EmphasisStyle : byte
{
    /// <summary>No emphasis.</summary>
    None = 0,

    /// <summary>Strong emphasis: <c>**text**</c>.</summary>
    Bold = 1,

    /// <summary>Emphasis: <c>*text*</c>.</summary>
    Italic = 2,

    /// <summary>Strikethrough: <c>~~text~~</c>.</summary>
    Strike = 4,
}
