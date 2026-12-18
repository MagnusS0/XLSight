namespace PptSight.Internal.Slides;

internal enum ConversionStatus : byte
{
    /// <summary>The conversion wrote some output and has more. Call <see cref="PptxConversion.Pump"/> again.</summary>
    MoreOutput,

    Completed,

    /// <summary>The output reached <c>MaxOutputBytes</c>, and the conversion wrote the truncation notice if it fits.</summary>
    Truncated,
}
