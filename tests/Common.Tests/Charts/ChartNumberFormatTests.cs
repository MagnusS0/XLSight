using System.Text;
using Sight.Common.Charts;
using Xunit;

namespace Common.Tests.Charts;

// The number formats that a chart value is written in (PS-CHT-09).
public sealed class ChartNumberFormatTests
{
    private static string? Format(string code, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(code);
        ChartNumberFormat format = ChartNumberFormat.Parse(bytes);
        if (!double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double number))
        {
            throw new ArgumentException("not a number", nameof(value));
        }

        Span<byte> destination = stackalloc byte[512];
        return format.IsKnown && format.TryFormat(number, bytes, destination, out int written) ? Encoding.UTF8.GetString(destination[..written]) : null;
    }

    [Theory]
    [InlineData("General", "1", "1")]
    [InlineData("General", "1.0", "1")]
    [InlineData("general", "0.96000000000000008", "0.9600000000000001")]
    [InlineData("General", "6.9891449789917401E-5", "0.0000698914497899174")]
    [InlineData("General", "-1.5E-10", "-0.00000000015")]
    [InlineData("General", "1E-11", "1E-11")]
    [InlineData("General", "123456789012345678", "123456789012345680")]
    [InlineData("General", "1.2345678901234568E+20", "123456789012345680000")]
    [InlineData("General", "1E+21", "1E+21")]
    [InlineData("General", "0", "0")]
    [InlineData("General", "-12.5", "-12.5")]
    public void PS_CHT_09_GeneralIsTheShortestTextThatReadsBackAsTheSameNumberWithoutAnExponentInTheMiddleRange(string code, string stored, string expected) =>
        Assert.Equal(expected, Format(code, stored));

    [Theory]
    [InlineData("0", "2.5", "3")]
    [InlineData("0", "-2.5", "-3")]
    [InlineData("0", "0.4", "0")]
    [InlineData("0.0", "2.675", "2.7")]
    [InlineData("0.00", "2.675", "2.68")]
    [InlineData("0.00", "1.005", "1.01")]
    [InlineData("0.00", "18.225", "18.23")]
    [InlineData("0.0", "0.15", "0.2")]
    [InlineData("0.00", "-0.001", "0.00")]
    [InlineData("#,##0", "1234567.5", "1,234,568")]
    [InlineData("#,##0", "-1234", "-1,234")]
    [InlineData("#,##0.00", "1234.5", "1,234.50")]
    [InlineData("0%", "0.256", "26%")]
    [InlineData("0.0%", "0.0969", "9.7%")]
    [InlineData("0.00%", "0.96000000000000008", "96.00%")]
    [InlineData("0.0%", "-0.05", "-5.0%")]
    [InlineData("\"$\"#,##0", "1500", "$1,500")]
    [InlineData("\"$\"#,##0", "-1500", "-$1,500")]
    [InlineData("0.0\" kg\"", "2.25", "2.3 kg")]
    [InlineData("0\" of \"\"total\"", "3", "3 of total")]
    [InlineData("\"~\"0.0%\" (est.)\"", "0.5", "~50.0% (est.)")]
    public void PS_CHT_09_FixedDecimalsThousandsPercentAndQuotedTextAreApplied(string code, string stored, string expected) =>
        Assert.Equal(expected, Format(code, stored));

    [Theory]
    [InlineData("0.00E+00")]
    [InlineData("m/d/yyyy")]
    [InlineData("#,##0.00_);\\(#,##0.00\\)")]
    [InlineData("0.0;-0.0")]
    [InlineData("[$€-407] #,##0.00")]
    [InlineData("0.00\"unterminated")]
    [InlineData("00")]
    [InlineData("#,##0.")]
    [InlineData("0.0000000000000000")]
    [InlineData("Standard")]
    [InlineData("")]
    public void PS_CHT_09_AnyOtherFormatCodeIsNotUnderstoodAndTheStoredTextStays(string code) =>
        Assert.Null(Format(code, "1.5"));

    [Fact]
    public void PS_CHT_09_AQuotedTextWithAControlCharacterIsNotUnderstood() =>
        Assert.Null(Format("0\"a\nb\"", "1"));

    [Theory]
    [InlineData("0.00", "1E+30")]
    [InlineData("0%", "1E+20")]
    public void PS_CHT_09_AValueOutOfTheRangeOfAFixedFormatKeepsItsStoredText(string code, string stored) =>
        Assert.Null(Format(code, stored));
}
