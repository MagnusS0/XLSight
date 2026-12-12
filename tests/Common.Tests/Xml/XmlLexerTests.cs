using System.Globalization;
using System.Text;
using System.Text.Unicode;
using System.Xml;
using Sight.Common.Xml;
using Xunit;

namespace Sight.Common.Tests.Xml;

public sealed class XmlLexerTests
{
    private const int SmallTagLimit = 2 * XmlLexer.MaxNameBytes;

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

    private static readonly int[] s_readSizes = [1, 2, 3, 7, 16, 64, 257, 4096, 65536];

    private static readonly string[] s_markupFragments =
    [
        "<", ">", "/", "a", "b:c", " ", "=", "\"", "'", "<![CDATA[", "]]>", "<!--", "-->", "<?", "?>",
        "&amp;", "&", ";", "&#x4E2D;", "<!DOCTYPE", "[", "]", "中", "😀", "<a>", "</a>", "<b x='1'/>",
        new string('x', 3000), new string('n', 1100),
    ];

    private static readonly string[] s_elementNames = ["a", "w:p", "w:r", "x:y"];
    private static readonly string[] s_attributeNames = ["id", "w:val", "x:k"];
    private static readonly string[] s_textFragments = ["hello", " ", "&amp;", "&lt;", "&#233;", "中文", "😀", ">", "x", "\n"];

    public static TheoryData<int> ReadSizes => [.. s_readSizes];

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
    public void Read_SkipsDoctypeWithoutExpandingEntitiesAndReportsIt()
    {
        const string xml = """<!DOCTYPE x [<!ENTITY a "aaaa"> <!ELEMENT x ANY>]><x>&a;</x>""";
        using XmlLexer lexer = Create(xml, XmlLexer.DefaultReadSize);

        Assert.Equal(["S1 x []", "T &a;", "E0 x"], Dump(lexer));
        Assert.True(lexer.HasDocumentTypeDeclaration);
    }

    [Theory]
    [MemberData(nameof(ReadSizes))]
    public void Read_StreamsPastOversizedTagButKeepsItsNameAndStructure(int readSize)
    {
        string huge = new('A', 10_000);
        string xml = $"""<root><v:shape o:gfxdata="{huge}" id="s1"><v:inner/></v:shape><next a="1"/></root>""";

        List<string> tokens = Tokens(xml, readSize, SmallTagLimit);

        Assert.Equal(
            ["S1 root []", "S2 v:shape (no attributes)", "S3/ v:inner []", "E1 v:shape", "S2/ next [a=1]", "E0 root"],
            tokens);
    }

    [Theory]
    [MemberData(nameof(ReadSizes))]
    public void Read_StreamsPastOversizedEmptyTag(int readSize)
    {
        string xml = $"""<root><big data="{new string('B', 5000)}"/><after/></root>""";

        Assert.Equal(
            ["S1 root []", "S2/ big (no attributes)", "S2/ after []", "E0 root"],
            Tokens(xml, readSize, SmallTagLimit));
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1500)]
    public void Read_CutsLongNamesTheSameWayForEveryReadSize(int nameLength)
    {
        string name = new('n', nameLength);
        string expectedName = name[..Math.Min(nameLength, XmlLexer.MaxNameBytes)];
        string xml = $"""<{name} a="{new string('x', 3000)}"><b/></{name}>""";

        foreach (int readSize in s_readSizes)
        {
            Assert.Equal(
                [$"S1 {expectedName} (no attributes)", "S2/ b []", $"E0 {expectedName}"],
                Tokens(xml, readSize, SmallTagLimit));
        }
    }

    [Fact]
    public void Read_TracksQuotesFromTheStartOfAnOversizedTag()
    {
        // A quote inside the name opens a quoted run on every path, so the '>' inside it does
        // not end the tag.
        string xml = $"""<b"c>{new string('x', 3000)}" a="1"><d/>""";

        List<string> expected = Tokens(xml, XmlLexer.DefaultReadSize, SmallTagLimit);
        foreach (int readSize in s_readSizes)
        {
            Assert.Equal(expected, Tokens(xml, readSize, SmallTagLimit));
        }

        Assert.Equal("S1 b\"c (no attributes)", expected[0]);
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

    [Theory]
    [InlineData("<t>{0}</t>")]
    [InlineData("<t><![CDATA[{0}]]></t>")]
    public void Read_NeverSplitsAUtf8SequenceBetweenTextChunks(string template)
    {
        string xml = string.Format(CultureInfo.InvariantCulture, template, string.Concat(Enumerable.Repeat("中😀a", 40_000)));
        using XmlLexer lexer = Create(xml, 4096);
        int chunks = 0;

        while (lexer.Read())
        {
            if (lexer.Kind == XmlTokenKind.Text)
            {
                chunks++;
                Assert.True(Utf8.IsValid(lexer.Text), $"Chunk {chunks} is not valid UTF-8.");
            }
        }

        Assert.True(chunks > 1);
    }

    [Theory]
    [InlineData("<a><!--{0}--></a>")]
    [InlineData("<a><?pi {0}?></a>")]
    [InlineData("<a><![CDATA[{0}]]></a>")]
    [InlineData("<!DOCTYPE a [{0}]><a></a>")]
    [InlineData("<a></a{0}>")]
    [InlineData("<a x=\"{0}\"></a>")]
    [InlineData("<a>{0}</a>")]
    public void Read_KeepsTheBufferWithinTheDefaultSizeForHugeConstructs(string template)
    {
        string xml = string.Format(CultureInfo.InvariantCulture, template, new string(' ', 2 * 1024 * 1024));
        using XmlLexer lexer = Create(xml, XmlLexer.DefaultReadSize);

        while (lexer.Read())
        {
        }

        Assert.False(lexer.IsTruncated);
        Assert.True(lexer.BufferCapacity <= XmlLexer.DefaultReadSize, $"Buffer grew to {lexer.BufferCapacity} bytes.");
    }

    [Fact]
    public void Read_DoesNotTreatCommentOpenerFollowedByGreaterThanAsAComment()
    {
        Assert.Equal(["S1 a []", "E0 a"], Tokens("<a><!--><evil/>--></a>", 64));
    }

    [Fact]
    public void SkipElement_SkipsNestedElementsWithTheSameName()
    {
        const string xml = "<a><b><b><b/></b>text</b><c/></a>";
        using var lexer = Create(xml, 4);

        Assert.True(lexer.Read()); // <a>
        Assert.True(lexer.Read()); // <b>
        Assert.True(lexer.SkipElement());

        Assert.Equal(XmlTokenKind.EndElement, lexer.Kind);
        Assert.Equal("b", Encoding.UTF8.GetString(lexer.Name));
        Assert.Equal(1, lexer.Depth);
        Assert.True(lexer.Read());
        Assert.Equal("c", Encoding.UTF8.GetString(lexer.Name));
    }

    [Fact]
    public void SkipElement_ReturnsFalseWhenInputEndsFirst()
    {
        using var lexer = Create("<a><b><c/>", 4);

        Assert.True(lexer.Read());

        Assert.False(lexer.SkipElement());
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
    public void Read_DecodesUtf16PartsOpenedThroughXmlEncoding()
    {
        byte[] utf16 = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("<a b=\"ü\">中</a>")];

        using Stream utf8 = XmlEncoding.OpenUtf8(new MemoryStream(utf16));
        using var lexer = new XmlLexer(utf8);

        Assert.Equal(["S1 a [b=ü]", "T 中", "E0 a"], Dump(lexer));
    }

    [Theory]
    [InlineData("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><a/>", "UTF-8")]
    [InlineData("<?xml version='1.0' encoding = 'windows-1252'?>\n<a/>", "windows-1252")]
    [InlineData("<?xml encoding=\"utf-16\" version=\"1.0\"?><a/>", "utf-16")]
    [InlineData("﻿<?xml version=\"1.0\" encoding=\"UTF-8\"?><a/>", "UTF-8")]
    [InlineData("<?xml version=\"1.0\"?><a/>", "")]
    [InlineData("<a/>", "")]
    [InlineData("<?xml-stylesheet encoding=\"x\"?><a/>", "")]
    [InlineData("<?pi?><?xml encoding=\"UTF-8\"?><a/>", "")]
    [InlineData("<!-- c --><?xml encoding=\"UTF-8\"?><a/>", "")]
    [InlineData("<a><?xml encoding=\"UTF-8\"?></a>", "")]
    public void DeclaredEncoding_ReportsTheEncodingOfALeadingDeclarationForEveryReadSize(string xml, string expected)
    {
        foreach (int readSize in s_readSizes)
        {
            using var lexer = Create(xml, readSize);

            Assert.True(lexer.Read());
            Assert.Equal(expected, Encoding.UTF8.GetString(lexer.DeclaredEncoding));
            while (lexer.Kind != XmlTokenKind.StartElement)
            {
                Assert.True(lexer.Read());
            }

            Assert.Equal("a", Encoding.UTF8.GetString(lexer.Name));
            Assert.Equal(expected, Encoding.UTF8.GetString(lexer.DeclaredEncoding));
        }
    }

    [Fact]
    public void DeclaredEncoding_IsEmptyAndTheDeclarationIsUnreadableWhenItIsLongerThanTheDeclarationLimit()
    {
        string xml = $"<?xml version=\"1.0\" comment=\"{new string('x', 600)}\" encoding=\"UTF-8\"?><a/>";

        foreach (int readSize in s_readSizes)
        {
            using var lexer = Create(xml, readSize);

            Assert.True(lexer.Read());
            Assert.Equal(0, lexer.DeclaredEncoding.Length);
            Assert.True(lexer.IsDeclarationUnreadable);
            Assert.Equal("a", Encoding.UTF8.GetString(lexer.Name));
        }
    }

    [Theory]
    [MemberData(nameof(ReadSizes))]
    public void DeclaredEncoding_DoesNotChangeTheTokensOfTheDocument(int readSize)
    {
        Assert.Equal(Tokens(Sample, XmlLexer.DefaultReadSize), Tokens(Sample, readSize));

        using var lexer = Create(Sample, readSize);
        Assert.True(lexer.Read());
        Assert.Equal("UTF-8", Encoding.UTF8.GetString(lexer.DeclaredEncoding));
    }

    [Fact]
    public void Constructor_RejectsATagLimitThatCannotHoldAName()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new XmlLexer(new MemoryStream(), maxTagBytes: XmlLexer.MaxNameBytes));
    }

    [Fact]
    public void Read_ProducesSameTokensForEveryReadSizeOnRandomInput()
    {
        var random = new Random(20261207);
        for (int i = 0; i < 300; i++)
        {
            string xml = RandomMarkup(random);
            List<string> expected = Tokens(xml, XmlLexer.DefaultReadSize, SmallTagLimit, detailed: true);
            foreach (int readSize in new[] { 1, 7, 64, 4096 })
            {
                List<string> actual = Tokens(xml, readSize, SmallTagLimit, detailed: true);
                Assert.True(expected.SequenceEqual(actual, StringComparer.Ordinal), $"Case {i}, read size {readSize}: {xml[..Math.Min(xml.Length, 200)]}");
            }
        }
    }

    [Fact]
    public void Read_MatchesXmlReaderOnRandomWellFormedInput()
    {
        var random = new Random(7);
        for (int i = 0; i < 300; i++)
        {
            string xml = RandomWellFormedDocument(random);
            List<string> expected = XmlReaderTokens(xml);
            foreach (int readSize in new[] { 3, 4096 })
            {
                List<string> actual = Tokens(xml, readSize);
                Assert.True(expected.SequenceEqual(actual, StringComparer.Ordinal), $"Case {i}, read size {readSize}: {xml}");
            }
        }
    }

    private const string HelperSample =
        """<w:p w:val="a" val="b" w:val="c" xmlns:w="urn:w"><w:r/>text</w:r><p/></w:p>""";

    [Theory]
    [MemberData(nameof(ReadSizes))]
    public void NameIs_MatchesPrefixAndLocalNameOfStartAndEndTags(int readSize)
    {
        using XmlLexer lexer = Create(HelperSample, readSize);
        var matches = new List<string>();
        while (lexer.Read())
        {
            matches.Add(
                $"{lexer.Kind}:{lexer.NameIs("w"u8, "p"u8)}:{lexer.NameIs("w"u8, "r"u8)}:{lexer.NameIs(""u8, "p"u8)}");
        }

        Assert.Equal(
            [
                "StartElement:True:False:False",
                "StartElement:False:True:False",
                "Text:False:False:False",
                "EndElement:False:True:False",
                "StartElement:False:False:True",
                "EndElement:True:False:False",
            ],
            matches);
    }

    [Fact]
    public void NameIs_RejectsPartialPrefixAndLocalNameMatches()
    {
        using XmlLexer lexer = Create("<w:para/>", XmlLexer.DefaultReadSize);
        Assert.True(lexer.Read());

        Assert.False(lexer.NameIs("w"u8, "p"u8));
        Assert.False(lexer.NameIs("w"u8, "para2"u8));
        Assert.False(lexer.NameIs("x"u8, "para"u8));
        Assert.False(lexer.NameIs(""u8, "w:para"u8));
        Assert.True(lexer.NameIs("w"u8, "para"u8));
    }

    [Theory]
    [MemberData(nameof(ReadSizes))]
    public void TryGetAttribute_ByPrefixAndLocalNameReturnsFirstOccurrence(int readSize)
    {
        using XmlLexer lexer = Create(HelperSample, readSize);
        Assert.True(lexer.Read());

        Assert.True(lexer.TryGetAttribute("w"u8, "val"u8, out ReadOnlySpan<byte> prefixed));
        Assert.Equal("a", Decode(prefixed));
        Assert.True(lexer.TryGetAttribute(""u8, "val"u8, out ReadOnlySpan<byte> unprefixed));
        Assert.Equal("b", Decode(unprefixed));
        Assert.True(lexer.TryGetAttribute("xmlns"u8, "w"u8, out ReadOnlySpan<byte> declaration));
        Assert.Equal("urn:w", Decode(declaration));
        Assert.False(lexer.TryGetAttribute("x"u8, "val"u8, out ReadOnlySpan<byte> absent));
        Assert.True(absent.IsEmpty);
    }

    [Fact]
    public void TryGetAttribute_ByPrefixAndLocalNameIsFalseWhenAttributesAreUnavailable()
    {
        string xml = $"""<big w:val="{new string('B', 5000)}"/>""";
        using XmlLexer lexer = Create(xml, XmlLexer.DefaultReadSize, SmallTagLimit);
        Assert.True(lexer.Read());

        Assert.False(lexer.AttributesAvailable);
        Assert.False(lexer.TryGetAttribute("w"u8, "val"u8, out _));
    }

    [Theory]
    [MemberData(nameof(ReadSizes))]
    public void AttributeBytes_CoversTheRegionBetweenNameAndClosingBracket(int readSize)
    {
        const string xml = """<a x="1" y='>'/><b/><c  z="2" ></c>text""";
        using XmlLexer lexer = Create(xml, readSize);
        var regions = new List<string>();
        while (lexer.Read())
        {
            regions.Add($"{lexer.Kind}:{Decode(lexer.AttributeBytes)}");
        }

        Assert.Equal(
            [
                """StartElement: x="1" y='>'""",
                "StartElement:",
                "StartElement:  z=\"2\" ",
                "EndElement:",
                "Text:",
            ],
            regions);
    }

    [Fact]
    public void AttributeBytes_IsEmptyWhenAttributesAreUnavailable()
    {
        string xml = $"""<big data="{new string('B', 5000)}"/>""";
        using XmlLexer lexer = Create(xml, XmlLexer.DefaultReadSize, SmallTagLimit);
        Assert.True(lexer.Read());

        Assert.False(lexer.AttributesAvailable);
        Assert.True(lexer.AttributeBytes.IsEmpty);
    }

    [Fact]
    public void NameIsTryGetAttributeAndAttributeBytes_DoNotAllocate()
    {
        using XmlLexer lexer = Create(HelperSample, XmlLexer.DefaultReadSize);
        Assert.True(lexer.Read());

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool all = lexer.NameIs("w"u8, "p"u8)
            && lexer.TryGetAttribute("w"u8, "val"u8, out _)
            && lexer.TryGetAttribute(""u8, "val"u8, out _)
            && lexer.AttributeBytes.IndexOf("xmlns"u8) >= 0;
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(all);
        Assert.Equal(0, after - before);
    }

    private static XmlLexer Create(string xml, int readSize, int maxTagBytes = XmlLexer.DefaultMaxTagBytes) =>
        new(new MemoryStream(Encoding.UTF8.GetBytes(xml)), readSize, maxTagBytes);

    private static List<string> Tokens(string xml, int readSize, int maxTagBytes = XmlLexer.DefaultMaxTagBytes, bool detailed = false)
    {
        using XmlLexer lexer = Create(xml, readSize, maxTagBytes);
        return Dump(lexer, detailed);
    }

    // Renders tokens as strings and joins consecutive chunks of the same kind, because chunk
    // boundaries depend on the read size while the decoded text must not. The detailed form adds
    // tag positions and the final flags.
    private static List<string> Dump(XmlLexer lexer, bool detailed = false)
    {
        var tokens = new TokenList();
        while (lexer.Read())
        {
            string position = detailed ? $"@{lexer.TokenPosition} " : "";
            switch (lexer.Kind)
            {
                case XmlTokenKind.Text:
                    tokens.AddText(lexer.IsCData ? Encoding.UTF8.GetString(lexer.Text) : Decode(lexer.Text), lexer.IsCData);
                    break;
                case XmlTokenKind.StartElement:
                    tokens.Add($"{position}S{lexer.Depth}{(lexer.IsEmptyElement ? "/" : "")} {Encoding.UTF8.GetString(lexer.Name)} {Attributes(lexer)}");
                    break;
                case XmlTokenKind.EndElement:
                    tokens.Add($"{position}E{lexer.Depth} {Encoding.UTF8.GetString(lexer.Name)}");
                    break;
            }
        }

        if (detailed)
        {
            tokens.Add($"truncated={lexer.IsTruncated} doctype={lexer.HasDocumentTypeDeclaration}");
        }

        return tokens.ToList();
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

    // Renders XmlReader's view of a well-formed document in the same form as Dump.
    private static List<string> XmlReaderTokens(string xml)
    {
        var tokens = new TokenList();
        var settings = new XmlReaderSettings
        {
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            DtdProcessing = DtdProcessing.Prohibit,
        };

        using var reader = XmlReader.Create(new StringReader(xml), settings);
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
                    tokens.AddText(reader.Value, isCData: false);
                    break;
                case XmlNodeType.CDATA:
                    tokens.AddText(reader.Value, isCData: true);
                    break;
                case XmlNodeType.Element:
                    bool isEmpty = reader.IsEmptyElement;
                    string start = $"S{reader.Depth + 1}{(isEmpty ? "/" : "")} {reader.Name}";
                    var attributes = new List<string>();
                    while (reader.MoveToNextAttribute())
                    {
                        attributes.Add($"{reader.Name}={reader.Value}");
                    }

                    tokens.Add($"{start} [{string.Join('|', attributes)}]");
                    break;
                case XmlNodeType.EndElement:
                    tokens.Add($"E{reader.Depth} {reader.Name}");
                    break;
            }
        }

        return tokens.ToList();
    }

    private static string RandomMarkup(Random random)
    {
        var builder = new StringBuilder();
        int count = random.Next(1, 40);
        for (int i = 0; i < count; i++)
        {
            builder.Append(s_markupFragments[random.Next(s_markupFragments.Length)]);
        }

        return builder.ToString();
    }

    private static string RandomWellFormedDocument(Random random)
    {
        var builder = new StringBuilder();
        builder.Append("<root xmlns:w=\"urn:w\" xmlns:x=\"urn:x\">");
        AppendContent(builder, random, depth: 1);
        builder.Append("</root>");
        return builder.ToString();
    }

    private static void AppendContent(StringBuilder builder, Random random, int depth)
    {
        int count = random.Next(0, 6);
        for (int i = 0; i < count; i++)
        {
            int choice = random.Next(5);
            if (choice == 0 && depth < 6)
            {
                AppendElement(builder, random, depth);
            }
            else if (choice == 1)
            {
                builder.Append("<![CDATA[").Append(RandomText(random)).Append("]]>");
            }
            else if (choice == 2)
            {
                builder.Append("<!-- c -->");
            }
            else
            {
                builder.Append(RandomText(random));
            }
        }
    }

    private static void AppendElement(StringBuilder builder, Random random, int depth)
    {
        string name = s_elementNames[random.Next(s_elementNames.Length)];
        builder.Append('<').Append(name);
        foreach (string attribute in s_attributeNames)
        {
            if (random.Next(2) == 0)
            {
                string value = RandomText(random).Replace("\n", " ", StringComparison.Ordinal);
                builder.Append(' ').Append(attribute).Append("=\"").Append(value).Append('"');
            }
        }

        if (random.Next(3) == 0)
        {
            builder.Append("/>");
            return;
        }

        builder.Append('>');
        AppendContent(builder, random, depth + 1);
        builder.Append("</").Append(name).Append('>');
    }

    private static string RandomText(Random random)
    {
        var builder = new StringBuilder();
        int count = random.Next(1, 8);
        for (int i = 0; i < count; i++)
        {
            builder.Append(s_textFragments[random.Next(s_textFragments.Length)]);
        }

        return builder.ToString();
    }

    // Collects rendered tokens and joins consecutive text of the same kind.
    private sealed class TokenList
    {
        private readonly List<string> _tokens = [];
        private readonly StringBuilder _text = new();
        private bool _textIsCData;

        public void Add(string token)
        {
            FlushText();
            _tokens.Add(token);
        }

        public void AddText(string text, bool isCData)
        {
            if (_text.Length > 0 && _textIsCData != isCData)
            {
                FlushText();
            }

            _textIsCData = isCData;
            _text.Append(text);
        }

        public List<string> ToList()
        {
            FlushText();
            return _tokens;
        }

        private void FlushText()
        {
            if (_text.Length > 0)
            {
                _tokens.Add((_textIsCData ? "C " : "T ") + _text);
                _text.Clear();
            }
        }
    }

    private sealed class OneBytePerReadStream(byte[] data) : MemoryStream(data)
    {
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 1));

        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 1)]);
    }
}
