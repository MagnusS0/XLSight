using System.Text;
using Sight.Common.Xml;
using Xunit;

namespace Sight.Common.Tests.Xml;

public sealed class XmlEncodingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpenUtf8_TranscodesUtf16AndDropsTheByteOrderMark(bool bigEndian)
    {
        Encoding encoding = bigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode;
        byte[] utf16 = [.. encoding.GetPreamble(), .. encoding.GetBytes("<a b=\"ü\">中</a>")];

        using Stream utf8 = XmlEncoding.OpenUtf8(new MemoryStream(utf16));

        Assert.Equal("<a b=\"ü\">中</a>"u8.ToArray(), ReadAll(utf8));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<")]
    [InlineData("<a/>")]
    public void OpenUtf8_PassesUtf8ThroughUnchanged(string xml)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(xml);

        using Stream utf8 = XmlEncoding.OpenUtf8(new MemoryStream(bytes));

        Assert.Equal(bytes, ReadAll(utf8));
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x3C, 0x00 }, true)]
    [InlineData(new byte[] { 0xFE, 0xFF, 0x00, 0x3C }, true)]
    [InlineData(new byte[] { 0x3C, 0x61, 0x2F, 0x3E }, false)]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x3C }, false)]
    [InlineData(new byte[] { 0xFF }, false)]
    public void OpenUtf8_ReportsWhetherItTranscodes(byte[] bytes, bool expected)
    {
        using Stream utf8 = XmlEncoding.OpenUtf8(new MemoryStream(bytes), out bool transcoded);

        Assert.Equal(expected, transcoded);
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
