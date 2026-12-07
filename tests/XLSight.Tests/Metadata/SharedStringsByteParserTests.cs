using System.Text;
using XLSight.Internal.Metadata;
using Xunit;

namespace XLSight.Tests.Metadata;

/// <summary>
/// Tests for <see cref="SharedStringsByteParser"/> covering edge cases not reached
/// by the existing <see cref="SharedStringsParserTests"/> via the delegating wrapper.
/// </summary>
public sealed class SharedStringsByteParserTests
{
    private static MemoryStream Utf8(string xml)
        => new MemoryStream(Encoding.UTF8.GetBytes(xml));

    /// <summary>Returns at most one byte per <see cref="Read"/> call, forcing every
    /// multi-byte lookahead in the parser through its slowest, most-refilled path.</summary>
    private sealed class OneByteAtATimeStream(byte[] data) : Stream
    {
        private int _pos;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos >= data.Length || count == 0) { return 0; }
            buffer[offset] = data[_pos++];
            return 1;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // ── Empty SST (no <si> elements) ────────────────────────────────────────

    [Fact]
    public void Parse_SstWithNoSiElements_ReturnsEmptyTable()
    {
        using var stream = Utf8("""<sst uniqueCount="0"></sst>""");
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(0, result.Count);
        Assert.Equal(0, result.CacheLength);
        Assert.Equal(0, result.FirstInfoChunkLength);
    }

    [Fact]
    public void Parse_EmptySst_SelfClosingTag_ReturnsEmptyTable()
    {
        using var stream = Utf8("""<sst/>""");
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(0, result.Count);
        Assert.Equal(131072, result.CacheLength);
    }

    [Fact]
    public void Parse_SstWithDeclaredUniqueCount_SizesCacheAndInfoChunkToWorkbook()
    {
        using var stream = Utf8("""
            <sst uniqueCount="3">
              <si><t>Alpha</t></si>
              <si><t>Beta</t></si>
              <si><t>Gamma</t></si>
            </sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);

        Assert.Equal(3, result.CacheLength);
        Assert.Equal(3, result.FirstInfoChunkLength);
        Assert.Equal(3, result.Count);
        Assert.Equal("Alpha", result.GetString(0));
        Assert.Equal("Gamma", result.GetString(2));
    }

    [Fact]
    public void Parse_MismatchedUniqueCount_GrowsFirstInfoChunkAndParsesAllEntries()
    {
        using var stream = Utf8("""
            <sst uniqueCount="1">
              <si><t>One</t></si>
              <si><t>Two</t></si>
              <si><t>Three</t></si>
            </sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);

        Assert.Equal(3, result.Count);
        Assert.Equal(SharedStringsByteParser.ParseState.InfoChunkSize, result.FirstInfoChunkLength);
        Assert.Equal("One", result.GetString(0));
        Assert.Equal("Three", result.GetString(2));
    }

    // ── Namespace-prefixed si element ────────────────────────────────────────

    [Fact]
    public void Parse_NamespacePrefixedSi_ExtractsTextCorrectly()
    {
        // CheckBackwardContext ':' path — <x:si> where ':' precedes "si"
        using var stream = Utf8("""
            <x:sst xmlns:x="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <x:si><t>PrefixedNamespace</t></x:si>
            </x:sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(1, result.Count);
        Assert.Equal("PrefixedNamespace", result.GetString(0));
    }

    [Fact]
    public void Parse_NamespacePrefixedSiMultiple_ExtractsAll()
    {
        using var stream = Utf8("""
            <x:sst xmlns:x="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <x:si><t>Alpha</t></x:si>
              <x:si><t>Beta</t></x:si>
              <x:si><t>Gamma</t></x:si>
            </x:sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(3, result.Count);
        Assert.Equal("Alpha", result.GetString(0));
        Assert.Equal("Beta", result.GetString(1));
        Assert.Equal("Gamma", result.GetString(2));
    }

    // ── XML entities inside <t> ──────────────────────────────────────────────

    [Fact]
    public void Parse_XmlEntitiesInT_StoredRawAndDecodedOnRead()
    {
        using var stream = Utf8("""
            <sst>
              <si><t>A &amp; B</t></si>
              <si><t>&lt;tag&gt;</t></si>
            </sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(2, result.Count);
        Assert.Equal("A & B", result.GetString(0));
        Assert.Equal("<tag>", result.GetString(1));
    }

    [Fact]
    public void Parse_ExcelEscapes_DecodesOnceAndCountsUtf16Units()
    {
        using var stream = Utf8("""
            <sst><si><t>&#95;x0041_ _x005F_x0042_ _xD83D__xDE00_ _xD800_ _x12G4_</t></si></sst>
            """);
        using SharedStringTable table = SharedStringsByteParser.Parse(stream);
        const string expected = "A _x0042_ 😀 \uD800 _x12G4_";
        Assert.Equal(expected.Length, table.GetCharCount(0));
        Assert.Equal(expected, table.GetString(0));
        Assert.Equal(expected.Length, table.GetCharCount(0));
    }

    [Fact]
    public void Parse_EscapeFlag_PreservesPlainAndEncodedEntryLengths()
    {
        using var stream = Utf8("""
            <sst>
              <si><t>Plain 😀</t></si>
              <si><t>_x0041_</t></si>
              <si><t>invalid _x12G4_</t></si>
              <si><t>After</t></si>
            </sst>
            """);
        using SharedStringTable table = SharedStringsByteParser.Parse(stream);
        string[] expected = ["Plain 😀", "A", "invalid _x12G4_", "After"];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i].Length, table.GetCharCount(i));
            Assert.Equal(expected[i], table.GetString(i));
        }
    }

    [Fact]
    public void Parse_RichTextEscapes_DoNotCrossTextElementsOrReadBoundaries()
    {
        using var stream = new OneByteAtATimeStream(Encoding.UTF8.GetBytes("""
            <sst>
              <si><r><t>_x00</t></r><r><t>41_</t></r></si>
              <si><r><t>_x005F_</t></r><r><t>x0041_</t></r></si>
              <si><t>_x0041_</t></si>
            </sst>
            """));
        using SharedStringTable table = SharedStringsByteParser.Parse(stream);
        string[] expected = ["_x0041_", "_x0041_", "A"];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i].Length, table.GetCharCount(i));
            Assert.Equal(expected[i], table.GetString(i));
        }
    }

    // ── <t xml:space="preserve"> ─────────────────────────────────────────────

    [Fact]
    public void Parse_TWithXmlSpacePreserve_CapturesSpaces()
    {
        // The byte parser doesn't special-case xml:space — it reads text after '>'
        using var stream = Utf8("""
            <sst>
              <si><t xml:space="preserve">  spaces  </t></si>
            </sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(1, result.Count);
        Assert.Equal("  spaces  ", result.GetString(0));
    }

    // ── Self-closing <si/> mixed with regular ────────────────────────────────

    [Fact]
    public void Parse_MixedEmptyAndNonEmptySi_ProducesCorrectEntries()
    {
        using var stream = Utf8("""
            <sst>
              <si/>
              <si><t>Second</t></si>
              <si/>
              <si><t>Fourth</t></si>
            </sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(4, result.Count);
        Assert.Equal("", result.GetString(0));
        Assert.Equal("Second", result.GetString(1));
        Assert.Equal("", result.GetString(2));
        Assert.Equal("Fourth", result.GetString(3));
    }

    // ── Self-closing <t/> (empty shared string) ──────────────────────────────

    // Regression: a self-closing <t/> was treated as an opening tag with no closer,
    // so the "skip to closing tag" step after it consumed the following </si> instead,
    // merging this entry with the next and shifting every later index by one.
    [Fact]
    public void Parse_SelfClosingTTag_ProducesEmptyStringWithoutShiftingLaterEntries()
    {
        using var stream = Utf8("""
            <sst>
              <si><t>First</t></si>
              <si><t/></si>
              <si><t>Third</t></si>
            </sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(3, result.Count);
        Assert.Equal("First", result.GetString(0));
        Assert.Equal("", result.GetString(1));
        Assert.Equal("Third", result.GetString(2));
    }

    // ── Entities split across partial reads ──────────────────────────────────

    // Regression: ResolveEntity only refilled once regardless of how little that
    // refill returned, so a stream serving very few bytes per read could leave the
    // buffer short of the terminating ';' and emit the entity as literal text.
    [Fact]
    public void Parse_NumericEntitiesUnderOneByteAtATimeReads_DecodeCorrectly()
    {
        using var stream = new OneByteAtATimeStream(Encoding.UTF8.GetBytes(
            "<sst><si><t>&#65;&#66;&#x43;</t></si></sst>"));
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(1, result.Count);
        Assert.Equal("ABC", result.GetString(0));
    }

    // ── Namespace-prefixed closing tag under partial reads ───────────────────

    // Regression: HandleClosingTag's lookahead guard assumed a fixed few bytes were
    // enough to judge "</...si>", but a namespace prefix needs more. Under partial
    // reads this made a genuine </x:si> look inconclusive; IsCloseSiTag returned
    // false instead of "not enough data yet", so the tag was treated as ordinary
    // content and the entry merged with the next one.
    [Fact]
    public void Parse_PrefixedSelfClosingTUnderOneByteAtATimeReads_DoesNotMergeEntries()
    {
        using var stream = new OneByteAtATimeStream(Encoding.UTF8.GetBytes(
            """
            <x:sst xmlns:x="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <x:si><t/></x:si>
              <x:si><t style="a/b"/></x:si>
              <x:si><t>Third</t></x:si>
            </x:sst>
            """));
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(3, result.Count);
        Assert.Equal("", result.GetString(0));
        Assert.Equal("", result.GetString(1));
        Assert.Equal("Third", result.GetString(2));
    }

    // Regression: IsCloseSiTag capped its prefix scan at a fixed 12 bytes, so a
    // namespace prefix at or past that length made it misjudge a genuine closing
    // tag as "not a match" instead of just needing another byte, merging entries.
    // Reproduces even on a single, unfragmented read -- no partial-read stream needed.
    [Theory]
    [InlineData("abcdefghijkl")]     // exactly at the old fixed cap
    [InlineData("abcdefghijklmnopqrstuvwxyz")]
    public void Parse_LongNamespacePrefix_DoesNotMergeEntries(string prefix)
    {
        using var stream = Utf8($"""
            <{prefix}:sst xmlns:{prefix}="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <{prefix}:si><t>First</t></{prefix}:si>
              <{prefix}:si><t/></{prefix}:si>
              <{prefix}:si><t>Third</t></{prefix}:si>
            </{prefix}:sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(3, result.Count);
        Assert.Equal("First", result.GetString(0));
        Assert.Equal("", result.GetString(1));
        Assert.Equal("Third", result.GetString(2));
    }

    // ── Rich text runs (<r><rPr/><t>) ────────────────────────────────────────

    [Fact]
    public void Parse_RichTextWithFormattingRuns_ConcatenatesTextOnly()
    {
        using var stream = Utf8("""
            <sst>
              <si>
                <r><rPr><b/></rPr><t>Bold</t></r>
                <r><t> and italic</t></r>
              </si>
            </sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(1, result.Count);
        Assert.Equal("Bold and italic", result.GetString(0));
    }

    // ── Large number of entries (exercises EnsureInfoCapacity) ───────────────

    [Fact]
    public void Parse_ManyEntries_AllParsedCorrectly()
    {
        const int count = 2048;
        var sb = new StringBuilder();
        sb.AppendLine("<sst>");
        for (int i = 0; i < count; i++)
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"<si><t>Entry{i}</t></si>");
        }
        sb.AppendLine("</sst>");

        using var stream = Utf8(sb.ToString());
        SharedStringTable result = SharedStringsByteParser.Parse(stream);

        Assert.Equal(count, result.Count);
        Assert.Equal("Entry0", result.GetString(0));
        Assert.Equal($"Entry{count - 1}", result.GetString(count - 1));
    }

    // ── Deeply nested rich text (exercises ProcessSiContent closing tag scan) ─

    [Fact]
    public void Parse_SiWithOnlyRPrAndNoT_ProducesEmptyString()
    {
        using var stream = Utf8("""
            <sst>
              <si><r><rPr><b/><i/></rPr></r></si>
            </sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(1, result.Count);
        Assert.Equal("", result.GetString(0));
    }

    // ── Single character strings ──────────────────────────────────────────────

    [Fact]
    public void Parse_SingleCharacterStrings_AllDistinct()
    {
        using var stream = Utf8("""
            <sst>
              <si><t>a</t></si>
              <si><t>b</t></si>
              <si><t>c</t></si>
            </sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(3, result.Count);
        Assert.Equal("a", result.GetString(0));
        Assert.Equal("b", result.GetString(1));
        Assert.Equal("c", result.GetString(2));
    }

    // ── Long string content (exercises arena growth) ─────────────────────────

    [Fact]
    public void Parse_VeryLongString_CapturedCorrectly()
    {
        string longText = new string('x', 8192);
        using var stream = Utf8($"<sst><si><t>{longText}</t></si></sst>");
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(1, result.Count);
        Assert.Equal(longText, result.GetString(0));
    }

    // ── Completely empty stream ───────────────────────────────────────────────

    [Fact]
    public void Parse_EmptyByteStream_ReturnsEmptyTable()
    {
        // Exercises the buf.IsExhausted path at the top of FindNextSiCandidate
        using var stream = new MemoryStream(Array.Empty<byte>());
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(0, result.Count);
    }

    // ── Malformed: unclosed <si> element ─────────────────────────────────────

    [Fact]
    public void Parse_UnclosedSiElement_GracefullyReturnsPartialData()
    {
        // Exercises the buf.IsExhausted break in ProcessSiContent
        using var stream = Utf8("""<sst><si><t>partial</t>""");
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(1, result.Count);
        Assert.Equal("partial", result.GetString(0));
    }

    // ── <si> with attribute containing '/' not followed by '>' ────────────────

    [Fact]
    public void Parse_SiWithSlashInAttribute_ParsesCorrectly()
    {
        // Exercises TryConsumeEmptyClose lines 182-183: '/' inside attribute value
        using var stream = Utf8("""
            <sst>
              <si style="a/b"><t>WithSlash</t></si>
            </sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(1, result.Count);
        Assert.Equal("WithSlash", result.GetString(0));
    }

    // ── <t> not followed by a tag-name boundary ──────────────────────────────

    [Fact]
    public void Parse_NonTTagStartingWithT_IsSkipped()
    {
        // Exercises TryHandleTTag lines 297-298: span[ltIdx+2] not a boundary char (e.g. 'a' in <tab>)
        using var stream = Utf8("""
            <sst>
              <si><tab>ignored</tab><t>real</t></si>
            </sst>
            """);
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(1, result.Count);
        Assert.Equal("real", result.GetString(0));
    }

    // ── Stream with content that avoids CanReadMore branch ────────────────────

    [Fact]
    public void Parse_ContentWithNoClosingTags_ReturnsEmpty()
    {
        // Buffer content has no '<' after content; CanReadMore false path in ProcessSiContent
        using var stream = Utf8("<sst><si>text without tags");
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(1, result.Count);
        Assert.Equal("", result.GetString(0)); // No <t> content found
    }

    // Excel caps a cell at 32 767 characters, but other writers do not. An entry larger
    // than the initial 256 KB staging buffer must still parse.
    [Fact]
    public void Parse_StringLargerThanInitialStagingBuffer_CapturedCorrectly()
    {
        string longText = new string('x', 1024 * 1024) + "&end";
        using var stream = Utf8($"<sst><si><t>{longText.Replace("&", "&amp;")}</t></si><si><t>next</t></si></sst>");
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Equal(2, result.Count);
        Assert.Equal(longText, result.GetString(0));
        Assert.Equal("next", result.GetString(1));
    }

    [Fact]
    public void Parse_StringLargerThanMaximumStagingSize_ThrowsMalformedWorkbook()
    {
        string longText = new string('x', 17 * 1024 * 1024);
        using var stream = Utf8($"<sst><si><t>{longText}</t></si></sst>");
        SharedStringTable result = SharedStringsByteParser.Parse(stream);
        Assert.Throws<MalformedWorkbookException>(() => result.GetString(0));
    }

    [Theory]
    [InlineData("&amp;")]
    [InlineData("&#65;")]
    [InlineData("&#xE9;")]
    [InlineData("&unknown;")]
    [InlineData("&")]
    public void Parse_EntryDecodingToMaximumStagingSize_KeepsEntry(string entity)
    {
        // The entity decodes to the last bytes of a maximum-size entry.
        const int maxSize = 16 * 1024 * 1024;
        string decoded = entity switch
        {
            "&amp;" => "&",
            "&#65;" => "A",
            "&#xE9;" => "\u00E9",
            _ => entity,
        };
        int padding = maxSize - Encoding.UTF8.GetByteCount(decoded);
        using var stream = Utf8($"<sst><si><t>{new string('x', padding)}{entity}</t></si></sst>");
        SharedStringTable result = SharedStringsByteParser.Parse(stream);

        string text = result.GetString(0);

        Assert.Equal(maxSize, Encoding.UTF8.GetByteCount(text));
        Assert.EndsWith(decoded, text, StringComparison.Ordinal);
    }

    [Fact]
    public void GetString_AfterOversizedEntryFailed_RethrowsForLaterIndexes()
    {
        string longText = new string('x', 17 * 1024 * 1024);
        using var stream = Utf8($"<sst><si><t>first</t></si><si><t>{longText}</t></si><si><t>next</t></si></sst>");
        SharedStringTable result = SharedStringsByteParser.Parse(stream);

        Assert.Equal("first", result.GetString(0));
        Assert.Throws<MalformedWorkbookException>(() => result.GetString(1));
        Assert.Throws<MalformedWorkbookException>(() => result.GetString(1));
        Assert.Throws<MalformedWorkbookException>(() => result.GetString(2));
        Assert.Equal("first", result.GetString(0));
    }

    [Fact]
    public void DispatchSiElement_AfterOversizedEntry_ReleasesGrownStagingBuffer()
    {
        string longText = new string('x', 1024 * 1024);
        using var stream = Utf8($"<sst><si><t>{longText}</t></si><si><t>next</t></si></sst>");
        var state = SharedStringsByteParser.StartParser(stream, out var buffer, out _);
        using (buffer)
        {
            Assert.True(SharedStringsByteParser.FindNextSiCandidate(buffer));
            SharedStringsByteParser.DispatchSiElement(buffer, state);

            Assert.Equal(256 * 1024, state.StagingBuf.Length);
            state.ReturnStagingBuffer();
        }
    }

    // A part can end inside a tag. The parser must keep the complete entries and stop,
    // because more data cannot arrive to complete the tag.
    [Theory]
    // An <si> that opened before the part ended counts as an entry.
    [InlineData("<si", 1)]
    [InlineData("<si><t>x</t><", 2)]
    [InlineData("<si><t", 2)]
    [InlineData("<x:si", 1)]
    public async Task Parse_PartTruncatedInsideTag_KeepsCompleteEntries(string tail, int expectedCount)
    {
        int count = await Task.Run(() =>
        {
            using var stream = Utf8($"<sst><si><t>first</t></si>{tail}");
            SharedStringTable result = SharedStringsByteParser.Parse(stream);
            Assert.Equal("first", result.GetString(0));
            return result.Count;
        }).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(expectedCount, count);
    }
}
