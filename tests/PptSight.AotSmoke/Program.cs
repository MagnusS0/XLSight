using System.IO.Compression;
using System.Text;
using PptSight;

// Touches every public type, so the trimmer and the AOT compiler analyze them.
var options = new PptxMarkdownOptions
{
    MaxOutputBytes = 1024,
    ImageBaseUrl = "https://example.com/deck/",
    Slides = new SlideRange(2, 4),
};

var result = new PptxMarkdownResult
{
    SlideCount = 4,
    SlidesWritten = 3,
    LastCompleteSlide = 4,
    DamagedSlideCount = 0,
    BytesWritten = 0,
    BlockCount = 0,
    IsTruncated = false,
};

var error = new PptSightException(PptSightErrorKind.InvalidPackage, "smoke");

Console.WriteLine($"{options.Slides} {result.SlideCount} {error.Kind}");
bool typesOk = error.Kind == PptSightErrorKind.InvalidPackage && options.Slides == new SlideRange(2, 4);

// Opens a presentation of one slide and converts it, so that the package, XML and Markdown code is analyzed too.
const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
const string Rels = "http://schemas.openxmlformats.org/package/2006/relationships";
(string Name, string Content)[] parts =
[
    ("_rels/.rels", $"""<Relationships xmlns="{Rels}"><Relationship Id="rId1" Type="{R}/officeDocument" Target="ppt/presentation.xml"/></Relationships>"""),
    ("ppt/presentation.xml", $"""<p:presentation xmlns:p="{P}" xmlns:r="{R}"><p:sldIdLst><p:sldId id="256" r:id="rId2"/></p:sldIdLst></p:presentation>"""),
    ("ppt/_rels/presentation.xml.rels", $"""<Relationships xmlns="{Rels}"><Relationship Id="rId2" Type="{R}/slide" Target="slides/slide1.xml"/></Relationships>"""),
    ("ppt/slides/slide1.xml", $"""<p:sld xmlns:p="{P}" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><p:cSld><p:spTree><p:sp><p:nvSpPr><p:cNvPr id="2" name="T"/><p:cNvSpPr/><p:nvPr><p:ph type="title"/></p:nvPr></p:nvSpPr><p:txBody><a:p><a:r><a:t>Smoke</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:sld>"""),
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
string markdown = document.ConvertToString();
Console.WriteLine(markdown);
return typesOk && string.Equals(markdown, "# Slide 1: Smoke\n", StringComparison.Ordinal) ? 0 : 1;
