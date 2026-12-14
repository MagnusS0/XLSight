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

    /// <summary>A run with direct properties. <paramref name="properties"/> is the attribute text of <c>a:rPr</c>, <paramref name="children"/> its content.</summary>
    public static string Run(string text, string properties = "", string children = "") =>
        $"<a:r><a:rPr lang=\"en-US\" {properties}>{children}</a:rPr><a:t>{Xml(text)}</a:t></a:r>";

    public static string Br() => "<a:br><a:rPr lang=\"en-US\"/></a:br>";

    public static string Field(string type, string cached) =>
        $"<a:fld id=\"{{B2A6F1D0-0000-4000-8000-000000000001}}\" type=\"{type}\"><a:rPr lang=\"en-US\"/><a:t>{Xml(cached)}</a:t></a:fld>";

    /// <summary>The <c>a:hlinkClick</c> child of a run properties element.</summary>
    public static string HlinkClick(string relationshipId, string? action = null) =>
        action is null ? $"<a:hlinkClick r:id=\"{relationshipId}\"/>" : $"<a:hlinkClick r:id=\"{relationshipId}\" action=\"{action}\"/>";

    /// <summary>A text box whose paragraphs are given as XML.</summary>
    public static string Box(params string[] paragraphs) =>
        Shape(null, $"<p:txBody><a:bodyPr/><a:lstStyle/>{string.Concat(paragraphs)}</p:txBody>");

    public static string Title(string text, string type = "title") => Shape($"type=\"{type}\"", TextBody(text));

    public static string Body(string text) => Shape("type=\"body\" idx=\"1\"", TextBody(text));

    public static string TextBox(string text) => Shape(null, TextBody(text));

    public static string Group(params string[] children) =>
        $"""<p:grpSp><p:nvGrpSpPr><p:cNvPr id="900" name="Group"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>{string.Concat(children)}</p:grpSp>""";

    /// <summary>The XML of a slide, a layout or a master: a root element with the shape tree.</summary>
    public static string Part(string root, string shapes, string rootAttributes = "") =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><p:{root} {Namespaces} {rootAttributes}><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>{shapes}</p:spTree></p:cSld></p:{root}>""";

    /// <summary>The XML of a slide master: the shape tree and, when given, <c>p:txStyles</c>.</summary>
    public static string Master(string shapes, string? textStyles) =>
        Part("sldMaster", shapes).Replace("</p:cSld>", "</p:cSld>" + (textStyles is null ? string.Empty : $"<p:txStyles>{textStyles}</p:txStyles>"), StringComparison.Ordinal);

    /// <summary>A text style of a master: the XML of its levels, such as <c>&lt;a:lvl1pPr&gt;...</c>.</summary>
    public static string Style(string name, string levels) => $"<p:{name}>{levels}</p:{name}>";

    /// <summary>A level of a text style, with the bullet XML inside.</summary>
    public static string Level(int level, string bullet = "", string attributes = "") =>
        $"<a:lvl{level}pPr {attributes}>{bullet}</a:lvl{level}pPr>";

    /// <summary>A paragraph with the properties <paramref name="properties"/> (attributes of <c>a:pPr</c>) and <paramref name="bullet"/> inside it.</summary>
    public static string Para(string text, string bullet = "", string properties = "") =>
        $"<a:p><a:pPr {properties}>{bullet}</a:pPr>{R(text)}</a:p>";

    /// <summary>A text body with the given <c>a:lstStyle</c> content and paragraphs.</summary>
    public static string BodyOf(string lstStyle, params string[] paragraphs) =>
        $"<p:txBody><a:bodyPr/><a:lstStyle>{lstStyle}</a:lstStyle>{string.Concat(paragraphs)}</p:txBody>";

    public const string BulletChar = "<a:buChar char=\"•\"/>";
    public const string NoBullet = "<a:buNone/>";

    public static string AutoNum(string type = "arabicPeriod", int? startAt = null) =>
        startAt is null ? $"<a:buAutoNum type=\"{type}\"/>" : $"<a:buAutoNum type=\"{type}\" startAt=\"{startAt}\"/>";

    public static string Slide(string shapes, bool hidden = false) => Part("sld", shapes, hidden ? "show=\"0\"" : string.Empty);

    /// <summary>A relationships part from the XML of its relationships.</summary>
    public static string RelationshipsOf(params string[] relationships) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="{PackageRelationshipsNamespace}">{string.Concat(relationships)}</Relationships>""";

    public static string LayoutRelationship(string id = "rId1") =>
        $"""<Relationship Id="{id}" Type="{RelationshipNamespace}/slideLayout" Target="../slideLayouts/slideLayout1.xml"/>""";

    public static string ExternalRelationship(string id, string target) =>
        $"""<Relationship Id="{id}" Type="{RelationshipNamespace}/hyperlink" Target="{Xml(target).Replace("\"", "&quot;", StringComparison.Ordinal)}" TargetMode="External"/>""";

    public static string SlideRelationship(string id, string target) =>
        $"""<Relationship Id="{id}" Type="{RelationshipNamespace}/slide" Target="{target}"/>""";

    public static string Relationships(params (string Id, string Type, string Target)[] relationships) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="{PackageRelationshipsNamespace}">"""
        + string.Concat(relationships.Select(static r => $"""<Relationship Id="{r.Id}" Type="{RelationshipNamespace}/{r.Type}" Target="{r.Target}"/>"""))
        + "</Relationships>";
}
