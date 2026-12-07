using System.Text;

namespace DocSight.Tests.TestSupport;

/// <summary>Builds drawings, pictures and objects, and the relationships that point to images, for the image tests.</summary>
internal static class ImageXml
{
    public const string ImageType = Md.RelationshipNamespace + "/image";
    public const string PictureNamespace = "http://schemas.openxmlformats.org/drawingml/2006/picture";

    /// <summary>Escapes text for an attribute value. A line break becomes a character reference, so the reader sees it.</summary>
    public static string Attr(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("\n", "&#10;", StringComparison.Ordinal);

    /// <summary>The <c>wp:docPr</c> element. A null <paramref name="descr"/> leaves out the attribute.</summary>
    public static string DocPr(string? descr, string extraAttributes = "") =>
        $"<wp:docPr id=\"1\" name=\"Picture 1\"{(descr is null ? "" : $" descr=\"{Attr(descr)}\"")}{extraAttributes}/>";

    /// <summary>The <c>pic:pic</c> element with a blip. <paramref name="blipAttributes"/> is the part inside <c>a:blip</c>.</summary>
    public static string Pic(string blipAttributes = "r:embed=\"rIdImg\"") =>
        $"<a:graphic><a:graphicData><pic:pic xmlns:pic=\"{PictureNamespace}\"><pic:blipFill><a:blip {blipAttributes}/></pic:blipFill></pic:pic></a:graphicData></a:graphic>";

    /// <summary>The <c>w:drawing</c> element of an inline picture.</summary>
    public static string PicDrawing(string? descr, string blipAttributes = "r:embed=\"rIdImg\"") =>
        $"<w:drawing><wp:inline>{DocPr(descr)}{Pic(blipAttributes)}</wp:inline></w:drawing>";

    /// <summary>A run that holds an inline picture.</summary>
    public static string PicRun(string? descr, string blipAttributes = "r:embed=\"rIdImg\"", string runProperties = "") =>
        $"<w:r>{(runProperties.Length > 0 ? $"<w:rPr>{runProperties}</w:rPr>" : "")}{PicDrawing(descr, blipAttributes)}</w:r>";

    /// <summary>A run that holds a VML picture (<c>v:imagedata</c>).</summary>
    public static string VmlRun(string relationshipId = "rIdImg") =>
        $"<w:r><w:pict><v:shape><v:imagedata r:id=\"{relationshipId}\"/></v:shape></w:pict></w:r>";

    /// <summary>A run that holds an embedded object with a preview picture.</summary>
    public static string ObjectRun(string? progId, string? descr = null)
    {
        string progIdAttribute = progId is null ? "" : $" ProgID=\"{Attr(progId)}\"";
        string drawing = descr is null ? "" : $"<w:drawing><wp:inline>{DocPr(descr)}</wp:inline></w:drawing>";
        return $"<w:r><w:object>{drawing}<v:shape><v:imagedata r:id=\"rIdImg\"/></v:shape><o:OLEObject Type=\"Embed\"{progIdAttribute} r:id=\"rIdObj\"/></w:object></w:r>";
    }

    /// <summary>The relationships of the main part, one for each tuple. An external relationship has <c>TargetMode="External"</c>.</summary>
    public static string Rels(params (string Id, string Target, bool External)[] relationships)
    {
        var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        foreach ((string id, string target, bool external) in relationships)
        {
            xml.Append(System.Globalization.CultureInfo.InvariantCulture, $"<Relationship Id=\"{id}\" Type=\"{ImageType}\" Target=\"{Md.Xml(target)}\"{(external ? " TargetMode=\"External\"" : "")}/>");
        }

        return xml.Append("</Relationships>").ToString();
    }

    /// <summary>The relationships of a document with one embedded image (<c>rIdImg</c>, internal) and one linked image (<c>rIdLink</c>, external).</summary>
    public static string StandardRels(string linkTarget = "https://example.com/pic.png") =>
        Rels(("rIdImg", "media/image1.png", false), ("rIdLink", linkTarget, true));

    public static string LinkedBlip => "r:link=\"rIdLink\"";
}
