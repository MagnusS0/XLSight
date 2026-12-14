using System.Globalization;

namespace PptSight.Tests.TestSupport;

/// <summary>Builds the XML of PresentationML shapes and parts for the tests.</summary>
internal static class Pml
{
    public const string PresentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
    public const string DrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string PackageRelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    public const string P14Namespace = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    public const string SectionExtensionUri = "{521415D9-36F7-43E2-AB2F-B90AF26B5E84}";
    public const string OfficeDocumentType = RelationshipNamespace + "/officeDocument";

    private const string Namespaces =
        $"""xmlns:a="{DrawingNamespace}" xmlns:r="{RelationshipNamespace}" xmlns:p="{PresentationNamespace}" xmlns:p14="{P14Namespace}" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" """;

    private static int s_shapeId;

    public static string Xml(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    /// <summary>A run with one <c>a:t</c>.</summary>
    public static string R(string text) => $"<a:r><a:t>{Xml(text)}</a:t></a:r>";

    /// <summary>A paragraph of plain runs.</summary>
    public static string P(params string[] runs) => $"<a:p>{string.Concat(runs)}</a:p>";

    /// <summary>A text body with one paragraph per argument.</summary>
    public static string TextBody(params string[] paragraphs) =>
        $"<p:txBody><a:bodyPr/><a:lstStyle/>{string.Concat(paragraphs.Select(static text => P(R(text))))}</p:txBody>";

    /// <summary>A shape with a placeholder element. <paramref name="placeholder"/> is the attribute text of <c>p:ph</c>, or <see langword="null"/> for none.</summary>
    public static string Shape(string? placeholder, string textBody, string cNvPrAttributes = "")
    {
        int id = Interlocked.Increment(ref s_shapeId);
        string ph = placeholder is null ? string.Empty : $"<p:ph {placeholder}/>";
        return $"""<p:sp><p:nvSpPr><p:cNvPr id="{id.ToString(CultureInfo.InvariantCulture)}" name="Shape {id.ToString(CultureInfo.InvariantCulture)}" {cNvPrAttributes}/><p:cNvSpPr/><p:nvPr>{ph}</p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="100" cy="100"/></a:xfrm></p:spPr>{textBody}</p:sp>""";
    }

    public static string Title(string text, string type = "title") => Shape($"type=\"{type}\"", TextBody(text));

    public static string Body(string text) => Shape("type=\"body\" idx=\"1\"", TextBody(text));

    public static string TextBox(string text) => Shape(null, TextBody(text));

    public static string Group(params string[] children) =>
        $"""<p:grpSp><p:nvGrpSpPr><p:cNvPr id="900" name="Group"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>{string.Concat(children)}</p:grpSp>""";

    /// <summary>The XML of a slide, a layout or a master: a root element with the shape tree.</summary>
    public static string Part(string root, string shapes, string rootAttributes = "") =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><p:{root} {Namespaces} {rootAttributes}><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>{shapes}</p:spTree></p:cSld></p:{root}>""";

    public static string Slide(string shapes, bool hidden = false) => Part("sld", shapes, hidden ? "show=\"0\"" : string.Empty);

    public static string Relationships(params (string Id, string Type, string Target)[] relationships) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="{PackageRelationshipsNamespace}">"""
        + string.Concat(relationships.Select(static r => $"""<Relationship Id="{r.Id}" Type="{RelationshipNamespace}/{r.Type}" Target="{r.Target}"/>"""))
        + "</Relationships>";
}
