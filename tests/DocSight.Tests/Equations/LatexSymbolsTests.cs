using System.Globalization;
using System.Text;
using DocSight.Internal.Equations;
using Xunit;

namespace DocSight.Tests.Equations;

// LatexTables.tsv is read from anydoc's tex.rs by .local/parity/omml_expect.py (MIT, see Golden/NOTICE).
public sealed class LatexSymbolsTests
{
    private static readonly string[] s_notFunctions = ["Sin", "sinx", "", "si", "PR"];

    private delegate ReadOnlySpan<byte> Lookup(int cp);

    private static Dictionary<int, string> Table(string kind) => OmmlLatexWriterTests.Rows("LatexTables.tsv")
        .Where(row => string.Equals(row[0], kind, StringComparison.Ordinal))
        .ToDictionary(static row => int.Parse(row[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture), static row => row[2]);

    private static void AssertEveryEntryAndNothingElse(string kind, Lookup lookup, string unlisted)
    {
        Dictionary<int, string> table = Table(kind);
        Assert.NotEmpty(table);
        foreach ((int cp, string expected) in table)
        {
            OmmlLatexWriterTests.AssertLatex(expected, Encoding.UTF8.GetString(lookup(cp)), $"U+{cp:X4}");
        }

        for (int cp = 0; cp < 0x10000; cp++)
        {
            if (!table.ContainsKey(cp) && cp is < 0xD800 or >= 0xE000)
            {
                OmmlLatexWriterTests.AssertLatex(unlisted, Encoding.UTF8.GetString(lookup(cp)), $"U+{cp:X4} is not in tex.rs");
            }
        }
    }

    [Fact]
    public void Symbol_MatchesEveryEntryOfTexRsAndMapsNothingElse()
    {
        int[] invisible = [.. Table("S").Where(static e => e.Value.Length == 0).Select(static e => e.Key)];
        AssertEveryEntryAndNothingElse("S", static cp => LatexSymbols.Symbol(cp), string.Empty);

        Assert.Equal(6, invisible.Length);
        Assert.All(invisible, static cp => Assert.True(LatexSymbols.IsInvisible(cp)));
        Assert.False(LatexSymbols.IsInvisible('a'));
    }

    [Fact]
    public void Delimiter_MatchesEveryEntryOfTexRsAndWritesADotForTheRest() =>
        AssertEveryEntryAndNothingElse("D", static cp => LatexSymbols.Delimiter(cp), ".");

    [Fact]
    public void Accent_MatchesEveryEntryOfTexRsAndMapsNothingElse() =>
        AssertEveryEntryAndNothingElse("A", static cp => LatexSymbols.Accent(cp), string.Empty);

    [Fact]
    public void KnownFunctionNames_AreThe32OfTexRs()
    {
        string[] names = [.. OmmlLatexWriterTests.Rows("LatexTables.tsv").Where(static row => string.Equals(row[0], "F", StringComparison.Ordinal)).Select(static row => row[1])];

        Assert.Equal(32, names.Length);
        Assert.All(names, static name => Assert.True(LatexSymbols.IsKnownFunction(Encoding.UTF8.GetBytes(name)), name));
        Assert.All(s_notFunctions, static name => Assert.False(LatexSymbols.IsKnownFunction(Encoding.UTF8.GetBytes(name)), name));
    }
}
