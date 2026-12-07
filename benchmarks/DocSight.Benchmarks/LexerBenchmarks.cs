using System.IO.Compression;
using System.Text;
using BenchmarkDotNet.Attributes;
using Sight.Common.Xml;

/// <summary>
/// Measures the XML lexer over the deflated <c>word/document.xml</c> of a synthetic document,
/// and compares it with the cost of inflating the same bytes. The difference is the lexing cost.
/// </summary>
[MemoryDiagnoser]
[SimpleJob]
public class LexerBenchmarks
{
    private const int ParagraphCount = 50_000;

    private byte[] _package = null!;

    [GlobalSetup]
    public void Setup()
    {
        var xml = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="urn:w"><w:body>""");
        for (int i = 0; i < ParagraphCount; i++)
        {
            xml.Append("<w:p w:rsidR=\"00A1B2C3\"><w:pPr><w:pStyle w:val=\"Normal\"/></w:pPr>")
                .Append("<w:r><w:rPr><w:b/></w:rPr><w:t xml:space=\"preserve\">Paragraph ").Append(i).Append(" &amp; text</w:t></w:r>")
                .Append("<w:r><w:t>second run of the paragraph</w:t></w:r></w:p>");
        }

        xml.Append("</w:body></w:document>");

        using var package = new MemoryStream();
        using (var archive = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            using Stream entry = archive.CreateEntry("word/document.xml", CompressionLevel.Optimal).Open();
            entry.Write(Encoding.UTF8.GetBytes(xml.ToString()));
        }

        _package = package.ToArray();
    }

    [Benchmark(Baseline = true)]
    public long RawInflate()
    {
        using var archive = new ZipArchive(new MemoryStream(_package), ZipArchiveMode.Read);
        using Stream entry = archive.GetEntry("word/document.xml")!.Open();
        byte[] buffer = new byte[XmlLexer.DefaultReadSize];
        long total = 0;
        int read;
        while ((read = entry.Read(buffer)) > 0)
        {
            total += read;
        }

        return total;
    }

    [Benchmark]
    public long LexInflatedDocument()
    {
        using var archive = new ZipArchive(new MemoryStream(_package), ZipArchiveMode.Read);
        using Stream entry = archive.GetEntry("word/document.xml")!.Open();
        using var lexer = new XmlLexer(entry);
        long tokens = 0;
        while (lexer.Read())
        {
            tokens++;
        }

        return tokens;
    }
}
