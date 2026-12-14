namespace PptSight.Internal.Slides;

/// <summary>The numerals of an automatic number. Markdown writes every number as a decimal, so the format only tells a run of numbers from another.</summary>
internal enum NumberFormat : byte
{
    Arabic,
    RomanLower,
    RomanUpper,
    AlphaLower,
    AlphaUpper,
}
