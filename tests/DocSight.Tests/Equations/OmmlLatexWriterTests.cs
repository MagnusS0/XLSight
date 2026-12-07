using System.Globalization;
using System.Reflection;
using System.Text;
using System.Xml;
using DocSight.Internal.Conversion;
using DocSight.Internal.Equations;
using DocSight.Internal.Xml;
using Xunit;

namespace DocSight.Tests.Equations;

// The expected strings of AnydocExpectations.tsv, AnydocFold.tsv and LatexTables.tsv come from anydoc 0.2.5 (MIT, see Golden/NOTICE);
// .local/parity/omml_expect.py makes them. A row of AnydocExpectations.tsv is: name, OMML, the LaTeX that anydoc writes.
public sealed class OmmlLatexWriterTests
{
    private const string MathNs = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    private const string WordNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private static readonly int[] s_chunks = [int.MaxValue, 1, 5];

    private readonly record struct Ev(char Kind, NsClass Ns, byte[] Bytes, byte[] Value);

    internal static IEnumerable<string[]> Rows(string file) =>
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Equations", file)).Select(static line => line.Split('\t'));

    public static TheoryData<string, string, string> AnydocRows()
    {
        var data = new TheoryData<string, string, string>();
        foreach (string[] row in Rows("AnydocExpectations.tsv"))
        {
            data.Add(row[0], row[1], row[2]);
        }

        return data;
    }

    internal static void AssertLatex(string expected, string actual, string context) =>
        Assert.True(string.Equals(expected, actual, StringComparison.Ordinal), $"{context}: expected {expected}, got {actual}");

    private static string R(string text, string properties = "") => $"<m:r>{properties}<m:t>{text}</m:t></m:r>";

    private static List<Ev> Parse(string body)
    {
        var events = new List<Ev>();
        using var reader = XmlReader.Create(new StringReader($"<m:oMath xmlns:m=\"{MathNs}\" xmlns:w=\"{WordNs}\">{body}</m:oMath>"));
        var end = new Ev('>', NsClass.Unbound, [], []);
        int depth = 0;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    bool empty = reader.IsEmptyElement;
                    if (++depth > 1)
                    {
                        NsClass ns = reader.NamespaceURI switch { MathNs => NsClass.M, WordNs => NsClass.W, _ => NsClass.Other };
                        events.Add(new Ev('<', ns, Encoding.UTF8.GetBytes(reader.LocalName), Encoding.UTF8.GetBytes(reader.GetAttribute("val", reader.NamespaceURI) ?? string.Empty)));
                        if (empty)
                        {
                            events.Add(end);
                        }
                    }

                    if (empty)
                    {
                        depth--;
                    }

                    break;
                case XmlNodeType.EndElement:
                    if (depth-- > 1)
                    {
                        events.Add(end);
                    }

                    break;
                case XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.CDATA:
                    events.Add(new Ev('t', NsClass.Unbound, Encoding.UTF8.GetBytes(reader.Value), []));
                    break;
            }
        }

        return events;
    }

    private static void Replay(OmmlLatexWriter writer, List<Ev> events, int chunk = int.MaxValue)
    {
        writer.Begin();
        foreach (Ev e in events)
        {
            switch (e.Kind)
            {
                case '<':
                    writer.StartElement(e.Ns, e.Bytes, e.Value);
                    break;
                case '>':
                    writer.EndElement();
                    break;
                default:
                    for (int i = 0; i < e.Bytes.Length; i += chunk)
                    {
                        writer.Text(e.Bytes.AsSpan(i, Math.Min(chunk, e.Bytes.Length - i)));
                    }

                    break;
            }
        }
    }

    // The text is fed in pieces of `chunk` bytes, which can end inside a code point.
    internal static string Convert(string body, int chunk = int.MaxValue)
    {
        using var writer = new OmmlLatexWriter();
        Replay(writer, Parse(body), chunk);
        string latex = Encoding.UTF8.GetString(writer.Finish());
        Assert.False(writer.Overflowed);
        return latex;
    }

    [Fact]
    public void AnydocUnitTest_OmmlStructuresMapToLatexCommands()
    {
        string latex = Convert(string.Concat(
            "<m:f><m:num><m:r><m:t>a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f>",
            "<m:sSup><m:e><m:r><m:t>x</m:t></m:r></m:e><m:sup><m:r><m:t>2</m:t></m:r></m:sup></m:sSup>",
            "<m:rad><m:radPr><m:degHide m:val=\"1\"/></m:radPr><m:deg/><m:e><m:r><m:t>y</m:t></m:r></m:e></m:rad>",
            "<m:nary><m:naryPr><m:chr m:val=\"∑\"/><m:limLoc m:val=\"undOvr\"/></m:naryPr>",
            "<m:sub><m:r><m:t>i=1</m:t></m:r></m:sub><m:sup><m:r><m:t>n</m:t></m:r></m:sup>",
            "<m:e><m:r><m:t>i</m:t></m:r></m:e></m:nary>",
            "<m:d><m:dPr><m:begChr m:val=\"⟨\"/><m:endChr m:val=\"⟩\"/></m:dPr><m:e><m:r><m:t>α</m:t></m:r></m:e></m:d>",
            "<m:func><m:fName><m:r><m:rPr><m:sty m:val=\"p\"/></m:rPr><m:t>sin</m:t></m:r></m:fName>",
            "<m:e><m:r><m:t>θ</m:t></m:r></m:e></m:func>"));

        Assert.Equal("\\frac{a}{b}x^{2}\\sqrt{y}\\sum_{i=1}^{n}{i}\\left\\langle\\alpha\\right\\rangle\\sin{\\theta}", latex);
    }

    [Fact]
    public void AnydocUnitTest_NormalTextAndStyledAlphanumerics()
    {
        string latex = Convert(R("for all ", "<m:rPr><m:nor/></m:rPr>") + R("𝐱 ∈ ℝ"));

        Assert.Equal("\\text{for all }\\mathbf{x} \\in \\mathbb{R}", latex);
    }

    // Each row is one case of 2.5 items 2 and 4 to 7. Every row also runs with the text cut into 1 and 5 byte pieces (review S4).
    [Theory]
    [MemberData(nameof(AnydocRows))]
    public void Anydoc_LatexIsReproducedByteForByte(string name, string omml, string expected)
    {
        foreach (int chunk in s_chunks)
        {
            AssertLatex(expected, Convert(omml, chunk), $"{name}, chunk {chunk}");
        }
    }

    // Random trees (seeded script) with shuffled and doubled arguments, stray children, properties, and styled text; every row ends in a letter.
    [Fact]
    public void Anydoc_RandomEquationsAreReproducedByteForByte()
    {
        foreach (string[] row in Rows("AnydocRandom.tsv"))
        {
            string actual = Convert(row[1], chunk: 7);
            AssertLatex(row[2], actual, $"{row[0]}: {row[1]}");
        }
    }

    [Fact]
    public void Anydoc_FoldedAlphanumericsAreReproducedForEveryCodePoint()
    {
        foreach (string[] row in Rows("AnydocFold.tsv"))
        {
            string actual = Convert(R(char.ConvertFromUtf32(int.Parse(row[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture))));
            AssertLatex(row[1], actual, $"U+{row[0]}");
        }
    }

    [Fact]
    public void Text_SplitAtEveryByteOffset_GivesTheLatexOfTheWholeText()
    {
        string body = R("𝐚𝐛😀𝐜α", "<m:rPr><m:sty m:val=\"p\"/></m:rPr>") + "<m:t>𝔸𝔸b</m:t>";
        string whole = Convert(body);
        for (int chunk = 1; chunk < 40; chunk++)
        {
            Assert.Equal(whole, Convert(body, chunk));
        }
    }

    // MD-MTH-06: past a limit the caller takes the fragments as text; a call that sets Overflowed is not part of them.
    [Fact]
    public void MD_MTH_06_ArenaOverflowGivesTheFragmentsConvertedSoFarInDocumentOrder()
    {
        using var writer = new OmmlLatexWriter();
        Replay(writer, Parse("<m:f>" + "<m:num>" + R("start") + "</m:num><m:den>" + R(new string('a', 20_000)) + "</m:den></m:f>"), chunk: 4096);

        Assert.True(writer.Overflowed);
        Assert.Equal("start" + new string('a', 3 * 4096), Encoding.UTF8.GetString(writer.TakeFragments()));
    }

    [Theory]
    [InlineData(62, false)]
    [InlineData(63, true)]
    public void MD_MTH_06_Depth65Overflows(int wrappers, bool overflows)
    {
        using var writer = new OmmlLatexWriter();
        Replay(writer, Parse(R("a") + string.Concat(Enumerable.Repeat("<m:zzz>", wrappers)) + R("b") + string.Concat(Enumerable.Repeat("</m:zzz>", wrappers))));

        Assert.Equal(overflows, writer.Overflowed);
        if (overflows)
        {
            Assert.Equal("a", Encoding.UTF8.GetString(writer.TakeFragments()));
        }
        else
        {
            Assert.Equal("ab", Encoding.UTF8.GetString(writer.Finish()));
        }
    }

    [Fact]
    public void MD_MTH_06_LatexAbove8KiBOverflowsAtTheEndAndKeepsTheWholeEquationAsFragments()
    {
        using var writer = new OmmlLatexWriter();
        Replay(writer, Parse(R(new string('a', 5000)) + R(new string('b', 5000))));

        _ = writer.Finish();

        Assert.True(writer.Overflowed);
        Assert.Equal(new string('a', 5000) + new string('b', 5000), Encoding.UTF8.GetString(writer.TakeFragments()));
    }

    [Fact]
    public void MD_LIM_01_TenThousandEquationsThroughOneWriterAllocateNothingAfterWarmUp()
    {
        List<Ev> events = Parse(string.Concat(
            "<m:f><m:num>", R("𝐚+α"), "</m:num><m:den><m:sSup><m:e>", R("x"), "</m:e><m:sup>", R("2"), "</m:sup></m:sSup></m:den></m:f>",
            "<m:d><m:e>", R("a"), "</m:e><m:e>", R("b"), "</m:e></m:d><m:m><m:mr><m:e>", R("c"), "</m:e></m:mr></m:m>"));
        using var writer = new OmmlLatexWriter();
        long Run(int count)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < count; i++)
            {
                Replay(writer, events);
                _ = writer.Finish();
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        _ = Run(100);
        long smallest = Math.Min(Run(10_000), Math.Min(Run(10_000), Run(10_000)));

        Assert.True(smallest < 1024, $"{smallest} bytes");
    }

    // D3a: anydoc writes ^ as text as \char`^, which holds a backtick.
    [Fact]
    public void D3a_CircumflexAsTextIsHatNotCharBacktick() => Assert.Equal("a\\hat{}b", Convert(R("a^b")));

    // D3b: anydoc writes x\ for x and a no-break space; the closing $ of the span would be escaped by the backslash.
    [Theory]
    [InlineData("x\u00A0", "x")]
    [InlineData("x\u00A0\u00A0 ", "x")]
    [InlineData("x\u00A0y", "x\\ y")]
    public void D3b_TrailingUnpairedBackslashIsDropped(string text, string expected) => Assert.Equal(expected, Convert(R(text)));

    // D3c: anydoc writes ab.
    [Theory]
    [InlineData("<w:vanish/>", "b")]
    [InlineData("<w:vanish w:val=\"1\"/>", "b")]
    [InlineData("<w:vanish w:val=\"0\"/>", "ab")]
    [InlineData("<w:vanish w:val=\"false\"/>", "ab")]
    public void D3c_RunWithVanishIsDropped(string vanish, string expected) =>
        Assert.Equal(expected, Convert($"<m:r><w:rPr>{vanish}</w:rPr><m:t>a</m:t></m:r>" + R("b")));

    [Fact]
    public void BodyReader_DoesNotHoldTheConverterYet()
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        Assert.DoesNotContain(typeof(BodyReader).GetFields(all), static f => f.FieldType == typeof(OmmlLatexWriter));
    }
}
