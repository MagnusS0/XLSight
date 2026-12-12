using System.Globalization;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;

namespace DocSight.Tests.TestSupport;

/// <summary>Builds styles parts and reads them into a <see cref="StyleTable"/>.</summary>
internal static class StyleXml
{
    /// <summary>Wraps style elements in <c>w:styles</c>.</summary>
    public static string StylesPart(string body, string wordNamespace = DocxBuilder.TransitionalWordNamespace) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:styles xmlns:w="{wordNamespace}">{body}</w:styles>""";

    public static string DocDefaults(string runProperties) =>
        $"<w:docDefaults><w:rPrDefault><w:rPr>{runProperties}</w:rPr></w:rPrDefault></w:docDefaults>";

    /// <summary>Builds a <c>w:style</c> element. Child order follows the schema: name, basedOn, pPr, rPr.</summary>
    public static string Style(
        string id,
        string type = "paragraph",
        string? name = null,
        string? basedOn = null,
        string paragraphProperties = "",
        string runProperties = "",
        bool isDefault = false)
    {
        var xml = new StringBuilder();
        xml.Append(CultureInfo.InvariantCulture, $"""<w:style w:type="{type}"{(isDefault ? " w:default=\"1\"" : "")} w:styleId="{id}">""");
        if (name is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<w:name w:val="{name}"/>""");
        }

        if (basedOn is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<w:basedOn w:val="{basedOn}"/>""");
        }

        if (paragraphProperties.Length > 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<w:pPr>{paragraphProperties}</w:pPr>");
        }

        if (runProperties.Length > 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<w:rPr>{runProperties}</w:rPr>");
        }

        return xml.Append("</w:style>").ToString();
    }

    public static StyleTable Read(string xml, DocxLimits? limits = null, int? chunkSize = null)
    {
        using XmlPart part = XmlEventSupport.OpenPart(xml, chunkSize);
        return StyleTable.Read(part, limits ?? DocxLimits.Default);
    }

    /// <summary>Reads <paramref name="body"/> wrapped in <c>w:styles</c>.</summary>
    public static StyleTable ReadStyles(string body, DocxLimits? limits = null) => Read(StylesPart(body), limits);

    public static int Find(this StyleTable table, string id) =>
        table.TryFind(Encoding.UTF8.GetBytes(id), out int index) ? index : -1;
}
