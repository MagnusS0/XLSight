using System.IO.Compression;
using System.Text;
using PptSight;

// Touches every public type, so the trimmer and the AOT compiler analyze them.
var options = new PptxMarkdownOptions
{
    MaxOutputBytes = 1024,
    ImageBaseUrl = "https://example.com/deck/",
    Slides = new SlideRange(2, 4),
    IncludeComments = true,
};

var result = new PptxMarkdownResult
{
    SlideCount = 4,
    SlidesWritten = 3,
    LastCompleteSlide = 4,
    NextSlide = 0,
    DamagedSlideCount = 0,
    BytesWritten = 0,
    BlockCount = 0,
    IsTruncated = false,
};

var error = new PptSightException(PptSightErrorKind.InvalidPackage, "smoke");

Console.WriteLine($"{options.Slides} {result.SlideCount} {error.Kind}");
bool typesOk = error.Kind == PptSightErrorKind.InvalidPackage && options.Slides == new SlideRange(2, 4);

// Opens a presentation of one slide, with an object, a chart and a comment, and converts it, so that the package, XML and Markdown code is analyzed too.
const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
const string Rels = "http://schemas.openxmlformats.org/package/2006/relationships";
(string Name, string Content)[] parts =
[
    ("_rels/.rels", $"""<Relationships xmlns="{Rels}"><Relationship Id="rId1" Type="{R}/officeDocument" Target="ppt/presentation.xml"/></Relationships>"""),
    ("ppt/presentation.xml", $"""<p:presentation xmlns:p="{P}" xmlns:r="{R}"><p:sldIdLst><p:sldId id="256" r:id="rId2"/></p:sldIdLst></p:presentation>"""),
    ("ppt/_rels/presentation.xml.rels", $"""<Relationships xmlns="{Rels}"><Relationship Id="rId2" Type="{R}/slide" Target="slides/slide1.xml"/><Relationship Id="rId3" Type="{R}/commentAuthors" Target="commentAuthors.xml"/></Relationships>"""),
    ("ppt/commentAuthors.xml", $"""<p:cmAuthorLst xmlns:p="{P}"><p:cmAuthor id="0" name="Ann" initials="A" lastIdx="1" clrIdx="0"/></p:cmAuthorLst>"""),
    ("ppt/slides/_rels/slide1.xml.rels", $"""<Relationships xmlns="{Rels}"><Relationship Id="rId1" Type="{R}/comments" Target="../comments/comment1.xml"/><Relationship Id="rId2" Type="{R}/chart" Target="../charts/chart1.xml"/><Relationship Id="rId3" Type="{R}/image" Target="../media/preview.png"/></Relationships>"""),
    ("ppt/media/preview.png", "not read"),
    ("ppt/charts/chart1.xml", $"""<c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart><c:plotArea><c:barChart><c:ser><c:tx><c:strRef><c:strCache><c:pt idx="0"><c:v>Share</c:v></c:pt></c:strCache></c:strRef></c:tx><c:cat><c:multiLvlStrRef><c:multiLvlStrCache><c:lvl><c:pt idx="0"><c:v>Jan</c:v></c:pt><c:pt idx="1"><c:v>Feb</c:v></c:pt></c:lvl><c:lvl><c:pt idx="0"><c:v>Q1</c:v></c:pt></c:lvl></c:multiLvlStrCache></c:multiLvlStrRef></c:cat><c:val><c:numRef><c:numCache><c:formatCode>0.0%</c:formatCode><c:pt idx="0"><c:v>0.0969</c:v></c:pt><c:pt idx="1"><c:v>0.5</c:v></c:pt></c:numCache></c:numRef></c:val></c:ser></c:barChart><c:scatterChart><c:ser><c:tx><c:strRef><c:strCache><c:pt idx="0"><c:v>Plot</c:v></c:pt></c:strCache></c:strRef></c:tx><c:xVal><c:numRef><c:numCache><c:pt idx="0"><c:v>1.0</c:v></c:pt></c:numCache></c:numRef></c:xVal><c:yVal><c:numRef><c:numCache><c:pt idx="0"><c:v>0.30000000000000004</c:v></c:pt></c:numCache></c:numRef></c:yVal></c:ser></c:scatterChart></c:plotArea></c:chart></c:chartSpace>"""),
    ("ppt/comments/comment1.xml", $"""<p:cmLst xmlns:p="{P}"><p:cm authorId="0" idx="1"><p:pos x="1" y="1"/><p:text>Hi</p:text></p:cm></p:cmLst>"""),
    ("ppt/slides/slide1.xml", $"""<p:sld xmlns:p="{P}" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><p:cSld><p:spTree><p:sp><p:nvSpPr><p:cNvPr id="2" name="T"/><p:cNvSpPr/><p:nvPr><p:ph type="title"/></p:nvPr></p:nvSpPr><p:txBody><a:p><a:r><a:t>Smoke</a:t></a:r></a:p></p:txBody></p:sp><p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="3" name="Object"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><a:graphic><a:graphicData uri="{P}/ole"><p:oleObj progId="Excel.Sheet.12"><p:pic><p:nvPicPr><p:cNvPr id="9" name="p" descr="preview"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip xmlns:r="{R}" r:embed="rId3"/></p:blipFill><p:spPr/></p:pic></p:oleObj></a:graphicData></a:graphic></p:graphicFrame><p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="4" name="Chart"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:r="{R}" r:id="rId2"/></a:graphicData></a:graphic></p:graphicFrame></p:spTree></p:cSld></p:sld>"""),
];

using var package = new MemoryStream();
using (var archive = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
{
    foreach ((string name, string content) in parts)
    {
        using Stream entry = archive.CreateEntry(name).Open();
        entry.Write(Encoding.UTF8.GetBytes(content));
    }
}

package.Position = 0;
using PptxDocument document = PptxDocument.Open(package);
string markdown = document.ConvertToString(new PptxMarkdownOptions { IncludeComments = true });
Console.WriteLine(markdown);

// Lists and copies the picture that the markdown names, so that the image catalog, the lookup and the verified copy are analyzed too.
using var copy = new MemoryStream();
bool imageOk = document.GetImages().Count == 1
    && document.TryGetImage("ppt/media/preview.png", out PptxImage? image)
    && document.CopyImageTo(image, copy) == 8
    && string.Equals(Encoding.UTF8.GetString(copy.ToArray()), "not read", StringComparison.Ordinal);
return typesOk && imageOk && string.Equals(markdown, "# Slide 1: Smoke\n\n> **[PptSight: embedded object (Excel.Sheet.12) not read]**\n\n![preview](ppt/media/preview.png)\n\n|  |  | Share |\n| --- | --- | --- |\n| Q1 | Jan | 9.7% |\n| Q1 | Feb | 50.0% |\n\n| Series | x | y |\n| --- | --- | --- |\n| Plot | 1 | 0.30000000000000004 |\n\n## Comments\n\n- Ann: Hi\n", StringComparison.Ordinal) ? 0 : 1;
