using System.Buffers;
using System.Reflection;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using Sight.Common.Markdown;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

public sealed class BodyReaderBindTests
{
    // Reads each document as one part, in order, into one output. With shareReader the parts go through one reader pair that is
    // bound again for each part. Otherwise each part gets a new OoxmlReader and a new BodyReader over the same writer.
    private static string ReadParts(bool shareReader, params string[] bodies)
    {
        var sink = new ArrayBufferWriter<byte>();
        using var gate = new OutputGate(long.MaxValue, DocSightNotice.For(long.MaxValue));
        gate.Attach(sink);
        DocxLimits limits = DocxLimits.Default;
        using var buffer = new InlineBuffer(limits.ParagraphBufferBytes, limits.ParagraphBufferItems);
        using var cleaner = new TextCleaner();
        using var writer = new MarkdownBlockWriter(gate);
        var numbering = new ListNumbering(NumberingTable.Empty, StyleTable.Empty);
        OoxmlReader? sharedXml = null;
        BodyReader? sharedBody = null;
        try
        {
            foreach (string body in bodies)
            {
                using var part = new XmlPart("word/document.xml", new MemoryStream(Encoding.UTF8.GetBytes(DocumentXml(body))));
                OoxmlReader xml;
                BodyReader reader;
                if (shareReader)
                {
                    if (sharedXml is null)
                    {
                        sharedXml = new OoxmlReader(part);
                    }
                    else
                    {
                        sharedXml.Rebind(part);
                    }

                    xml = sharedXml;
                    reader = sharedBody ??= new BodyReader(StyleTable.Empty, numbering, writer, buffer, cleaner, limits);
                }
                else
                {
                    xml = new OoxmlReader(part);
                    reader = new BodyReader(StyleTable.Empty, numbering, writer, buffer, cleaner, limits);
                }

                reader.Bind(xml, RelationshipTable.Empty);
                while (!reader.Ended)
                {
                    reader.Step();
                }

                if (!shareReader)
                {
                    reader.Dispose();
                }
            }

            gate.Finish();
        }
        finally
        {
            sharedBody?.Dispose();
        }

        return Encoding.UTF8.GetString(sink.WrittenSpan);
    }

    [Fact]
    public void Bind_ToASecondPart_ReadsItLikeANewReaderWhenTheFirstPartLeftStateOpen()
    {
        // The first part ends inside a table of contents field with a held paragraph before it, an open content control and a link.
        string first =
            PT("first")
            + PWith("<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>", R("held"))
            + P(FldBegin + FldInstr("TOC \\o \"1-3\"") + FldSeparate + R("entry"))
            + "<w:sdt><w:sdtPr><w:showingPlcHdr/></w:sdtPr><w:sdtContent>" + P(R("placeholder"));
        string second = P(BookmarkLink("bm1", R("link text"))) + PT("second") + Field("PAGE", R("7"));

        string shared = ReadParts(shareReader: true, first, second);
        string separate = ReadParts(shareReader: false, first, second);

        Assert.Equal(separate, shared);
        Assert.Contains("[link text](#bm1)", shared, StringComparison.Ordinal);
        Assert.Contains("second", shared, StringComparison.Ordinal);
    }

    [Fact]
    public void Bind_TwiceOnOneReader_GivesTheOutputOfTwoReaders()
    {
        string first = PT("alpha") + P(R("beta ", "<w:b/>"), R("gamma"));
        string second = PT("delta") + Table2x1();

        Assert.Equal(ReadParts(shareReader: false, first, second), ReadParts(shareReader: true, first, second));
    }

    private static string Table2x1() => Table(Row("a"), Row("b"));

    // Every per-paragraph and per-run value is in ParagraphContext or RunContext, so that a story can save and restore it.
    // A new field of BodyReader must be classified here. If it holds state that belongs to one paragraph or one run,
    // it goes into the context struct instead.
    private static readonly Dictionary<string, string> s_classified = new(StringComparer.Ordinal)
    {
        // Document-wide: set at construction, or shared by every story.
        ["_styles"] = "document",
        ["_trackTabs"] = "document",
        ["_tabPending"] = "element (one w:tab)",
        ["_numbering"] = "document",
        ["_writer"] = "document",
        ["_buffer"] = "document",
        ["_cleaner"] = "document",
        ["_notes"] = "document (the note table, shared with the conversion)",
        ["_tables"] = "document",
        ["_serialCounter"] = "document",
        ["_markers"] = "document (slot for each story depth)",
        ["_destination"] = "document (scratch)",
        ["_linkTargets"] = "document (the bookmark names that links named and that were passed; shared by every part, never touched in a probe)",
        ["_maxLinkTargets"] = "document (the cap of the table)",
        ["_stories"] = "story (the saved state of each open story)",
        ["_storyTop"] = "story (the number of open stories)",
        ["_hiddenStories"] = "story (the number of open stories that are not shown)",
        ["_stashes"] = "document (the anchor text of each open story, created on first use)",
        ["_sawTextBox"] = "story (one bit for each story: the open drawing holds a text box)",
        ["_drawing"] = "story (the outermost drawing of the run; a drawing in a text box replaces it, and an outer drawing that holds a box writes nothing)",
        ["_drawingText"] = "document (scratch: the alt text and the ProgID of the open drawing)",

        // Part-level: reset by Bind.
        ["_reader"] = "part",
        ["_relationships"] = "part",
        ["_bodySeen"] = "part",
        ["_root"] = "part (the kind of part)",
        ["_probe"] = "part (the part is read without writing)",
        ["_probeContent"] = "part (the current note shows something)",
        ["_noteRole"] = "part (what the reader does with the open note)",
        ["_noteIndex"] = "part (the record of the note that is written)",
        ["_noteId"] = "part (the open note)",
        ["_noteStart"] = "part (the open note)",
        ["_noteOrdinal"] = "part (the note elements read so far)",
        ["_fingerprint"] = "part (the hash of what the probe of a header or footer found)",
        ["_commentParagraph"] = "part (the last paragraph id of the comment that the probe reads)",
        ["_comments"] = "document (the comment table, shared with the conversion)",
        ["_commentListOpen"] = "document (the comment list has its opening line; only the comments part writes it)",
        ["_lastTopComment"] = "document (the comment of the last top-level item of the comment list)",
        ["_hasTopComment"] = "document (the comment list has a top-level item)",
        ["_author"] = "document (scratch: the escaped author of a comment item)",
        ["FingerprintBasis"] = "document (constant)",
        ["FingerprintPrime"] = "document (constant)",
        ["_drawingParts"] = "document (the source of chart and diagram parts and their budget)",
        ["_diagramMarker"] = "document (the marker of every item of a diagram)",
        ["_chart"] = "document (the text of the chart that is read, rented at the first chart)",
        ["s_chartLimits"] = "document (the sizes of a chart table)",
        ["s_diagramLimits"] = "document (the sizes of a diagram list)",
        ["_imageNames"] = "part (the zip entry name of each image relationship of the part, found at its first image)",
        ["_imageNamesTable"] = "part (the relationship table that _imageNames belongs to)",
        ["<ImageBaseUrl>k__BackingField"] = "document (the prefix of the destination of an embedded image)",
        ["_math"] = "document (the converter, created at the first equation)",
        ["_mathText"] = "document (a scratch buffer for the entities of one text chunk)",
        ["_mathDepth"] = "part (the open equation)",
        ["_mathFallback"] = "part (the open equation)",
        ["_mathDisplay"] = "part (the open equation)",
        ["_mathBlockLevel"] = "part (the open equation)",
        ["<Stopped>k__BackingField"] = "document",
        ["<Ended>k__BackingField"] = "part",

        // Element-depth tables: one entry for each open element.
        ["_modes"] = "depth",
        ["_contentModes"] = "depth",
        ["_depthFlags"] = "depth",
        ["_fieldIndexes"] = "depth",
        ["_roles"] = "depth",
        ["_rowDepths"] = "depth",
        ["_controls"] = "depth",

        // Story-level: a story that starts inside a paragraph saves or isolates these.
        ["_fields"] = "story (isolated by a floor)",
        ["_rubyBaseDepth"] = "story (saved, zero inside)",
        ["_checkboxDepth"] = "story (inherited)",
        ["_placeholderDepth"] = "story (inherited)",
        ["_deletedRows"] = "story (inherited)",
        ["_fieldLinkOpen"] = "story (cleared when a story starts)",
        ["_pendingAnchors"] = "container",
        ["_heldParagraphs"] = "container",
        ["_heldDepth"] = "container",
        ["_heldHeadingLevel"] = "container (the held paragraph)",
        ["_heldNumId"] = "container (the held paragraph)",
        ["_heldLevel"] = "container (the held paragraph)",
        ["_heldStyle"] = "container (the held paragraph)",
        ["_mergesEarlierParagraphs"] = "container",
        ["_pendingCheckbox"] = "container",
        ["_controlTop"] = "container",
        ["_rowTop"] = "table",
        ["_cellPending"] = "table",
        ["_cellCovered"] = "table",
        ["_gridColumns"] = "table",
        ["_legacyChecked"] = "element (one w:checkBox)",
        ["_legacyDefault"] = "element (one w:checkBox)",
        ["_checkboxItem"] = "element (one w14:checkbox control)",
        ["_checkboxControl"] = "element (one w14:checkbox control)",
        ["_glyphCount"] = "element (one w14:checkbox control)",
        ["_glyphCode"] = "element (one w14:checkbox control)",

        // Paragraph and run state.
        ["_para"] = "paragraph",
        ["_run"] = "run",
    };

    private static readonly string[] s_levels = ["document", "part", "depth", "story", "container", "table", "element"];

    [Fact]
    public void Fields_OfBodyReader_AreAllClassifiedAsDocumentPartStoryOrContextState()
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        FieldInfo[] fields = [.. typeof(BodyReader).GetFields(all).Where(static f => !f.IsLiteral)];

        // A field that is not in the table fails the test, and so does a table entry without a field.
        string[] unclassified = [.. fields.Select(static f => f.Name).Except(s_classified.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        string[] missing = [.. s_classified.Keys.Except(fields.Select(static f => f.Name), StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        Assert.True(unclassified.Length == 0, "Classify these BodyReader fields (paragraph and run state belongs in a context struct): " + string.Join(", ", unclassified));
        Assert.True(missing.Length == 0, "These classified fields no longer exist: " + string.Join(", ", missing));

        // Only the two context fields may hold paragraph or run state. Every other entry names a level above them.
        foreach ((string name, string level) in s_classified)
        {
            if (name is "_para" or "_run")
            {
                continue;
            }

            Assert.True(s_levels.Any(l => level.StartsWith(l, StringComparison.Ordinal)), $"{name} is classified as '{level}', which is not a document, part, depth, story, container, table or element level.");
        }

        Assert.Equal(typeof(ParagraphContext), fields.Single(static f => string.Equals(f.Name, "_para", StringComparison.Ordinal)).FieldType);
        Assert.Equal(typeof(RunContext), fields.Single(static f => string.Equals(f.Name, "_run", StringComparison.Ordinal)).FieldType);
        Assert.DoesNotContain(fields, static f => f.IsStatic && !f.IsInitOnly);
    }
}
