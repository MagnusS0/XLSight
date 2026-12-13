using System.Text;
using DocSight.Tests.TestSupport;
using Xunit;

namespace DocSight.Tests.Package;

// MD-LIM-06: the main part is UTF-8, or UTF-16 with a byte order mark. Any other declared encoding is rejected,
// and the rejection does not depend on the length of the declaration.
public sealed class PartEncodingTests
{
    private const string Body = "<w:p><w:r><w:t>Hello</w:t></w:r></w:p>";

    private static string Xml(string declaration) =>
        $"""{declaration}<w:document xmlns:w="{DocxBuilder.TransitionalWordNamespace}"><w:body>{Body}</w:body></w:document>""";

    private static string Convert(byte[] mainPart) =>
        Md.Convert(DocxBuilder.Standard().Remove("word/document.xml").Add("word/document.xml", mainPart).ToBytes());

    private static void AssertRejected(byte[] mainPart)
    {
        DocSightException ex = Assert.Throws<DocSightException>(() => Convert(mainPart));
        Assert.Equal(DocSightErrorKind.InvalidPackage, ex.Kind);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(400)]
    [InlineData(500)]
    [InlineData(512)]
    [InlineData(513)]
    [InlineData(600)]
    [InlineData(70_000)]
    public void Convert_RejectsAnUnsupportedEncodingWhateverTheLengthOfTheDeclaration(int padding)
    {
        string declaration = $"<?xml version=\"1.0\" {new string(' ', padding)}encoding=\"windows-1252\"?>";

        AssertRejected(Encoding.UTF8.GetBytes(Xml(declaration)));
    }

    [Theory]
    [InlineData("UTF-16")]
    [InlineData("utf-16le")]
    [InlineData("UTF-16BE")]
    public void Convert_RejectsUtf8BytesThatDeclareUtf16WithoutAByteOrderMark(string name)
    {
        AssertRejected(Encoding.UTF8.GetBytes(Xml($"<?xml version=\"1.0\" encoding=\"{name}\"?>")));
    }

    [Fact]
    public void Convert_RejectsUtf8BytesWithAByteOrderMarkThatDeclareUtf16()
    {
        AssertRejected([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Xml("<?xml version=\"1.0\" encoding=\"UTF-16\"?>"))]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Convert_RejectsUtf16WithoutAByteOrderMark(bool bigEndian)
    {
        Encoding encoding = bigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode;

        AssertRejected(encoding.GetBytes(Xml("<?xml version=\"1.0\" encoding=\"UTF-16\"?>")));
    }

    [Theory]
    [InlineData(false, "UTF-16")]
    [InlineData(true, "UTF-16")]
    [InlineData(false, "utf-16")]
    [InlineData(true, "utf-16")]
    public void Convert_ReadsUtf16WithAByteOrderMarkInBothByteOrders(bool bigEndian, string name)
    {
        Encoding encoding = bigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode;
        byte[] part = [.. encoding.GetPreamble(), .. encoding.GetBytes(Xml($"<?xml version=\"1.0\" encoding=\"{name}\"?>"))];

        Assert.Equal("Hello\n", Convert(part));
    }

    [Theory]
    [InlineData(false, "windows-1252")]
    [InlineData(true, "windows-1252")]
    [InlineData(false, "UTF-8")]
    [InlineData(true, "utf-8")]
    public void Convert_RejectsUtf16WithAByteOrderMarkThatDeclaresAnotherEncoding(bool bigEndian, string name)
    {
        Encoding encoding = bigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode;
        byte[] part = [.. encoding.GetPreamble(), .. encoding.GetBytes(Xml($"<?xml version=\"1.0\" encoding=\"{name}\"?>"))];

        AssertRejected(part);
    }

    [Fact]
    public void Convert_ReadsAPartWithoutADeclarationAsUtf8()
    {
        Assert.Equal("Hello\n", Convert(Encoding.UTF8.GetBytes(Xml(""))));
    }
}
