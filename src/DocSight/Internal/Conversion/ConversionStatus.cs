namespace DocSight.Internal.Conversion;

/// <summary>The state of a conversion after a call to <see cref="DocxConversion.Pump"/>.</summary>
internal enum ConversionStatus : byte
{
    /// <summary>The conversion wrote some output and has more. Call <see cref="DocxConversion.Pump"/> again.</summary>
    MoreOutput,

    /// <summary>The conversion wrote the whole document.</summary>
    Completed,

    /// <summary>The output reached <c>MaxOutputBytes</c>, and the conversion wrote the truncation notice if it fits.</summary>
    Truncated,
}
