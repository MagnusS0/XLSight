using System.Globalization;
using Sight.Common.Xml;

namespace DocSight.Internal.Xml;

/// <summary>Parsers for the raw attribute values of simple WordprocessingML types.</summary>
internal static class OoxmlValues
{
    /// <summary>
    /// Reads an <c>ST_OnOff</c> value from a toggle element. A missing <c>w:val</c> (an empty span) is true.
    /// The values <c>0</c>, <c>false</c>, <c>off</c> and <c>none</c> are false, also when entity or character references spell them. Every other value is true.
    /// </summary>
    /// <remarks>
    /// This is the rule of anydoc (<c>on_off</c> in <c>src/formats/docx/styles.rs</c>,
    /// https://github.com/firecrawl/anydoc), so both converters treat unexpected values alike.
    /// </remarks>
    public static bool IsOn(ReadOnlySpan<byte> rawValue)
    {
        if (!Utf8XmlText.NeedsDecoding(rawValue))
        {
            return !IsOffToken(rawValue);
        }

        // A character reference can spell an off value, such as "f&#97;lse". Compare the decoded value.
        // A decoded value has at most 5 bytes of interest, but padded references can make the raw value long.
        Span<byte> decoded = rawValue.Length <= 128 ? stackalloc byte[128] : new byte[rawValue.Length];
        return !IsOffToken(decoded[..Utf8XmlText.Decode(rawValue, decoded)]);
    }

    /// <summary>
    /// Tests whether an attribute value of an enumerated type is <paramref name="token"/>. A value without an ampersand is compared as it is.
    /// A value with entity or character references is decoded first, so <c>b&amp;#101;gin</c> is <c>begin</c>.
    /// </summary>
    /// <param name="rawValue">The raw attribute value.</param>
    /// <param name="token">The expected value, in ASCII.</param>
    public static bool IsToken(ReadOnlySpan<byte> rawValue, ReadOnlySpan<byte> token)
    {
        if (!Utf8XmlText.NeedsDecoding(rawValue))
        {
            return rawValue.SequenceEqual(token);
        }

        Span<byte> decoded = rawValue.Length <= 128 ? stackalloc byte[128] : new byte[rawValue.Length];
        return decoded[..Utf8XmlText.Decode(rawValue, decoded)].SequenceEqual(token);
    }

    private static bool IsOffToken(ReadOnlySpan<byte> value) =>
        value.SequenceEqual("0"u8) || value.SequenceEqual("false"u8) || value.SequenceEqual("off"u8) || value.SequenceEqual("none"u8);

    /// <summary>
    /// Returns the attribute value with its entity and character references decoded. A value without an ampersand is returned as it is,
    /// without a copy. Use it before any comparison or parse of a raw attribute value that <see cref="IsOn"/> and <see cref="IsToken"/> do not cover.
    /// </summary>
    /// <param name="rawValue">The raw attribute value.</param>
    public static ReadOnlySpan<byte> Decoded(ReadOnlySpan<byte> rawValue)
    {
        if (!Utf8XmlText.NeedsDecoding(rawValue))
        {
            return rawValue;
        }

        // A value with a reference is rare, so the copy is not on the common path.
        byte[] decoded = new byte[rawValue.Length];
        return decoded.AsSpan(0, Utf8XmlText.Decode(rawValue, decoded));
    }

    /// <summary>Reads a non-negative decimal integer. A sign, white space or a value over <see cref="int.MaxValue"/> fails. References are decoded first.</summary>
    public static bool TryParseNonNegative(ReadOnlySpan<byte> rawValue, out int value) =>
        int.TryParse(Decoded(rawValue), NumberStyles.None, CultureInfo.InvariantCulture, out value);

    /// <summary>Reads a decimal 32-bit integer that can have a sign. White space or a value outside the range of <see cref="int"/> fails. References are decoded first.</summary>
    public static bool TryParseInt32(ReadOnlySpan<byte> rawValue, out int value) =>
        int.TryParse(Decoded(rawValue), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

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
