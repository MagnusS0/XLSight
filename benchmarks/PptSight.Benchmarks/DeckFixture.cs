using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace PptSight.Benchmarks;

/// <summary>A .pptx package held in memory, with the number and size of its slide parts.</summary>
/// <param name="Label">The name shown in the BenchmarkDotNet table.</param>
/// <param name="Package">The package bytes.</param>
/// <param name="SlideCount">The number of slide parts.</param>
/// <param name="SlideXmlBytes">The uncompressed size of all slide parts.</param>
public sealed record DeckFixture(string Label, byte[] Package, int SlideCount, long SlideXmlBytes)
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Rels = "http://schemas.openxmlformats.org/package/2006/relationships";

    public override string ToString() => Label;

    public static DeckFixture[] RealDecks() =>
        [.. BenchEnvironment.Paths(BenchEnvironment.RealDecks).Where(File.Exists).Select(FromFile)];

    /// <summary>Reads a .pptx file from the output folder of the benchmark project.</summary>
    public static DeckFixture Committed(string name) => FromFile(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    public static DeckFixture FromFile(string path)
    {
        using ZipArchive archive = ZipFile.OpenRead(path);
        var slides = archive.Entries.Where(e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)).ToArray();
        string name = Path.GetFileNameWithoutExtension(path);
        if (name.Length > 8)
        {
            name = name[..8];
        }

        return new DeckFixture(
            string.Create(CultureInfo.InvariantCulture, $"{slides.Length} slides {name}"),
            File.ReadAllBytes(path),
            slides.Length,
            slides.Sum(e => e.Length));
    }

    /// <summary>Builds a deck of <paramref name="slides"/> slides. Each has a title and five paragraphs, and every tenth slide has a small table.</summary>
    public static DeckFixture Synthetic(string label, int slides)
    {
        using var package = new MemoryStream();
        long slideBytes = 0;
        using (var archive = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "_rels/.rels", $"""<Relationships xmlns="{Rels}"><Relationship Id="rId1" Type="{R}/officeDocument" Target="ppt/presentation.xml"/></Relationships>""");
            var ids = new StringBuilder();
            var presentationRels = new StringBuilder();
            for (int i = 1; i <= slides; i++)
            {
                ids.Append(CultureInfo.InvariantCulture, $"""<p:sldId id="{255 + i}" r:id="rId{i + 1}"/>""");
                presentationRels.Append(CultureInfo.InvariantCulture, $"""<Relationship Id="rId{i + 1}" Type="{R}/slide" Target="slides/slide{i}.xml"/>""");
            }

            Add(archive, "ppt/presentation.xml", $"""<p:presentation xmlns:p="{P}" xmlns:r="{R}"><p:sldIdLst>{ids}</p:sldIdLst></p:presentation>""");
            Add(archive, "ppt/_rels/presentation.xml.rels", $"""<Relationships xmlns="{Rels}">{presentationRels}</Relationships>""");
            Add(archive, "ppt/slideLayouts/slideLayout1.xml", $"""<p:sldLayout xmlns:p="{P}" xmlns:a="{A}"><p:cSld><p:spTree><p:sp><p:nvSpPr><p:cNvPr id="2" name="Title"/><p:cNvSpPr/><p:nvPr><p:ph type="title"/></p:nvPr></p:nvSpPr><p:txBody><a:p><a:r><a:t>Click to edit Master title style</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:sldLayout>""");
            Add(archive, "ppt/slideLayouts/_rels/slideLayout1.xml.rels", $"""<Relationships xmlns="{Rels}"><Relationship Id="rId1" Type="{R}/slideMaster" Target="../slideMasters/slideMaster1.xml"/></Relationships>""");
            Add(archive, "ppt/slideMasters/slideMaster1.xml", $"""<p:sldMaster xmlns:p="{P}" xmlns:a="{A}"><p:cSld><p:spTree/></p:cSld></p:sldMaster>""");
            for (int i = 1; i <= slides; i++)
            {
                string xml = Slide(i);
                slideBytes += Encoding.UTF8.GetByteCount(xml);
                Add(archive, $"ppt/slides/slide{i}.xml", xml);
                Add(archive, $"ppt/slides/_rels/slide{i}.xml.rels", $"""<Relationships xmlns="{Rels}"><Relationship Id="rId1" Type="{R}/slideLayout" Target="../slideLayouts/slideLayout1.xml"/></Relationships>""");
            }
        }

        return new DeckFixture(label, package.ToArray(), slides, slideBytes);
    }

    private static string Slide(int number)
    {
        var xml = new StringBuilder($"""<p:sld xmlns:p="{P}" xmlns:a="{A}"><p:cSld><p:spTree>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<p:sp><p:nvSpPr><p:cNvPr id="2" name="Title 1"/><p:cNvSpPr/><p:nvPr><p:ph type="title"/></p:nvPr></p:nvSpPr><p:txBody><a:p><a:r><a:t>Slide {number} &amp; its title</a:t></a:r></a:p></p:txBody></p:sp>""");
        xml.Append("""<p:sp><p:nvSpPr><p:cNvPr id="3" name="Content 2"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:txBody>""");
        for (int i = 0; i < 5; i++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:p><a:r><a:rPr b="1"/><a:t>Point {i} </a:t></a:r><a:r><a:rPr i="1"/><a:t>with a second run of text</a:t></a:r></a:p>""");
        }

        xml.Append("</p:txBody></p:sp>");
        if (number % 10 == 0)
        {
            xml.Append("""<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="4" name="Table 3"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><a:graphic><a:graphicData><a:tbl><a:tblGrid><a:gridCol w="100"/><a:gridCol w="100"/></a:tblGrid>""");
            for (int row = 0; row < 3; row++)
            {
                xml.Append("<a:tr h=\"100\"><a:tc><a:txBody><a:p><a:r><a:t>A</a:t></a:r></a:p></a:txBody></a:tc><a:tc><a:txBody><a:p><a:r><a:t>B</a:t></a:r></a:p></a:txBody></a:tc></a:tr>");
            }

            xml.Append("</a:tbl></a:graphicData></a:graphic></p:graphicFrame>");
        }

        return xml.Append("</p:spTree></p:cSld></p:sld>").ToString();
    }

    private static void Add(ZipArchive archive, string name, string content)
    {
        using Stream entry = archive.CreateEntry(name, CompressionLevel.Optimal).Open();
        entry.Write(Encoding.UTF8.GetBytes(content));
    }
}
