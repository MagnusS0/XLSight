using System.Text;
using Sight.Common.Xml;
using Xunit;

namespace Sight.Common.Tests.Xml;

public sealed class XmlLexerTests
{
    private const string Sample = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <!-- leading comment -->
        <w:document xmlns:w="urn:w" xmlns:a='urn:a'>
          <w:body>
            <w:p w:rsidR="00A1"><w:r><w:t xml:space="preserve">Hello &amp; welcome &#x263A; &#233;</w:t></w:r></w:p>
            <w:p a:attr="x > y" w:empty=""/>
            <![CDATA[<raw & text>]]>
            <w:t>Ünïcödé 中文 😀</w:t>
          </w:body>
        </w:document>
        """;

    public static TheoryData<int> ReadSizes => [1, 2, 3, 16, 64, 257, 4096, 65536];

    [Theory]
    [MemberData(nameof(ReadSizes))]
    public void Read_ProducesSameTokensForEveryReadSize(int readSize)
    {
        Assert.Equal(Tokens(Sample, XmlLexer.DefaultReadSize), Tokens(Sample, readSize));
    }

    [Fact]
    public void Read_ProducesSameTokensForOneBytePerReadStream()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Sample);
        using var lexer = new XmlLexer(new OneBytePerReadStream(bytes));

        Assert.Equal(Tokens(Sample, XmlLexer.DefaultReadSize), Dump(lexer));
    }

    [Fact]
    public void Read_ReportsStructureAttributesAndDecodedText()
    {
        List<string> tokens = Tokens(Sample, XmlLexer.DefaultReadSize);

        Assert.Equal(
            [
                "S1 w:document [xmlns:w=urn:w|xmlns:a=urn:a]",
                "S2 w:body []",
                "S3 w:p [w:rsidR=00A1]",
                "S4 w:r []",
                "S5 w:t [xml:space=preserve]",
                "T Hello & welcome ☺ é",
                "E4 w:t",
                "E3 w:r",
                "E2 w:p",
                "S3/ w:p [a:attr=x > y|w:empty=]",
                "C <raw & text>",
                "S3 w:t []",
                "T Ünïcödé 中文 😀",
                "E2 w:t",
                "E1 w:body",
                "E0 w:document",
            ],
            tokens.Where(static token => !token.StartsWith("T ", StringComparison.Ordinal) || token.Trim().Length > 1));
    }

    [Fact]
    public void Read_SkipsDoctypeWithInternalSubsetWithoutExpandingEntities()
    {
        const string xml = """<!DOCTYPE x [<!ENTITY a "aaaa"> <!ELEMENT x ANY>]><x>&a;</x>""";

        Assert.Equal(["S1 x []", "T &a;", "E0 x"], Tokens(xml, XmlLexer.DefaultReadSize));
    }

    [Theory]
    [MemberData(nameof(ReadSizes))]
    public void Read_StreamsPastOversizedTagButKeepsItsNameAndStructure(int readSize)
    {
        string huge = new('A', 10_000);
        string xml = $"""<root><v:shape o:gfxdata="{huge}" id="s1"><v:inner/></v:shape><next a="1"/></root>""";

        List<string> tokens = Tokens(xml, readSize, maxTagBytes: 1024);

        Assert.Equal(
            ["S1 root []", "S2 v:shape (no attributes)", "S3/ v:inner []", "E1 v:shape", "S2/ next [a=1]", "E0 root"],
            tokens);
    }

    [Fact]
    public void Read_StreamsPastOversizedEmptyTag()
    {
        string xml = $"""<root><big data="{new string('B', 5000)}"/><after/></root>""";

        Assert.Equal(
            ["S1 root []", "S2/ big (no attributes)", "S2/ after []", "E0 root"],
            Tokens(xml, 64, maxTagBytes: 256));
    }

    [Fact]
    public void Read_KeepsLongTextAcrossChunksAndEntitiesIntact()
    {
        string body = string.Concat(Enumerable.Repeat("abc&amp;def&#x4E2D;", 5000));
        string xml = $"<t>{body}</t>";
        string expected = string.Concat(Enumerable.Repeat("abc&def中", 5000));

        foreach (int readSize in new[] { 7, 64, 4096 })
        {
            Assert.Equal(["S1 t []", $"T {expected}", "E0 t"], Tokens(xml, readSize));
        }
    }

    [Fact]
    public void SkipElement_SkipsNestedElementsWithTheSameName()
    {
        const string xml = "<a><b><b><b/></b>text</b><c/></a>";
        using var lexer = Create(xml, 4);

        Assert.True(lexer.Read()); // <a>
        Assert.True(lexer.Read()); // <b>
        lexer.SkipElement();

        Assert.Equal(XmlTokenKind.EndElement, lexer.Kind);
        Assert.Equal("b", Encoding.UTF8.GetString(lexer.Name));
        Assert.Equal(1, lexer.Depth);
        Assert.True(lexer.Read());
        Assert.Equal("c", Encoding.UTF8.GetString(lexer.Name));
    }

    [Fact]
    public void Read_FlagsTruncatedInput()
    {
        using var lexer = Create("<a><b attr=\"unterminated", 8);

        while (lexer.Read())
        {
        }

        Assert.True(lexer.IsTruncated);
    }

    [Fact]
    public void TokenPosition_ReportsStreamOffsetOfEachTag()
    {
        const string xml = "<a>xx<b/></a>";
        using var lexer = Create(xml, 2);
        var positions = new List<long>();

        while (lexer.Read())
        {
            positions.Add(lexer.TokenPosition);
        }

        Assert.Equal([0L, 3L, 5L, 9L], positions);
    }

    [Fact]
    public void OpenUtf8_TranscodesUtf16WithByteOrderMark()
    {
        const string xml = "<a b=\"ü\">中</a>";
        byte[] utf16 = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml)];

        using Stream utf8 = XmlLexer.OpenUtf8(new MemoryStream(utf16));
        using var lexer = new XmlLexer(utf8);

        Assert.Equal(["S1 a [b=ü]", "T 中", "E0 a"], Dump(lexer));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4096)]
    public void Read_SkipsUtf8ByteOrderMark(int readSize)
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. "<a>x</a>"u8];
        using var lexer = new XmlLexer(new MemoryStream(bytes), readSize);

        Assert.Equal(["S1 a []", "T x", "E0 a"], Dump(lexer));
    }

    [Fact]
    public void OpenUtf8_PassesUtf8Through()
    {
        using Stream utf8 = XmlLexer.OpenUtf8(new MemoryStream(Encoding.UTF8.GetBytes("<a/>")));
        using var lexer = new XmlLexer(utf8);

        Assert.Equal(["S1/ a []"], Dump(lexer));
    }

    private static XmlLexer Create(string xml, int readSize, int maxTagBytes = XmlLexer.DefaultMaxTagBytes) =>
        new(new MemoryStream(Encoding.UTF8.GetBytes(xml)), readSize, maxTagBytes);

    private static List<string> Tokens(string xml, int readSize, int maxTagBytes = XmlLexer.DefaultMaxTagBytes)
    {
        using XmlLexer lexer = Create(xml, readSize, maxTagBytes);
        return Dump(lexer);
    }

    // Renders tokens as strings and joins consecutive text chunks, because chunk boundaries
    // depend on the read size while the decoded text must not.
    private static List<string> Dump(XmlLexer lexer)
    {
        var tokens = new List<string>();
        var text = new StringBuilder();
        void FlushText()
        {
            if (text.Length > 0)
            {
                tokens.Add("T " + text);
                text.Clear();
            }
        }

        while (lexer.Read())
        {
            switch (lexer.Kind)
            {
                case XmlTokenKind.Text when lexer.IsCData:
                    FlushText();
                    tokens.Add("C " + Encoding.UTF8.GetString(lexer.Text));
                    break;
                case XmlTokenKind.Text:
                    text.Append(Decode(lexer.Text));
                    break;
                case XmlTokenKind.StartElement:
                    FlushText();
                    tokens.Add($"S{lexer.Depth}{(lexer.IsEmptyElement ? "/" : "")} {Encoding.UTF8.GetString(lexer.Name)} {Attributes(lexer)}");
                    break;
                case XmlTokenKind.EndElement:
                    FlushText();
                    tokens.Add($"E{lexer.Depth} {Encoding.UTF8.GetString(lexer.Name)}");
                    break;
            }
        }

        FlushText();
        return tokens;
    }

    private static string Attributes(XmlLexer lexer)
    {
        if (!lexer.AttributesAvailable)
        {
            return "(no attributes)";
        }

        var parts = new List<string>();
        XmlAttributeReader reader = lexer.Attributes;
        while (reader.MoveNext())
        {
            parts.Add($"{Encoding.UTF8.GetString(reader.Name)}={Decode(reader.RawValue)}");
        }

        return $"[{string.Join('|', parts)}]";
    }

    private static string Decode(ReadOnlySpan<byte> raw)
    {
        byte[] buffer = new byte[raw.Length];
        return Encoding.UTF8.GetString(buffer, 0, Utf8XmlText.Decode(raw, buffer));
    }

    private sealed class OneBytePerReadStream(byte[] data) : MemoryStream(data)
    {
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 1));

        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 1)]);
    }
}
