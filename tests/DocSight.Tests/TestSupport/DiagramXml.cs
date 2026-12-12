using System.Globalization;
using System.Text;

namespace DocSight.Tests.TestSupport;

/// <summary>Builds SmartArt data parts, the drawings that name them and the packages that hold both, for the tests of drawing parts.</summary>
internal static class DiagramXml
{
    public const string DiagramNamespace = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    public const string DiagramDataType = Md.RelationshipNamespace + "/diagramData";
    public const string DataPath = "word/diagrams/data1.xml";

    /// <summary>One <c>dgm:pt</c> with a <c>dgm:t</c> that holds one paragraph of text.</summary>
    public static string Pt(string text) => PtOf($"<a:p><a:r><a:t>{Md.Xml(text)}</a:t></a:r></a:p>");

    /// <summary>One <c>dgm:pt</c> with a <c>dgm:t</c> that holds the given paragraphs.</summary>
    public static string PtOf(string paragraphs) => $"<dgm:pt modelId=\"{{1}}\"><dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/>{paragraphs}</dgm:t></dgm:pt>";

    /// <summary>A <c>dgm:pt</c> without text, as a connector or a transition has.</summary>
    public const string PtWithoutText = "<dgm:pt modelId=\"{2}\" type=\"parTrans\"><dgm:prSet/><dgm:spPr/></dgm:pt>";

    /// <summary>A data part whose point list is the given XML.</summary>
    public static string Data(params string[] points) =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><dgm:dataModel xmlns:dgm=\"{DiagramNamespace}\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><dgm:ptLst>{string.Concat(points)}</dgm:ptLst></dgm:dataModel>";

    /// <summary>A data part of <paramref name="count"/> points with the text <c>P1</c>, <c>P2</c>, ...</summary>
    public static string Numbered(int count) => Data([.. Enumerable.Range(1, count).Select(static i => Pt(string.Create(CultureInfo.InvariantCulture, $"P{i}")))]);

    /// <summary>A drawing that names the data part by <paramref name="id"/>, with alt text that must not be written.</summary>
    public static string Drawing(string id = "rIdD") =>
        $"<w:drawing><wp:inline><wp:docPr id=\"1\" name=\"Diagram\" descr=\"A cycle\"/><a:graphic><a:graphicData><dgm:relIds xmlns:dgm=\"{DiagramNamespace}\" r:dm=\"{id}\" r:lo=\"rIdL\"/></a:graphicData></a:graphic></wp:inline></w:drawing>";

    /// <summary>A run that holds <see cref="Drawing"/>.</summary>
    public static string Run(string id = "rIdD", string runProperties = "") =>
        $"<w:r>{(runProperties.Length > 0 ? $"<w:rPr>{runProperties}</w:rPr>" : "")}{Drawing(id)}</w:r>";

    /// <summary>The paragraph of a body that holds only the drawing.</summary>
    public static string Para(string id = "rIdD") => Md.P(Run(id));

    /// <summary>The relationships of a part with one relationship.</summary>
    public static string Rels(string id = "rIdD", string type = DiagramDataType, string target = "diagrams/data1.xml", bool external = false) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + $"<Relationship Id=\"{id}\" Type=\"{type}\" Target=\"{Md.Xml(target)}\"{(external ? " TargetMode=\"External\"" : "")}/></Relationships>";

    /// <summary>A package whose main part holds <paramref name="body"/> and whose data part is at <see cref="DataPath"/>.</summary>
    public static byte[] Doc(string body, string? data = null, string? relationships = null) =>
        Pack(body, data is null ? [] : [(DataPath, Encoding.UTF8.GetBytes(data))], relationships ?? Rels());

    /// <summary>A package with the given extra parts. Each part is deflated.</summary>
    public static byte[] Pack(string body, IEnumerable<(string Name, byte[] Content)> parts, string relationships)
    {
        DocxBuilder builder = DocxBuilder.Standard(Md.DocumentXml(body)).Add("word/_rels/document.xml.rels", relationships);
        foreach ((string name, byte[] content) in parts)
        {
            builder.Add(name, content);
        }

        return builder.ToBytes();
    }
}
