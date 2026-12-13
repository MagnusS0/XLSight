using System.Globalization;
using System.Text;

namespace DocSight.Tests.TestSupport;

/// <summary>Builds chart parts, the drawings that name them and the packages that hold both, for the tests of charts.</summary>
internal static class ChartXml
{
    public const string ChartNamespace = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    public const string ChartType = Md.RelationshipNamespace + "/chart";
    public const string ChartPath = "word/charts/chart1.xml";

    /// <summary>A title element that holds one paragraph for each text.</summary>
    public static string Title(params string[] paragraphs) =>
        $"<c:title><c:tx><c:rich><a:bodyPr/>{string.Concat(paragraphs.Select(static t => $"<a:p><a:r><a:t>{Md.Xml(t)}</a:t></a:r></a:p>"))}</c:rich></c:tx></c:title>";

    /// <summary>The points of a cache, each with the given index.</summary>
    public static string Points(params (int Index, string Value)[] points) =>
        string.Concat(points.Select(static p => $"<c:pt idx=\"{p.Index.ToString(CultureInfo.InvariantCulture)}\"><c:v>{Md.Xml(p.Value)}</c:v></c:pt>"));

    /// <summary>The points of a cache with the indexes 0, 1, 2, ...</summary>
    public static string Points(params string[] values) => Points([.. values.Select(static (v, i) => (i, v))]);

    /// <summary>A series with a name, category points and value points (XML from <see cref="Points(string[])"/>).</summary>
    public static string Ser(string name, string categories, string values) =>
        $"<c:ser><c:tx><c:strRef><c:strCache>{Points(name)}</c:strCache></c:strRef></c:tx><c:cat><c:strRef><c:strCache>{categories}</c:strCache></c:strRef></c:cat><c:val><c:numRef><c:numCache>{values}</c:numCache></c:numRef></c:val></c:ser>";

    /// <summary>A chart part: <paramref name="title"/> before the plot area, a category axis with <paramref name="axisTitle"/>, and the series.</summary>
    public static string Part(string title, string axisTitle, params string[] series) =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><c:chartSpace xmlns:c=\"{ChartNamespace}\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><c:chart>{title}<c:plotArea><c:barChart>{string.Concat(series)}</c:barChart><c:catAx>{axisTitle}</c:catAx></c:plotArea></c:chart></c:chartSpace>";

    /// <summary>A chart part with <paramref name="series"/> series of <paramref name="rows"/> rows: categories <c>c0</c>, ... (or <paramref name="cell"/>) and values <c>s.i</c>.</summary>
    public static string Grid(int rows, int series, string cell = "")
    {
        string categories = Points([.. Enumerable.Range(0, rows).Select(i => cell.Length > 0 ? cell : string.Create(CultureInfo.InvariantCulture, $"c{i}"))]);
        return Part(
            "",
            "",
            [.. Enumerable.Range(0, series).Select(s => Ser(string.Create(CultureInfo.InvariantCulture, $"s{s}"), categories, Points([.. Enumerable.Range(0, rows).Select(i => cell.Length > 0 ? cell : string.Create(CultureInfo.InvariantCulture, $"{s}.{i}"))])))]);
    }

    /// <summary>A run that holds a drawing that names the chart part by <paramref name="id"/>, with alt text that must not be written.</summary>
    public static string Run(string id = "rIdC", string runProperties = "") =>
        $"<w:r>{(runProperties.Length > 0 ? $"<w:rPr>{runProperties}</w:rPr>" : "")}<w:drawing><wp:inline><wp:docPr id=\"1\" name=\"Chart\" descr=\"A chart\"/><a:graphic><a:graphicData><c:chart xmlns:c=\"{ChartNamespace}\" r:id=\"{id}\"/></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";

    /// <summary>The paragraph of a body that holds only the chart drawing.</summary>
    public static string Para() => Md.P(Run());

    /// <summary>The relationships of a part with one chart relationship.</summary>
    public static string Rels() => DiagramXml.Rels("rIdC", ChartType, "charts/chart1.xml");

    /// <summary>A package whose main part holds <paramref name="body"/> and whose chart part is at <see cref="ChartPath"/>.</summary>
    public static byte[] Doc(string body, string chart, string? relationships = null) =>
        DiagramXml.Pack(body, [(ChartPath, Encoding.UTF8.GetBytes(chart))], relationships ?? Rels());
}
