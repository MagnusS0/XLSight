using System.Runtime.InteropServices;

namespace Sight.Common.Xml;

/// <summary>
/// Enumerates the attributes in the raw attribute region of a start tag.
/// </summary>
/// <remarks>
/// Values are returned raw, without quotes and without entity decoding. Enumeration stops at the
/// first malformed attribute, so a damaged tag yields the attributes before the damage. Repeated
/// attributes are all returned in document order.
/// </remarks>
[StructLayout(LayoutKind.Auto)]
internal ref struct XmlAttributeReader
{
    private ReadOnlySpan<byte> _remaining;

    /// <summary>Creates a reader over the bytes between the tag name and the closing bracket.</summary>
    public XmlAttributeReader(ReadOnlySpan<byte> attributeRegion)
    {
        _remaining = attributeRegion;
        Name = default;
        RawValue = default;
    }

    /// <summary>Gets the qualified name of the current attribute.</summary>
    public ReadOnlySpan<byte> Name { get; private set; }

    /// <summary>Gets the raw value of the current attribute.</summary>
    public ReadOnlySpan<byte> RawValue { get; private set; }

    /// <summary>Gets the local part of <see cref="Name"/>.</summary>
    public readonly ReadOnlySpan<byte> LocalName => Name[(Name.IndexOf((byte)':') + 1)..];

    /// <summary>Gets the prefix of <see cref="Name"/>, or an empty span when it has none.</summary>
    public readonly ReadOnlySpan<byte> Prefix
    {
        get
        {
            int colon = Name.IndexOf((byte)':');
            return colon < 0 ? default : Name[..colon];
        }
    }

    /// <summary>Advances to the next attribute.</summary>
    /// <returns><see langword="false"/> when no further well-formed attribute exists.</returns>
    public bool MoveNext()
    {
        ReadOnlySpan<byte> rest = _remaining.TrimStart(" \t\r\n"u8);
        int equals = rest.IndexOf((byte)'=');
        if (equals <= 0)
        {
            _remaining = default;
            return false;
        }

        ReadOnlySpan<byte> name = rest[..equals].TrimEnd(" \t\r\n"u8);
        if (name.ContainsAny(" \t\r\n"u8))
        {
            // An attribute without a value, such as "a" in <x a b="1">, is malformed.
            _remaining = default;
            return false;
        }

        ReadOnlySpan<byte> afterEquals = rest[(equals + 1)..].TrimStart(" \t\r\n"u8);
        if (afterEquals.IsEmpty || afterEquals[0] is not ((byte)'"' or (byte)'\''))
        {
            _remaining = default;
            return false;
        }

        byte quote = afterEquals[0];
        int close = afterEquals[1..].IndexOf(quote);
        if (close < 0 || name.IsEmpty)
        {
            _remaining = default;
            return false;
        }

        Name = name;
        RawValue = afterEquals.Slice(1, close);
        _remaining = afterEquals[(close + 2)..];
        return true;
    }
}
