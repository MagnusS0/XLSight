using System.Globalization;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.NumberingXml;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Xml;

// A character reference in an attribute value means the same as the character it names, for numbers as well
// as for names and tokens.
public sealed class CharacterReferenceValueTests
{
    // Spells a decimal number with one numeric character reference per digit.
    private static string Spell(int number, bool encoded)
    {
        string digits = number.ToString(CultureInfo.InvariantCulture);
        return encoded ? string.Concat(digits.Select(static d => $"&#{(int)d};")) : digits;
    }

    private static string NumPrRaw(string numId, string ilvl) =>
        $"<w:numPr><w:ilvl w:val=\"{ilvl}\"/><w:numId w:val=\"{numId}\"/></w:numPr>";

    private static string ListPart(string abstractRef = "0", string numIdAttr = "1") =>
        Part(Abstract(0, Level(0, "decimal") + Level(1, "bullet")) + $"<w:num w:numId=\"{numIdAttr}\"><w:abstractNumId w:val=\"{abstractRef}\"/></w:num>");

    public static TheoryData<string, string> Cases => new()
    {
        { "numId in a paragraph", "1. a\n" },
        { "ilvl in a paragraph", "- a\n" },
        { "numId in a numbering instance", "1. a\n" },
        { "abstractNumId in a numbering instance", "1. a\n" },
        { "w:start of a level", "5. a\n" },
        { "w:startOverride of a level", "7. a\n" },
        { "numId in a style", "1. a\n" },
        { "outlineLvl in a paragraph", "## a\n" },
        { "gridSpan of a cell", "| a | b |\n| --- | --- |\n| c |  |\n" },
        { "footnote id in the definition", "x[^1]\n\n[^1]: note\n" },
    };

    private static string Run(string kind, bool encoded)
    {
        string one = Spell(1, encoded);
        switch (kind)
        {
            case "numId in a paragraph":
                return Convert(PWith(NumPrRaw(one, "0"), R("a")), numbering: ListPart());
            case "ilvl in a paragraph":
                return Convert(PWith(NumPrRaw("1", one), R("a")), numbering: ListPart());
            case "numId in a numbering instance":
                return Convert(PWith(NumPrRaw("1", "0"), R("a")), numbering: ListPart(numIdAttr: one));
            case "abstractNumId in a numbering instance":
                return Convert(
                    PWith(NumPrRaw("1", "0"), R("a")),
                    numbering: Part(Abstract(1, Level(0)) + $"<w:num w:numId=\"1\"><w:abstractNumId w:val=\"{one}\"/></w:num>"));
            case "w:start of a level":
                return Convert(
                    PWith(NumPrRaw("1", "0"), R("a")),
                    numbering: Part(Abstract(0, Level(0, start: 5).Replace("w:val=\"5\"", $"w:val=\"{Spell(5, encoded)}\"", StringComparison.Ordinal)) + Num(1, 0)));
            case "w:startOverride of a level":
                return Convert(
                    PWith(NumPrRaw("1", "0"), R("a")),
                    numbering: Part(Abstract(0, Level(0)) + Num(1, 0, Override(0, 7).Replace("w:val=\"7\"", $"w:val=\"{Spell(7, encoded)}\"", StringComparison.Ordinal))));
            case "numId in a style":
                return Convert(
                    PWith("<w:pStyle w:val=\"L\"/>", R("a")),
                    StyleXml.StylesPart(StyleXml.Style("L", name: "L", paragraphProperties: $"<w:numPr><w:numId w:val=\"{one}\"/></w:numPr>")),
                    numbering: ListPart());
            case "outlineLvl in a paragraph":
                return Convert(PWith($"<w:outlineLvl w:val=\"{one}\"/>", R("a")));
            case "gridSpan of a cell":
                return Convert(Table(2, Tr(Tc(PT("a")), Tc(PT("b"))), Tr(Tc(PT("c"), $"<w:gridSpan w:val=\"{Spell(2, encoded)}\"/>"))));
            case "footnote id in the definition":
                return Convert(DocxWithNotes(P(R("x"), FootnoteRef(1)), SeparatedFootnotes(Note(one, PT("note"))), null));
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void NumericAttribute_WrittenInPlainDigitsHasTheExpectedEffect(string kind, string expected) =>
        Assert.Equal(expected, Run(kind, encoded: false));

    [Theory]
    [MemberData(nameof(Cases))]
    public void NumericAttribute_WrittenWithCharacterReferencesMeansTheSameNumber(string kind, string expected) =>
        Assert.Equal(expected, Run(kind, encoded: true));

    [Theory]
    [InlineData("w")]
    [InlineData("&#119;")]
    [InlineData("&#119; w")]
    public void AlternateContentRequires_WrittenWithACharacterReferenceIsUnderstood(string requires)
    {
        string body = $"<mc:AlternateContent><mc:Choice Requires=\"{requires}\">{P(R("chosen"))}</mc:Choice><mc:Fallback>{P(R("fallback"))}</mc:Fallback></mc:AlternateContent>";

        Assert.Equal("chosen\n", Convert(body));
    }
}
