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

    private static byte[] ReadAll(Stream stream)
    {
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
