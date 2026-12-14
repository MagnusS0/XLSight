using System.Buffers.Binary;
using System.IO.Compression;
using System.Globalization;
using System.Text;

namespace PptSight.Tests.TestSupport;

/// <summary>Builds small presentations in memory from XML strings: a slide list, slides, layouts, sections and raw parts.</summary>
internal sealed class DeckBuilder
{
    private const int FirstSlideId = 256;

    private readonly List<SlideSpec> _slides = [];
    private readonly Dictionary<int, string> _layouts = [];
    private readonly Dictionary<int, int> _layoutMasters = [];
    private readonly Dictionary<int, string> _masters = [];
    private string _defaultTextStyle = "<a:lvl1pPr/>";
    private string? _notesMaster;
    private readonly List<(string Name, int[] Slides)> _sections = [];
    private readonly Dictionary<string, byte[]> _extraParts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _removedParts = new(StringComparer.Ordinal);
    private int? _firstSlideNumber;
    private bool _reversePartNames;
    private string _mainContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private string _presentationRoot = "p:presentation";

    public DeckBuilder()
    {
        // Layout 1 has a title and a body placeholder, as the layouts of PowerPoint do.
        _layouts[1] = Pml.Part("sldLayout", Pml.Title("Click to edit Master title style") + Pml.Body("Click to edit text"));
        _layoutMasters[1] = 1;
    }

    /// <summary>Adds a slide. <paramref name="shapes"/> is the XML inside the shape tree.</summary>
    public DeckBuilder Slide(string shapes, bool hidden = false, int layout = 1)
    {
        _slides.Add(new SlideSpec(Pml.Slide(shapes, hidden), layout, Dangling: false, Notes: null));
        return this;
    }

    /// <summary>Gives the slide that was added last a notes page. <paramref name="shapes"/> is the XML inside the shape tree of the page.</summary>
    public DeckBuilder Notes(string shapes)
    {
        _slides[^1] = _slides[^1] with { Notes = Pml.Part("notes", shapes) };
        return this;
    }

    /// <summary>Gives the slide that was added last a notes page from its whole XML, for a damaged page.</summary>
    public DeckBuilder NotesPart(string xml)
    {
        _slides[^1] = _slides[^1] with { Notes = xml };
        return this;
    }

    /// <summary>Adds the notes master that every notes page names. <paramref name="notesStyle"/> is the XML inside <c>p:notesStyle</c>.</summary>
    public DeckBuilder NotesMaster(string shapes, string? notesStyle = null)
    {
        _notesMaster = Pml.Part("notesMaster", shapes).Replace("</p:cSld>", "</p:cSld>" + (notesStyle is null ? string.Empty : $"<p:notesStyle>{notesStyle}</p:notesStyle>"), StringComparison.Ordinal);
        return this;
    }

    /// <summary>Adds a slide to the slide list whose relationship names a part that the package does not hold.</summary>
    public DeckBuilder DanglingSlide()
    {
        _slides.Add(new SlideSpec(string.Empty, 1, Dangling: true, Notes: null));
        return this;
    }

    public DeckBuilder Layout(int number, string shapes, int master = 1)
    {
        _layouts[number] = Pml.Part("sldLayout", shapes);
        _layoutMasters[number] = master;
        return this;
    }

    /// <summary>Adds a slide master. Every layout names master 1 unless it says otherwise. A deck without a master has layouts without a relationship to one.</summary>
    /// <param name="number">The number of the master.</param>
    /// <param name="shapes">The XML inside the shape tree of the master.</param>
    /// <param name="textStyles">The XML inside <c>p:txStyles</c>, or <see langword="null"/> for a master without it.</param>
    public DeckBuilder Master(int number, string shapes, string? textStyles = null)
    {
        _masters[number] = Pml.Master(shapes, textStyles);
        return this;
    }

    /// <summary>Sets the XML inside <c>p:defaultTextStyle</c> of the presentation.</summary>
    public DeckBuilder DefaultTextStyle(string levels)
    {
        _defaultTextStyle = levels;
        return this;
    }

    /// <summary>Adds a section that lists the slides at these 1-based positions of the slide list.</summary>
    public DeckBuilder Section(string name, params int[] slidePositions)
    {
        _sections.Add((name, slidePositions));
        return this;
    }

    public DeckBuilder FirstSlideNumber(int number)
    {
        _firstSlideNumber = number;
        return this;
    }

    /// <summary>Names the slide parts in the reverse order of the slide list, so that the file names do not give the order.</summary>
    public DeckBuilder ReversePartNames()
    {
        _reversePartNames = true;
        return this;
    }

    public DeckBuilder MainContentType(string contentType)
    {
        _mainContentType = contentType;
        return this;
    }

    public DeckBuilder Part(string name, string content)
    {
        _extraParts[name] = Encoding.UTF8.GetBytes(content);
        return this;
    }

    public DeckBuilder Part(string name, byte[] content)
    {
        _extraParts[name] = content;
        return this;
    }

    public DeckBuilder Remove(string name)
    {
        _removedParts.Add(name);
        return this;
    }

    public DeckBuilder PresentationRoot(string qualifiedName)
    {
        _presentationRoot = qualifiedName;
        return this;
    }

    public byte[] ToBytes()
    {
        var parts = new List<(string Name, byte[] Content)>
        {
            ("[Content_Types].xml", Encoding.UTF8.GetBytes(ContentTypes())),
            ("_rels/.rels", Encoding.UTF8.GetBytes(Pml.Relationships(("rId1", "officeDocument", "ppt/presentation.xml")))),
            ("ppt/presentation.xml", Encoding.UTF8.GetBytes(PresentationXml())),
            ("ppt/_rels/presentation.xml.rels", Encoding.UTF8.GetBytes(PresentationRelationships())),
        };
        foreach (KeyValuePair<int, string> layout in _layouts)
        {
            parts.Add(($"ppt/slideLayouts/slideLayout{layout.Key.ToString(CultureInfo.InvariantCulture)}.xml", Encoding.UTF8.GetBytes(layout.Value)));
        }

        foreach (KeyValuePair<int, string> master in _masters)
        {
            parts.Add(($"ppt/slideMasters/slideMaster{master.Key.ToString(CultureInfo.InvariantCulture)}.xml", Encoding.UTF8.GetBytes(master.Value)));
        }

        if (_masters.Count > 0)
        {
            foreach (KeyValuePair<int, int> layout in _layoutMasters.Where(pair => _layouts.ContainsKey(pair.Key)))
            {
                string target = $"../slideMasters/slideMaster{layout.Value.ToString(CultureInfo.InvariantCulture)}.xml";
                parts.Add((
                    $"ppt/slideLayouts/_rels/slideLayout{layout.Key.ToString(CultureInfo.InvariantCulture)}.xml.rels",
                    Encoding.UTF8.GetBytes(Pml.Relationships(("rId1", "slideMaster", target)))));
            }
        }

        for (int i = 0; i < _slides.Count; i++)
        {
            SlideSpec slide = _slides[i];
            if (slide.Dangling)
            {
                continue;
            }

            string number = PartNumber(i);
            parts.Add(($"ppt/slides/slide{number}.xml", Encoding.UTF8.GetBytes(slide.Xml)));
            var slideRelationships = new List<(string Id, string Type, string Target)>
            {
                ("rId1", "slideLayout", $"../slideLayouts/slideLayout{slide.Layout.ToString(CultureInfo.InvariantCulture)}.xml"),
            };
            if (slide.Notes is not null)
            {
                slideRelationships.Add(("rId90", "notesSlide", $"../notesSlides/notesSlide{number}.xml"));
                parts.Add(($"ppt/notesSlides/notesSlide{number}.xml", Encoding.UTF8.GetBytes(slide.Notes)));
                if (_notesMaster is not null)
                {
                    parts.Add((
                        $"ppt/notesSlides/_rels/notesSlide{number}.xml.rels",
                        Encoding.UTF8.GetBytes(Pml.Relationships(("rId1", "notesMaster", "../notesMasters/notesMaster1.xml")))));
                }
            }

            parts.Add(($"ppt/slides/_rels/slide{number}.xml.rels", Encoding.UTF8.GetBytes(Pml.Relationships([.. slideRelationships]))));
        }

        if (_notesMaster is not null)
        {
            parts.Add(("ppt/notesMasters/notesMaster1.xml", Encoding.UTF8.GetBytes(_notesMaster)));
        }

        foreach ((string name, byte[] content) in _extraParts)
        {
            parts.RemoveAll(part => string.Equals(part.Name, name, StringComparison.Ordinal));
            parts.Add((name, content));
        }

        parts.RemoveAll(part => _removedParts.Contains(part.Name));
        return Zip(parts);
    }

    public MemoryStream ToStream() => new(ToBytes());

    /// <summary>Returns the bytes of a Compound File Binary file with an encrypted package stream, as Office writes a password-protected file.</summary>
    public static byte[] EncryptedFile()
    {
        const int SectorSize = 512;
        byte[] bytes = new byte[SectorSize * 3];
        byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        signature.CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x18), 0x003E);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x1A), 3);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x1C), 0xFFFE);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x1E), 9);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x20), 6);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x2C), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x30), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x38), 4096);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x3C), 0xFFFFFFFE);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x44), 0xFFFFFFFE);
        for (int i = 0; i < 109; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x4C + (4 * i)), i < 1 ? 0u : 0xFFFFFFFF);
        }

        // The FAT sector: sector 0 is the FAT, sector 1 is the directory.
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(SectorSize), 0xFFFFFFFD);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(SectorSize + 4), 0xFFFFFFFE);
        for (int i = 2; i < SectorSize / 4; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(SectorSize + (4 * i)), 0xFFFFFFFF);
        }

        WriteDirectoryEntry(bytes.AsSpan(SectorSize * 2), "Root Entry", 5);
        WriteDirectoryEntry(bytes.AsSpan((SectorSize * 2) + 128), "EncryptedPackage", 2);
        return bytes;
    }

    private static void WriteDirectoryEntry(Span<byte> entry, string name, byte objectType)
    {
        int length = Encoding.Unicode.GetBytes(name, entry);
        BinaryPrimitives.WriteUInt16LittleEndian(entry[64..], (ushort)(length + 2));
        entry[66] = objectType;
    }

    public static byte[] Zip(IEnumerable<(string Name, byte[] Content)> parts)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] content) in parts)
            {
                ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                using Stream entryStream = entry.Open();
                entryStream.Write(content);
            }
        }

        return stream.ToArray();
    }

    private string PartNumber(int index) =>
        (_reversePartNames ? _slides.Count - index : index + 1).ToString(CultureInfo.InvariantCulture);

    private string ContentTypes() =>
        $"""<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="application/xml"/><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Override PartName="/ppt/presentation.xml" ContentType="{_mainContentType}"/></Types>""";

    private string PresentationRelationships()
    {
        var relationships = new List<(string Id, string Type, string Target)>();
        for (int i = 0; i < _slides.Count; i++)
        {
            string target = _slides[i].Dangling ? "slides/missing.xml" : $"slides/slide{PartNumber(i)}.xml";
            relationships.Add(($"rId{(i + 10).ToString(CultureInfo.InvariantCulture)}", "slide", target));
        }

        return Pml.Relationships([.. relationships]);
    }

    private string PresentationXml()
    {
        var xml = new StringBuilder();
        string root = _presentationRoot;
        xml.Append(CultureInfo.InvariantCulture, $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><{root} xmlns:a="{Pml.DrawingNamespace}" xmlns:r="{Pml.RelationshipNamespace}" xmlns:p="{Pml.PresentationNamespace}" xmlns:p14="{Pml.P14Namespace}" """);
        if (_firstSlideNumber is { } first)
        {
            xml.Append(CultureInfo.InvariantCulture, $"firstSlideNum=\"{first}\" ");
        }

        xml.Append('>');
        if (_slides.Count > 0)
        {
            xml.Append("<p:sldIdLst>");
            for (int i = 0; i < _slides.Count; i++)
            {
                xml.Append(CultureInfo.InvariantCulture, $"<p:sldId id=\"{FirstSlideId + i}\" r:id=\"rId{i + 10}\"/>");
            }

            xml.Append("</p:sldIdLst>");
        }

        xml.Append("""<p:sldSz cx="9144000" cy="6858000"/><p:notesSz cx="6858000" cy="9144000"/><p:defaultTextStyle>""");
        xml.Append(_defaultTextStyle);
        xml.Append("</p:defaultTextStyle>");
        if (_sections.Count > 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<p:extLst><p:ext uri="{Pml.SectionExtensionUri}"><p14:sectionLst>""");
            foreach ((string name, int[] positions) in _sections)
            {
                string attribute = Pml.Xml(name).Replace("\"", "&quot;", StringComparison.Ordinal);
                xml.Append(CultureInfo.InvariantCulture, $"<p14:section name=\"{attribute}\" id=\"{{00000000-0000-0000-0000-000000000001}}\"><p14:sldIdLst>");
                foreach (int position in positions)
                {
                    xml.Append(CultureInfo.InvariantCulture, $"<p14:sldId id=\"{FirstSlideId + position - 1}\"/>");
                }

                xml.Append("</p14:sldIdLst></p14:section>");
            }

            xml.Append("</p14:sectionLst></p:ext></p:extLst>");
        }

        xml.Append(CultureInfo.InvariantCulture, $"</{root}>");
        return xml.ToString();
    }

    private sealed record SlideSpec(string Xml, int Layout, bool Dangling, string? Notes);
}
