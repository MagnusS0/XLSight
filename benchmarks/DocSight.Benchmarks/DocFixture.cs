using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace DocSight.Benchmarks;

/// <summary>A .docx package held in memory, with the size of its main document part.</summary>
/// <param name="Label">The name shown in the BenchmarkDotNet table.</param>
/// <param name="Package">The package bytes.</param>
/// <param name="XmlBytes">The uncompressed size of <c>word/document.xml</c>.</param>
/// <param name="Path">The file the package came from, or <see langword="null"/> for a synthetic package.</param>
public sealed record DocFixture(string Label, byte[] Package, long XmlBytes, string? Path)
{
    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    public override string ToString() => Label;

    public static DocFixture[] RealDocuments() =>
        [.. BenchEnvironment.Paths(BenchEnvironment.RealDocuments).Where(File.Exists).Select(FromFile)];

    public static long XmlLength(string path)
    {
        using ZipArchive archive = ZipFile.OpenRead(path);
        return archive.GetEntry("word/document.xml")!.Length;
    }

    public static DocFixture FromFile(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        long xmlBytes = XmlLength(path);
        string name = System.IO.Path.GetFileName(path);
        if (name.Length > 8)
        {
            name = name[..8];
        }

        return new DocFixture(string.Create(CultureInfo.InvariantCulture, $"{xmlBytes / 1_000_000.0:F0}MB {name}"), bytes, xmlBytes, path);
    }

    /// <summary>Builds a package of <paramref name="paragraphs"/> two-run paragraphs, with a small table every 500.</summary>
    public static DocFixture Synthetic(string label, int paragraphs)
    {
        var xml = new StringBuilder($"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="{WordNamespace}"><w:body>""");
        for (int i = 0; i < paragraphs; i++)
        {
            if (i % 500 == 499)
            {
                xml.Append("<w:tbl><w:tr><w:tc><w:p><w:r><w:t>Cell A</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Cell B</w:t></w:r></w:p></w:tc></w:tr>")
                    .Append("<w:tr><w:tc><w:p><w:r><w:t>1</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>2</w:t></w:r></w:p></w:tc></w:tr></w:tbl>");
            }

            xml.Append("<w:p w:rsidR=\"00A1B2C3\"><w:r><w:rPr><w:b/></w:rPr><w:t xml:space=\"preserve\">Paragraph ")
                .Append(i).Append(" &amp; text</w:t></w:r><w:r><w:rPr><w:i/></w:rPr><w:t>second run of the paragraph</w:t></w:r></w:p>");
        }

        xml.Append("</w:body></w:document>");
        byte[] xmlBytes = Encoding.UTF8.GetBytes(xml.ToString());

        const string Rels = """<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""";
        using var package = new MemoryStream();
        using (var archive = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (Stream rels = archive.CreateEntry("_rels/.rels").Open())
            {
                rels.Write(Encoding.UTF8.GetBytes(Rels));
            }

            using Stream entry = archive.CreateEntry("word/document.xml", CompressionLevel.Optimal).Open();
            entry.Write(xmlBytes);
        }

        return new DocFixture(label, package.ToArray(), xmlBytes.Length, null);
    }
}
