using System.Globalization;

namespace DocSight.Internal.Xml;

/// <summary>Parsers for the raw attribute values of simple WordprocessingML types.</summary>
internal static class OoxmlValues
{
    /// <summary>
    /// Reads an <c>ST_OnOff</c> value from a toggle element. A missing <c>w:val</c> (an empty span) is true.
    /// The values <c>0</c>, <c>false</c>, <c>off</c> and <c>none</c> are false. Every other value is true.
    /// </summary>
    /// <remarks>
    /// This is the rule of anydoc (<c>on_off</c> in <c>src/formats/docx/styles.rs</c>,
    /// https://github.com/firecrawl/anydoc), so both converters treat unexpected values alike.
    /// </remarks>
    public static bool IsOn(ReadOnlySpan<byte> rawValue) =>
        !(rawValue.SequenceEqual("0"u8) || rawValue.SequenceEqual("false"u8) || rawValue.SequenceEqual("off"u8) || rawValue.SequenceEqual("none"u8));

    /// <summary>Reads a non-negative decimal integer. A sign, white space or a value over <see cref="int.MaxValue"/> fails.</summary>
    public static bool TryParseNonNegative(ReadOnlySpan<byte> rawValue, out int value) =>
        int.TryParse(rawValue, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    /// <summary>Reads a decimal 32-bit integer that can have a sign. White space or a value outside the range of <see cref="int"/> fails.</summary>
    public static bool TryParseInt32(ReadOnlySpan<byte> rawValue, out int value) =>
        int.TryParse(rawValue, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// Reads an <c>outlineLvl</c> value as a heading level. Values 0 to 8 give the levels 1 to 9. A value
    /// of 9 or more means body text and gives 0 (MD-BLK-01).
    /// </summary>
    /// <returns><see langword="false"/> when the value is not a non-negative integer.</returns>
    public static bool TryParseOutlineAsHeadingLevel(ReadOnlySpan<byte> rawValue, out int level)
    {
        if (!TryParseNonNegative(rawValue, out int value))
        {
            level = 0;
            return false;
        }

        level = value < 9 ? value + 1 : 0;
        return true;
    }
}
