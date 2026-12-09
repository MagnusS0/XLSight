using DocSight.Internal.Xml;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.XmlEventSupport;

namespace DocSight.Tests.Xml;

public sealed class ElementRepairTests
{
    [Fact]
    public void WellFormedDocument_ReportsEveryElementAndTextWithoutRepairs()
    {
        string dump = Dump(Doc("<w:p><w:r><w:t>Hello</w:t></w:r></w:p>"), chunkSize: null, out OoxmlReader reader);

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W:p>",
                "    <W:r>",
                "      <W:t>",
                "        \"Hello\"",
                "      </W:t>",
                "    </W:r>",
                "  </W:p>",
                "</W:document>"),
            dump);
        Assert.Equal(0, reader.RepairCount);
    }

    [Fact]
    public void EmptyElementTag_ProducesAStartAndAnUnrepairedEnd()
    {
        Assert.Equal(
            Lines("<W:document>", "  <W:p>", "  </W:p>", "</W:document>"),
            Dump(Doc("<w:p/>")));
    }

    [Fact]
    public void TextOutsideTheRootElement_IsNotReported()
    {
        Assert.Equal(Lines("<W:document>", "</W:document>"), Dump($"\n{Doc(string.Empty)}\n"));
    }

    [Fact]
    public void TextEntitiesAndCData_AreReportedRaw()
    {
        string dump = Dump(Doc("<w:t>a &amp; b<![CDATA[<c>]]></w:t>"));

        Assert.Contains("\"a &amp; b<c>\"", dump, StringComparison.Ordinal);
    }

    [Fact]
    public void EndTagOfAnOuterElement_ClosesTheOpenElementsAboveIt()
    {
        string dump = Dump(Doc("<w:p><w:r><w:t>x</w:p>"), chunkSize: null, out OoxmlReader reader);

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W:p>",
                "    <W:r>",
                "      <W:t>",
                "        \"x\"",
                "      </W:t>!",
                "    </W:r>!",
                "  </W:p>",
                "</W:document>"),
            dump);
        Assert.Equal(1, reader.MismatchedEndTagCount);
        Assert.Equal(0, reader.StrayEndTagCount);
    }

    [Theory]
    [InlineData("<w:p></w:r></w:p>")]
    [InlineData("<w:p></x:p></w:p>")]
    [InlineData("<w:p></w:P></w:p>")]
    public void EndTagThatMatchesNoOpenElement_IsIgnored(string body)
    {
        string dump = Dump(Doc(body), chunkSize: null, out OoxmlReader reader);

        Assert.Equal(Lines("<W:document>", "  <W:p>", "  </W:p>", "</W:document>"), dump);
        Assert.Equal(1, reader.StrayEndTagCount);
    }

    [Fact]
    public void EndTagAfterTheRootHasClosed_IsIgnored()
    {
        string dump = Dump(Doc(string.Empty) + "</w:document>", chunkSize: null, out OoxmlReader reader);

        Assert.Equal(Lines("<W:document>", "</W:document>"), dump);
        Assert.Equal(1, reader.StrayEndTagCount);
    }

    [Fact]
    public void ElementsStillOpenAtTheEndOfThePart_AreClosedAsRepaired()
    {
        string dump = Dump(Doc("<w:p><w:r><w:t>Unclosed").Replace("</w:document>", string.Empty, StringComparison.Ordinal), chunkSize: null, out OoxmlReader reader);

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W:p>",
                "    <W:r>",
                "      <W:t>",
                "        \"Unclosed\"",
                "      </W:t>!",
                "    </W:r>!",
                "  </W:p>!",
                "</W:document>!"),
            dump);
        Assert.Equal(4, reader.UnclosedAtEndCount);
    }

    [Fact]
    public void ParagraphStartedInsideAnOpenParagraph_ClosesTheOpenParagraphFirst()
    {
        string dump = Dump(
            Doc("<w:p><w:r><w:t>a<w:p><w:r><w:t>b</w:t></w:r></w:p>"),
            chunkSize: null,
            out OoxmlReader reader);

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W:p>",
                "    <W:r>",
                "      <W:t>",
                "        \"a\"",
                "      </W:t>!",
                "    </W:r>!",
                "  </W:p>!",
                "  <W:p>",
                "    <W:r>",
                "      <W:t>",
                "        \"b\"",
                "      </W:t>",
                "    </W:r>",
                "  </W:p>",
                "</W:document>"),
            dump);
        Assert.Equal(3, reader.AutoClosedElementCount);
    }

    [Fact]
    public void ParagraphInsideTextBoxContent_IsNotAnAutoCloseOfTheEnclosingParagraph()
    {
        string dump = Dump(
            Doc("<w:p><w:r><w:txbxContent><w:p><w:r><w:t>in</w:t></w:r></w:p></w:txbxContent></w:r></w:p>"),
            chunkSize: null,
            out OoxmlReader reader);

        Assert.DoesNotContain('!', dump);
        Assert.Equal(0, reader.RepairCount);
    }

    [Fact]
    public void ParagraphInsideAnInlineContentControlOfAnOpenParagraph_ClosesTheParagraph()
    {
        string dump = Dump(
            Doc("<w:p><w:sdt><w:sdtContent><w:p/></w:sdtContent></w:sdt></w:p>"),
            chunkSize: null,
            out OoxmlReader reader);

        Assert.Equal(3, reader.AutoClosedElementCount);
        Assert.Contains("</W:p>!", dump, StringComparison.Ordinal);
    }

    [Fact]
    public void RowStartedInsideAnOpenRow_ClosesTheOpenCellAndRowFirst()
    {
        string dump = Dump(
            Doc("<w:tbl><w:tr><w:tc><w:p><w:r><w:t>a</w:t></w:r></w:p><w:tr><w:tc/></w:tr></w:tbl>"),
            chunkSize: null,
            out OoxmlReader reader);

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W:tbl>",
                "    <W:tr>",
                "      <W:tc>",
                "        <W:p>",
                "          <W:r>",
                "            <W:t>",
                "              \"a\"",
                "            </W:t>",
                "          </W:r>",
                "        </W:p>",
                "      </W:tc>!",
                "    </W:tr>!",
                "    <W:tr>",
                "      <W:tc>",
                "      </W:tc>",
                "    </W:tr>",
                "  </W:tbl>",
                "</W:document>"),
            dump);
        Assert.Equal(2, reader.AutoClosedElementCount);
    }

    [Fact]
    public void CellStartedInsideAnOpenCell_ClosesTheOpenCellFirst()
    {
        string dump = Dump(
            Doc("<w:tbl><w:tr><w:tc><w:p/><w:tc><w:p/></w:tc></w:tr></w:tbl>"),
            chunkSize: null,
            out OoxmlReader reader);

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W:tbl>",
                "    <W:tr>",
                "      <W:tc>",
                "        <W:p>",
                "        </W:p>",
                "      </W:tc>!",
                "      <W:tc>",
                "        <W:p>",
                "        </W:p>",
                "      </W:tc>",
                "    </W:tr>",
                "  </W:tbl>",
                "</W:document>"),
            dump);
        Assert.Equal(1, reader.AutoClosedElementCount);
    }

    [Fact]
    public void NestedTableInsideACell_IsNotAnAutoCloseOfTheOuterRowOrCell()
    {
        string dump = Dump(
            Doc("<w:tbl><w:tr><w:tc><w:tbl><w:tr><w:tc><w:p/></w:tc></w:tr></w:tbl><w:p/></w:tc><w:tc/></w:tr></w:tbl>"),
            chunkSize: null,
            out OoxmlReader reader);

        Assert.DoesNotContain('!', dump);
        Assert.Equal(0, reader.RepairCount);
    }

    [Fact]
    public void RowLevelContentControl_KeepsItsRowsWithoutAutoClose()
    {
        string dump = Dump(
            Doc("<w:tbl><w:sdt><w:sdtContent><w:tr><w:tc/></w:tr><w:tr><w:tc/></w:tr></w:sdtContent></w:sdt></w:tbl>"),
            chunkSize: null,
            out OoxmlReader reader);

        Assert.DoesNotContain('!', dump);
        Assert.Equal(0, reader.RepairCount);
    }

    [Fact]
    public void AnydocMismatchedSnapshot_StraysTheForeignEndTagAndLetsTheBodyEndTagClosetheParagraph()
    {
        // Same structure as anydoc's malformed/mismatched--recovers.docx.
        const string Xml =
            $"""<?xml version="1.0"?><w:document xmlns:w="{W}"><w:body><w:p><w:r><w:t>Mismatched tags</w:t></w:r></w:q></w:body></w:document>""";

        string dump = Dump(Xml, chunkSize: null, out OoxmlReader reader);

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W:body>",
                "    <W:p>",
                "      <W:r>",
                "        <W:t>",
                "          \"Mismatched tags\"",
                "        </W:t>",
                "      </W:r>",
                "    </W:p>!",
                "  </W:body>",
                "</W:document>"),
            dump);
        Assert.Equal(1, reader.StrayEndTagCount);
        Assert.Equal(1, reader.MismatchedEndTagCount);
    }

    [Fact]
    public void AnydocUnclosedSnapshot_ClosesEveryOpenElementAtTheEndOfThePart()
    {
        // Same structure as anydoc's malformed/unclosed--recovers.docx: no end tags at all.
        const string Xml =
            $"""<?xml version="1.0"?><w:document xmlns:w="{W}"><w:body><w:p><w:r><w:t>Unclosed paragraph text""";

        string dump = Dump(Xml, chunkSize: null, out OoxmlReader reader);

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W:body>",
                "    <W:p>",
                "      <W:r>",
                "        <W:t>",
                "          \"Unclosed paragraph text\"",
                "        </W:t>!",
                "      </W:r>!",
                "    </W:p>!",
                "  </W:body>!",
                "</W:document>!"),
            dump);
        Assert.Equal(5, reader.UnclosedAtEndCount);
    }

    [Fact]
    public void SkipChildren_HidesTheChildrenButKeepsTheEndEvent()
    {
        using var part = OpenPart(Doc("<w:p><w:r><w:t>hidden</w:t></w:r><w:unclosed></w:p><w:p/>"));
        var reader = new OoxmlReader(part);
        var events = new List<string>();
        while (reader.Read())
        {
            events.Add($"{reader.Kind}:{System.Text.Encoding.UTF8.GetString(reader.LocalName)}");
            if (reader.Kind == OoxmlEventKind.Start && reader.LocalName.SequenceEqual("p"u8) && events.Count == 2)
            {
                reader.SkipChildren();
            }
        }

        Assert.Equal(
            ["Start:document", "Start:p", "End:p", "Start:p", "End:p", "End:document"],
            events);
    }

    [Fact]
    public void SkipChildren_OnAnEmptyElementOrAfterAnEndEvent_ChangesNothingOrThrows()
    {
        using var part = OpenPart(Doc("<w:p/>"));
        var reader = new OoxmlReader(part);

        Assert.Throws<InvalidOperationException>(reader.SkipChildren);
        Assert.True(reader.Read());
        Assert.True(reader.Read());
        reader.SkipChildren();
        Assert.True(reader.Read());
        Assert.Equal(OoxmlEventKind.End, reader.Kind);
    }

    [Fact]
    public void AutoClosedStartTag_CountsItsNamespaceRebindingOnce()
    {
        _ = Dump(
            Doc($"""<w:p><w:p xmlns:x="{W}"/>""", """ xmlns:x="urn:other" """),
            chunkSize: null,
            out OoxmlReader reader);

        Assert.Equal(1, reader.AutoClosedElementCount);
        Assert.Equal(1, reader.PrefixRebindingCount);
    }
}
