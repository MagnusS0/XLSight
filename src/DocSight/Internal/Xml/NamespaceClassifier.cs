using Sight.Common.Xml;

namespace DocSight.Internal.Xml;

/// <summary>Maps namespace URIs to <see cref="NsClass"/> values.</summary>
internal static class NamespaceClassifier
{
    // The URIs match the constants in anydoc's package/xml.rs. A Strict URI is the Transitional
    // URI re-rooted under http://purl.oclc.org/ooxml/ with the "2006" segment dropped.
    private const int MaxUriBytes = 128;

    private static readonly (byte[] Uri, NsClass Class)[] s_known =
    [
        ("http://schemas.openxmlformats.org/wordprocessingml/2006/main"u8.ToArray(), NsClass.W),
        ("http://purl.oclc.org/ooxml/wordprocessingml/main"u8.ToArray(), NsClass.W),
        ("http://schemas.openxmlformats.org/officeDocument/2006/relationships"u8.ToArray(), NsClass.R),
        ("http://purl.oclc.org/ooxml/officeDocument/relationships"u8.ToArray(), NsClass.R),
        ("http://schemas.openxmlformats.org/officeDocument/2006/math"u8.ToArray(), NsClass.M),
        ("http://purl.oclc.org/ooxml/officeDocument/math"u8.ToArray(), NsClass.M),
        ("http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing"u8.ToArray(), NsClass.WP),
        ("http://purl.oclc.org/ooxml/drawingml/wordprocessingDrawing"u8.ToArray(), NsClass.WP),
        ("http://schemas.openxmlformats.org/drawingml/2006/main"u8.ToArray(), NsClass.A),
        ("http://purl.oclc.org/ooxml/drawingml/main"u8.ToArray(), NsClass.A),
        ("http://schemas.openxmlformats.org/drawingml/2006/picture"u8.ToArray(), NsClass.Pic),
        ("http://purl.oclc.org/ooxml/drawingml/picture"u8.ToArray(), NsClass.Pic),
        ("http://schemas.openxmlformats.org/drawingml/2006/chart"u8.ToArray(), NsClass.Chart),
        ("http://purl.oclc.org/ooxml/drawingml/chart"u8.ToArray(), NsClass.Chart),
        ("http://schemas.openxmlformats.org/drawingml/2006/diagram"u8.ToArray(), NsClass.Dgm),
        ("http://purl.oclc.org/ooxml/drawingml/diagram"u8.ToArray(), NsClass.Dgm),
        ("http://schemas.openxmlformats.org/markup-compatibility/2006"u8.ToArray(), NsClass.MC),
        ("urn:schemas-microsoft-com:vml"u8.ToArray(), NsClass.V),
        ("urn:schemas-microsoft-com:office:office"u8.ToArray(), NsClass.O),
        ("urn:schemas-microsoft-com:office:word"u8.ToArray(), NsClass.W10),
        ("http://schemas.microsoft.com/office/word/2010/wordprocessingShape"u8.ToArray(), NsClass.Wps),
        ("http://schemas.microsoft.com/office/word/2010/wordprocessingGroup"u8.ToArray(), NsClass.Wpg),
        ("http://schemas.microsoft.com/office/word/2010/wordml"u8.ToArray(), NsClass.W14),
        ("http://schemas.microsoft.com/office/drawing/2017/decorative"u8.ToArray(), NsClass.Adec),
    ];

    /// <summary>Returns the class of a namespace URI. An empty URI undeclares a namespace and gives <see cref="NsClass.Unbound"/>.</summary>
    public static NsClass FromUri(ReadOnlySpan<byte> uri)
    {
        if (uri.IsEmpty)
        {
            return NsClass.Unbound;
        }

        foreach ((byte[] known, NsClass cls) in s_known)
        {
            if (known.Length == uri.Length && uri.SequenceEqual(known))
            {
                return cls;
            }
        }

        return NsClass.Other;
    }

    /// <summary>
    /// Returns the class of a namespace URI as it appears in an attribute value. The method decodes entity and
    /// character references first, because the namespace is the decoded value. A value longer than
    /// 128 bytes is <see cref="NsClass.Other"/>, because no namespace that DocSight reads is that long.
    /// </summary>
    public static NsClass FromRawValue(ReadOnlySpan<byte> rawValue)
    {
        if (rawValue.Length > MaxUriBytes)
        {
            return NsClass.Other;
        }

        if (!Utf8XmlText.NeedsDecoding(rawValue))
        {
            return FromUri(rawValue);
        }

        Span<byte> decoded = stackalloc byte[MaxUriBytes];
        int length = Utf8XmlText.Decode(rawValue, decoded);
        return FromUri(decoded[..length]);
    }

    /// <summary>
    /// Determines whether DocSight understands a namespace for the purpose of
    /// <c>mc:Choice Requires</c>. Math, relationships, Word 2010 extensions and Word VML are not understood.
    /// </summary>
    public static bool IsUnderstood(NsClass cls) =>
        cls is NsClass.W or NsClass.A or NsClass.Pic or NsClass.Chart or NsClass.Dgm or NsClass.WP
            or NsClass.MC or NsClass.V or NsClass.O or NsClass.Wps or NsClass.Wpg;
}
