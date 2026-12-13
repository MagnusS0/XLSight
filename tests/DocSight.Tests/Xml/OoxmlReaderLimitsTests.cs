using System.Text;
using DocSight.Internal.Xml;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.XmlEventSupport;

namespace DocSight.Tests.Xml;

public sealed class OoxmlReaderLimitsTests
{
    private const string ComplexUnit =
        """<w:p><w:r><w:t>caf&#233; &amp; wörld €</w:t></w:r><f:x xmlns:f="urn:f"><w:r/><w:t>skip</w:t></f:x></w:p>"""
        + """<w:p><w:r><w:t>mismatch</w:p></w:q><w:p><w:p/>"""
        + """<mc:AlternateContent><mc:Choice Requires="wps"><w:p><w:r><w:t>c</w:t></w:r></w:p></mc:Choice><mc:Fallback><w:p/></mc:Fallback></mc:AlternateContent>"""
        + """<w:tbl><w:tr><w:tc><w:p/><w:tc/><w:tr><w:tc/></w:tbl>""";

    private static readonly string s_declarations = $""" xmlns:mc="{Mc}" xmlns:wps="{Wps}" """;

    private static string Nested(int levels, string open, string close) =>
        string.Concat(Enumerable.Repeat(open, levels)) + string.Concat(Enumerable.Repeat(close, levels));

    [Fact]
    public void ElementNestingAtTheCap_IsReadAndOneLevelBeyondFailsWithLimitExceeded()
    {
        // The root element takes one level.
        int deepest = OoxmlReader.MaxElementDepth - 1;

        string atCap = Dump(Doc(Nested(deepest, "<w:sdt>", "</w:sdt>")));
        DocSightException ex = Assert.Throws<DocSightException>(
            () => Dump(Doc(Nested(deepest + 1, "<w:sdt>", "</w:sdt>"))));

        Assert.Equal(deepest + 1, atCap.Count(static c => c == '<') / 2);
        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
    }

    [Fact]
    public void NamespaceBindingsAtTheCap_AreReadAndOneBindingBeyondFailsWithLimitExceeded()
    {
        // The w prefix of Doc takes one binding.
        string atCap = Doc("<w:p/>", Declarations(NamespaceScope.MaxBindings - 1));
        string beyond = Doc("<w:p/>", Declarations(NamespaceScope.MaxBindings));

        Assert.Contains("<W:p>", Dump(atCap), StringComparison.Ordinal);
        DocSightException ex = Assert.Throws<DocSightException>(() => Dump(beyond));
        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
        Assert.Contains($"more than {NamespaceScope.MaxBindings} namespace prefixes", ex.Message, StringComparison.Ordinal);

        static string Declarations(int count) =>
            string.Concat(Enumerable.Range(0, count).Select(static i => $""" xmlns:p{i}="urn:p{i}" """));
    }

    [Fact]
    public void ElementNestingInsideASkippedSubtree_CountsAgainstTheCap()
    {
        string xml = Doc(
            """<f:root xmlns:f="urn:f">""" + Nested(OoxmlReader.MaxElementDepth, "<f:e>", "</f:e>") + "</f:root>");

        DocSightException ex = Assert.Throws<DocSightException>(() => Dump(xml));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(257)]
    public void ReadSize_DoesNotChangeTheEventStream(int chunkSize)
    {
        string xml = Doc(ComplexUnit + ComplexUnit, s_declarations);

        string whole = Dump(xml, chunkSize: null, out OoxmlReader wholeReader);
        string chunked = Dump(xml, chunkSize, out OoxmlReader chunkedReader);

        Assert.Equal(whole, chunked);
        Assert.Contains("caf&#233; &amp; wörld €", whole, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadingAfterWarmUp_AllocatesNothingPerElement()
    {
        var body = new StringBuilder();
        for (int i = 0; i < 3000; i++)
        {
            body.Append(ComplexUnit);
        }

        using var part = OpenPart(Doc(body.ToString(), s_declarations));
        var reader = new OoxmlReader(part);
        int events = 0;
        while (events < 2000 && reader.Read())
        {
            events++;
        }

        // One-off allocations by the JIT can land in either measurement, so the test allows a fixed amount in each.
        // An allocation per element would add at least 16 bytes for each of the 100,000 events of the long stretch.
        long before = GC.GetAllocatedBytesForCurrentThread();
        int shortStretch = 0;
        while (shortStretch < 5_000 && reader.Read())
        {
            shortStretch++;
        }

        long shortRun = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        int longStretch = 0;
        while (reader.Read())
        {
            longStretch++;
        }

        long longRun = GC.GetAllocatedBytesForCurrentThread() - before;
        events += shortStretch + longStretch;

        Assert.True(events > 50_000, $"Only {events} events were read.");
        Assert.True(longStretch > 10 * shortStretch / 2, $"The long stretch had only {longStretch} events.");
        Assert.True(shortRun < 16 * 1024 && longRun < 16 * 1024, $"{shortStretch} events: {shortRun} bytes, {longStretch} events: {longRun} bytes");
    }
}
