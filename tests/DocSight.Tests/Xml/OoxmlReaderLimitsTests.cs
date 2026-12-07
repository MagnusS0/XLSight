using System.Text;
using DocSight.Internal.Xml;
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
        Assert.Equal(wholeReader.RepairCount, chunkedReader.RepairCount);
        Assert.Equal(wholeReader.SkippedUnknownNamespaceCount, chunkedReader.SkippedUnknownNamespaceCount);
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

        long before = GC.GetAllocatedBytesForCurrentThread();
        while (reader.Read())
        {
            events++;
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(events > 50_000, $"Only {events} events were read.");
        Assert.Equal(0, allocated);
        Assert.True(reader.RepairCount > 0);
    }
}
