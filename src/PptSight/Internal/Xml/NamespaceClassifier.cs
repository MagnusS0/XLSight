using Sight.Common.Xml;

namespace PptSight.Internal.Xml;

/// <summary>Maps namespace URIs to <see cref="NsClass"/> values.</summary>
internal static class NamespaceClassifier
{
    // A Strict URI is the Transitional URI re-rooted under http://purl.oclc.org/ooxml/ with the "2006" segment dropped.
    private const int MaxUriBytes = 128;

    private static readonly (byte[] Uri, NsClass Class)[] s_known =
    [
        ("http://schemas.openxmlformats.org/presentationml/2006/main"u8.ToArray(), NsClass.P),
        ("http://purl.oclc.org/ooxml/presentationml/main"u8.ToArray(), NsClass.P),
        ("http://schemas.openxmlformats.org/drawingml/2006/main"u8.ToArray(), NsClass.A),
        ("http://purl.oclc.org/ooxml/drawingml/main"u8.ToArray(), NsClass.A),
        ("http://schemas.openxmlformats.org/officeDocument/2006/relationships"u8.ToArray(), NsClass.R),
        ("http://purl.oclc.org/ooxml/officeDocument/relationships"u8.ToArray(), NsClass.R),
        ("http://schemas.openxmlformats.org/markup-compatibility/2006"u8.ToArray(), NsClass.MC),
        ("http://schemas.microsoft.com/office/powerpoint/2010/main"u8.ToArray(), NsClass.P14),
        ("http://schemas.microsoft.com/office/drawing/2010/main"u8.ToArray(), NsClass.A14),
        ("http://schemas.microsoft.com/office/drawing/2017/decorative"u8.ToArray(), NsClass.Adec),
        ("http://schemas.openxmlformats.org/drawingml/2006/chart"u8.ToArray(), NsClass.Chart),
        ("http://purl.oclc.org/ooxml/drawingml/chart"u8.ToArray(), NsClass.Chart),
        ("http://schemas.openxmlformats.org/drawingml/2006/diagram"u8.ToArray(), NsClass.Dgm),
        ("http://purl.oclc.org/ooxml/drawingml/diagram"u8.ToArray(), NsClass.Dgm),
        ("http://schemas.openxmlformats.org/officeDocument/2006/math"u8.ToArray(), NsClass.Math),
        ("http://purl.oclc.org/ooxml/officeDocument/math"u8.ToArray(), NsClass.Math),
        ("http://schemas.microsoft.com/office/powerpoint/2012/main"u8.ToArray(), NsClass.P15),
        ("http://schemas.microsoft.com/office/powerpoint/2018/8/main"u8.ToArray(), NsClass.P188),
        ("http://schemas.microsoft.com/office/drawing/2012/chart"u8.ToArray(), NsClass.C15),
    ];

    // The extended charts have one namespace for each version of the schema: .../office/drawing/2014/chartex, .../office/drawing/2015/9/8/chartex and so on.
    private static ReadOnlySpan<byte> ChartExPrefix => "http://schemas.microsoft.com/office/drawing/"u8;

    private static ReadOnlySpan<byte> ChartExSuffix => "/chartex"u8;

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

        return uri.StartsWith(ChartExPrefix) && uri.EndsWith(ChartExSuffix) ? NsClass.Cx : NsClass.Other;
    }

    /// <summary>
    /// Returns the class of a namespace URI as it appears in an attribute value. The method decodes entity and
    /// character references first, because the namespace is the decoded value. A value longer than
    /// 128 bytes is <see cref="NsClass.Other"/>, because no namespace that PptSight reads is that long.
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
    /// Determines whether PptSight understands a namespace for the purpose of <c>mc:Choice Requires</c>.
    /// The understood namespaces are PresentationML, DrawingML, relationships, the 2010 extensions <c>a14</c> and <c>p14</c>,
    /// and the extended charts. A <c>mc:Choice</c> that requires the extended charts is selected so that PptSight can state that it does not read them
    /// (PS-CHT-06), and the text of its fallback is not written.
    /// </summary>
    public static bool IsUnderstood(NsClass cls) => cls is NsClass.P or NsClass.A or NsClass.R or NsClass.A14 or NsClass.P14 or NsClass.MC or NsClass.Cx;
}
