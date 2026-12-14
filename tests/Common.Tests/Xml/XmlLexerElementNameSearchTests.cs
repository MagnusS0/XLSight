using System.Text;
using Sight.Common.Xml;
using Xunit;

namespace Sight.Common.Tests.Xml;

public sealed class XmlLexerElementNameSearchTests
{
    private static bool Contains(string xml, string name, int readSize = XmlLexer.DefaultReadSize)
    {
        using var lexer = new XmlLexer(new MemoryStream(Encoding.UTF8.GetBytes(xml)), readSize);
        return lexer.ContainsElementName(Encoding.UTF8.GetBytes(name));
    }

    [Theory]
    [InlineData("<a><ph/></a>")]
    [InlineData("<a><ph x=\"1\"/></a>")]
    [InlineData("<a><ph></ph></a>")]
    [InlineData("<a><p:ph type=\"title\"/></a>")]
    [InlineData("<a><x:y:ph/></a>")]
    [InlineData("<a><ph\ttype=\"t\"/></a>")]
    [InlineData("<a><ph\r\n/></a>")]
    [InlineData("<a></p:ph></a>")]
    public void ContainsElementName_FindsTheNameWithOrWithoutAPrefix(string xml)
    {
        Assert.True(Contains(xml, "ph"));
    }

    [Theory]
    [InlineData("<a><graphicFrame/><photo/><p:phone/></a>")]
    [InlineData("<a><ph1/><phx y=\"1\"/><p:ph1 a=\"b\"/></a>")]
    [InlineData("<a>ph graph</a>")]
    [InlineData("<a b=\"x\"/>")]
    [InlineData("<a><b:graph/></a>")]
    [InlineData("<a>ph")]
    [InlineData("<a><ph")]
    [InlineData("")]
    public void ContainsElementName_ReportsNothingForNamesThatOnlyContainTheBytes(string xml)
    {
        Assert.False(Contains(xml, "ph"));
    }

    [Theory]
    [InlineData("<a><!-- <p:ph/> --></a>")]
    [InlineData("<a><![CDATA[<ph/>]]></a>")]
    [InlineData("<a b=\"<ph/>\"/>")]
    [InlineData("<a b=\"x:ph \"/>")]
    public void ContainsElementName_IsOnlyAHintForMarkupThatIsNotAnElement(string xml)
    {
        Assert.True(Contains(xml, "ph"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(64)]
    public void ContainsElementName_FindsANameWhereverTheReadsSplitIt(int readSize)
    {
        // The search window keeps the bytes of a possible match across reads, at every offset of the name.
        for (int pad = 0; pad < 40; pad++)
        {
            string xml = $"<a>{new string('x', pad)}<p:ph type=\"title\"/><b/></a>";

            Assert.True(Contains(xml, "ph", readSize), $"pad {pad}");
            Assert.False(Contains(xml.Replace(":ph ", ":pq ", StringComparison.Ordinal), "ph", readSize), $"pad {pad}");
        }
    }

    [Fact]
    public void ContainsElementName_FindsANameBeyondTheBufferAndStaysWithinMemoryBounds()
    {
        string xml = $"<a>{new string('x', 1_000_000)}<p:ph/></a>";
        using var lexer = new XmlLexer(new MemoryStream(Encoding.UTF8.GetBytes(xml)));
        int capacity = lexer.BufferCapacity;

        Assert.True(lexer.ContainsElementName("ph"u8));
        Assert.Equal(capacity, lexer.BufferCapacity);
    }

    [Fact]
    public void ContainsElementName_StartsAtTheReadPosition()
    {
        using var lexer = new XmlLexer(new MemoryStream(Encoding.UTF8.GetBytes("<ph/><a><b/></a>")));
        Assert.True(lexer.Read());

        Assert.False(lexer.ContainsElementName("ph"u8));
    }

    [Fact]
    public void ContainsElementName_ThenTryRewind_ReadsTheInputAgain()
    {
        byte[] xml = Encoding.UTF8.GetBytes("<a><p:ph/><b>t</b></a>");
        using var lexer = new XmlLexer(new MemoryStream(xml));
        lexer.RetainForRewind();
        Assert.True(lexer.Read());

        Assert.True(lexer.ContainsElementName("ph"u8));
        Assert.True(lexer.TryRewind());

        var names = new List<string>();
        while (lexer.Read())
        {
            if (lexer.Kind == XmlTokenKind.StartElement)
            {
                names.Add(Encoding.UTF8.GetString(lexer.Name));
            }
        }

        Assert.Equal(["a", "p:ph", "b"], names);
    }

    [Fact]
    public void ContainsElementName_CannotRewind_WhenTheNameCameAfterTheBufferFilled()
    {
        string xml = $"<a>{new string('x', 200_000)}<p:ph/></a>";
        using var lexer = new XmlLexer(new MemoryStream(Encoding.UTF8.GetBytes(xml)));
        lexer.RetainForRewind();

        Assert.True(lexer.ContainsElementName("ph"u8));
        Assert.False(lexer.TryRewind());
    }

    [Fact]
    public void ContainsElementName_RejectsAnEmptyName()
    {
        using var lexer = new XmlLexer(new MemoryStream("<a/>"u8.ToArray()));

        Assert.Throws<ArgumentException>(() => lexer.ContainsElementName(default));
    }
}
