using System.Globalization;
using Sight.Common.Xml;

namespace PptSight.Internal.Xml;

/// <summary>Parsers for the raw attribute values of simple PresentationML types.</summary>
internal static class OoxmlValues
{
    /// <summary>
    /// Reads an <c>xsd:boolean</c> attribute. The values <c>0</c>, <c>false</c>, <c>off</c> and <c>none</c> are false,
    /// also when entity or character references spell them. Every other value is true.
    /// </summary>
    public static bool IsOn(ReadOnlySpan<byte> rawValue) => !IsOffToken(Decoded(rawValue));

    /// <summary>
    /// Tests whether an attribute value of an enumerated type is <paramref name="token"/>. A value with entity or character
    /// references is decoded first, so <c>b&amp;#101;gin</c> is <c>begin</c>.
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
    /// without a copy.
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

    /// <summary>Reads a non-negative decimal integer. A sign, white space or a value over <see cref="int.MaxValue"/> fails.</summary>
    public static bool TryParseNonNegative(ReadOnlySpan<byte> rawValue, out int value) =>
        int.TryParse(Decoded(rawValue), NumberStyles.None, CultureInfo.InvariantCulture, out value);

    /// <summary>Reads an unsigned decimal 32-bit integer, such as a slide id or a placeholder index.</summary>
    public static bool TryParseUInt32(ReadOnlySpan<byte> rawValue, out uint value) =>
        uint.TryParse(Decoded(rawValue), NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
