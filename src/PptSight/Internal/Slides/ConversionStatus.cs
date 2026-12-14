namespace PptSight.Internal.Slides;

/// <summary>The state of a conversion after a call to <see cref="PptxConversion.Pump"/>.</summary>
internal enum ConversionStatus : byte
{
    /// <summary>The conversion wrote some output and has more. Call <see cref="PptxConversion.Pump"/> again.</summary>
    MoreOutput,

    /// <summary>The conversion wrote the whole output.</summary>
    Completed,

    /// <summary>The output reached <c>MaxOutputBytes</c>, and the conversion wrote the truncation notice if it fits.</summary>
    Truncated,
}
