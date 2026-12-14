namespace PptSight.Internal.Slides;

/// <summary>The characters around an automatic number. Markdown writes a period whatever the scheme, so the delimiter only tells a run of numbers from another.</summary>
internal enum NumberDelimiter : byte
{
    /// <summary><c>1.</c></summary>
    Period,

    /// <summary><c>1)</c></summary>
    ParenRight,

    /// <summary><c>(1)</c></summary>
    ParenBoth,

    /// <summary><c>1</c></summary>
    Plain,
}
