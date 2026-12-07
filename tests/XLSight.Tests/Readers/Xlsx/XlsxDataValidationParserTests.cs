using System.Text;
using XLSight.Internal.Readers.Xlsx;
using Xunit;

namespace XLSight.Tests.Readers.Xlsx;

public sealed class XlsxDataValidationParserTests
{
    [Theory]
    [InlineData("""="1" sqref="A1" """)]
    [InlineData("""  ="1" sqref="A1" """)]
    public void ParseAttributes_EqualsWithoutAttributeName_SkipsItAndKeepsLaterAttributes(string attributes)
    {
        var builder = XlsxDataValidationParser.ParseAttributes(Encoding.UTF8.GetBytes(attributes));
        Assert.Equal("A1", builder.SequenceOfReferences);
    }

    [Fact]
    public void Complete_NoSqrefAttribute_ReadsSqrefElement()
    {
        var builder = XlsxDataValidationParser.ParseAttributes("""type="list" """u8);
        var info = XlsxDataValidationParser.Complete(builder, "<formula1>\"a,b\"</formula1><sqref>B2:B5</sqref>"u8);
        Assert.NotNull(info);
        Assert.Equal("B2:B5", info.SequenceOfReferences);
    }

    [Fact]
    public void Complete_NoSqrefAnywhere_ReturnsNull()
    {
        var builder = XlsxDataValidationParser.ParseAttributes("""type="list" """u8);
        Assert.Null(XlsxDataValidationParser.Complete(builder, "<formula1>1</formula1>"u8));
    }
}
