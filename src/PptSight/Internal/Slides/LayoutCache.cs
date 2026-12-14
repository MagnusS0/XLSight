using System.Diagnostics.CodeAnalysis;
using System.Text;
using PptSight.Internal.Package;
using PptSight.Internal.Xml;
using Sight.Common.Office;

namespace PptSight.Internal.Slides;

/// <summary>
/// Gives the placeholder table of the layout of a slide. At most <see cref="PptxLimits.MaxLayoutCacheEntries"/> tables and
/// <see cref="PptxLimits.MaxMasterCacheEntries"/> master style tables stay in memory. When a cache is full it is cleared, and a part is read again
/// when a later slide needs it. A table is a function of the layout part, its master part and the presentation, so the output does not depend on
/// the size of a cache. Re-reads charge the inflate budget.
/// </summary>
/// <remarks>
/// The cache holds one reader for the part that it reads. It is not thread safe. A layout or a master that is missing or damaged only leaves its
/// placeholders without a type and without inherited bullets, so a slide keeps its heading and its text.
/// </remarks>
internal sealed class LayoutCache(PptxPackage package, InflateBudget budget)
{
    private readonly PptxLimits _limits = package.Limits;
    private readonly OoxmlReader _reader = new(package.Limits.MaxElementDepth);
    private readonly Dictionary<string, LayoutPlaceholders> _tables = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MasterStyles> _masters = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, LayoutPlaceholders> _notesMasters = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the relationship tables of the slide that is read. The scanner, the renderer and this cache share them, so each <c>.rels</c> part is read once for a slide.</summary>
    public RelationshipCache Relationships { get; } = new(package, budget);

    /// <summary>Gets the table of the layout of a slide. A layout that is missing or damaged gives an empty table.</summary>
    /// <param name="slidePart">The part name of the slide.</param>
    /// <returns>The table.</returns>
    /// <exception cref="PptSightException">The relationships, the layout or the master pass a limit.</exception>
    public LayoutPlaceholders Load(string slidePart)
    {
        if (!TryFindRelated(slidePart, RelationshipKind.SlideLayout, out string? layoutPath))
        {
            return LayoutPlaceholders.Empty;
        }

        if (_tables.TryGetValue(layoutPath, out LayoutPlaceholders? cached))
        {
            return cached;
        }

        LayoutPlaceholders table = ReadLayout(layoutPath);
        if (_tables.Count >= _limits.MaxLayoutCacheEntries)
        {
            _tables.Clear();
        }

        _tables[layoutPath] = table;
        return table;
    }

    private bool TryFindRelated(string part, RelationshipKind kind, [NotNullWhen(true)] out string? path)
    {
        RelationshipTable relationships = Relationships.Get(part);
        if (relationships.TryGetFirst(kind, internalOnly: true, out Relationship relationship))
        {
            path = PartPath.Resolve(part, Encoding.UTF8.GetString(relationship.Target));
            return path is not null;
        }

        path = null;
        return false;
    }

    private LayoutPlaceholders ReadLayout(string layoutPath)
    {
        int entryIndex = package.IndexOfEntry(layoutPath);
        if (entryIndex < 0)
        {
            return LayoutPlaceholders.Empty;
        }

        List<PlaceholderStyle> placeholders = [];
        try
        {
            using XmlPart part = package.OpenEntry(entryIndex, _limits.MaxSlidePartBytes, budget);
            _reader.Rebind(part);
            if (!IsRoot("sldLayout"u8))
            {
                return LayoutPlaceholders.Empty;
            }

            ReadPlaceholderStyles(placeholders);
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            // A damaged layout only leaves its placeholders without a type, so the slide keeps its heading and its other content.
            return LayoutPlaceholders.Empty;
        }

        return Resolve(placeholders, LoadMaster(layoutPath));
    }

    private LayoutPlaceholders Resolve(List<PlaceholderStyle> placeholders, MasterStyles master)
    {
        ListLevel[] defaults = package.Presentation.DefaultTextStyle;
        var entries = new LayoutPlaceholders.Entry[placeholders.Count];
        for (int i = 0; i < entries.Length; i++)
        {
            PlaceholderStyle placeholder = placeholders[i];
            entries[i] = new LayoutPlaceholders.Entry(
                placeholder.HasIndex,
                placeholder.Index,
                placeholder.Type,
                master.Resolve(placeholder.Own, PlaceholderClasses.Of(placeholder.Type), defaults));
        }

        return new LayoutPlaceholders(
            entries,
            master.Resolve(default, PlaceholderClass.Title, defaults),
            master.Resolve(default, PlaceholderClass.Body, defaults),
            master.Resolve(default, PlaceholderClass.Other, defaults));
    }

    private MasterStyles LoadMaster(string layoutPath)
    {
        if (!TryFindRelated(layoutPath, RelationshipKind.SlideMaster, out string? masterPath))
        {
            return MasterStyles.Empty;
        }

        if (_masters.TryGetValue(masterPath, out MasterStyles? cached))
        {
            return cached;
        }

        MasterStyles styles = ReadMaster(masterPath);
        if (_masters.Count >= _limits.MaxMasterCacheEntries)
        {
            _masters.Clear();
        }

        _masters[masterPath] = styles;
        return styles;
    }

    private MasterStyles ReadMaster(string masterPath)
    {
        int entryIndex = package.IndexOfEntry(masterPath);
        if (entryIndex < 0)
        {
            return MasterStyles.Empty;
        }

        try
        {
            using XmlPart part = package.OpenEntry(entryIndex, _limits.MaxSlidePartBytes, budget);
            _reader.Rebind(part);
            if (!IsRoot("sldMaster"u8))
            {
                return MasterStyles.Empty;
            }

            var styles = new MasterStyles();
            ReadMasterPlaceholders(styles);
            ReadTextStyles(styles);
            return styles;
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            return MasterStyles.Empty;
        }
    }

    /// <summary>
    /// Gets the table of the notes master of a notes page. The placeholders of the notes master give the bullets of the notes placeholders, and
    /// <c>p:notesStyle</c> gives the rest. The presentation defaults do not apply (PS-NOT-03). A notes master that is missing or damaged gives an empty table.
    /// </summary>
    /// <param name="notesPart">The part name of the notes page.</param>
    /// <returns>The table.</returns>
    /// <exception cref="PptSightException">The relationships or the notes master pass a limit.</exception>
    public LayoutPlaceholders LoadNotes(string notesPart)
    {
        if (!TryFindRelated(notesPart, RelationshipKind.NotesMaster, out string? masterPath))
        {
            return LayoutPlaceholders.Empty;
        }

        if (_notesMasters.TryGetValue(masterPath, out LayoutPlaceholders? cached))
        {
            return cached;
        }

        LayoutPlaceholders table = ReadNotesMaster(masterPath);
        if (_notesMasters.Count >= _limits.MaxMasterCacheEntries)
        {
            _notesMasters.Clear();
        }

        _notesMasters[masterPath] = table;
        return table;
    }

    private LayoutPlaceholders ReadNotesMaster(string masterPath)
    {
        int entryIndex = package.IndexOfEntry(masterPath);
        if (entryIndex < 0)
        {
            return LayoutPlaceholders.Empty;
        }

        List<PlaceholderStyle> placeholders = [];
        var notesStyle = new ListLevel[ListLevel.Count];
        try
        {
            using XmlPart part = package.OpenEntry(entryIndex, _limits.MaxSlidePartBytes, budget);
            _reader.Rebind(part);
            if (!IsRoot("notesMaster"u8))
            {
                return LayoutPlaceholders.Empty;
            }

            ReadPlaceholderStyles(placeholders);
            ReadNotesStyle(notesStyle);
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            return LayoutPlaceholders.Empty;
        }

        var entries = new LayoutPlaceholders.Entry[placeholders.Count];
        for (int i = 0; i < entries.Length; i++)
        {
            PlaceholderStyle placeholder = placeholders[i];
            entries[i] = new LayoutPlaceholders.Entry(placeholder.HasIndex, placeholder.Index, placeholder.Type, Merge(placeholder.Own, notesStyle));
        }

        ListLevel[] inherited = Merge(default, notesStyle);
        return new LayoutPlaceholders(entries, inherited, inherited, []);
    }

    // The levels of a placeholder: its own, then the notes style. An empty array says that no tier sets a bullet.
    private static ListLevel[] Merge(ReadOnlySpan<ListLevel> own, ReadOnlySpan<ListLevel> style)
    {
        var merged = new ListLevel[ListLevel.Count];
        bool any = false;
        for (int i = 0; i < merged.Length; i++)
        {
            merged[i] = i < own.Length && own[i].Kind != BulletKind.Inherit ? own[i] : style[i];
            any |= merged[i].Kind != BulletKind.Inherit;
        }

        return any ? merged : [];
    }

    private bool IsRoot(ReadOnlySpan<byte> name) =>
        _reader.Read() && _reader.Kind == OoxmlEventKind.Start && _reader.Depth == 0 && _reader.Namespace == NsClass.P && _reader.LocalName.SequenceEqual(name);

    // The placeholders of a layout or notes master, each with its own list style. The walker stops at the end of the shape tree.
    private void ReadPlaceholderStyles(List<PlaceholderStyle> placeholders)
    {
        var walker = new ShapeTreeWalker(_reader, ShapePolicy.KeepAll, ShapeNeeds.None, _limits.MaxGroupDepth);
        while (walker.Read() is var walkEvent && walkEvent != WalkEvent.End)
        {
            if (walkEvent != WalkEvent.ShapeStart)
            {
                continue;
            }

            ShapeHeader header = walker.Header;
            if (header.Kind == ShapeKind.Shape && header.IsPlaceholder && placeholders.Count < _limits.MaxLayoutPlaceholders)
            {
                var own = new ListLevel[ListLevel.Count];
                ListStyleReader.ReadShapeListStyle(walker, own);
                placeholders.Add(new PlaceholderStyle(header.HasIndex, header.Index, header.Type, own));
            }
            else
            {
                walker.SkipContent();
            }
        }
    }

    // p:notesStyle follows the shape tree in the root element.
    private void ReadNotesStyle(ListLevel[] levels)
    {
        while (_reader.Read())
        {
            if (_reader.Kind != OoxmlEventKind.Start)
            {
                continue;
            }

            if (_reader.Depth == 1 && _reader.Namespace == NsClass.P && _reader.LocalName.SequenceEqual("notesStyle"u8))
            {
                ListStyleReader.ReadListStyle(_reader, levels);
            }
            else
            {
                _reader.SkipChildren();
            }
        }
    }

    private readonly record struct PlaceholderStyle(bool HasIndex, uint Index, PlaceholderType Type, ListLevel[] Own);

    // The first title placeholder and the first body placeholder give their styles. The walker stops at the end of the shape tree.
    private void ReadMasterPlaceholders(MasterStyles styles)
    {
        bool sawTitle = false;
        bool sawBody = false;
        var walker = new ShapeTreeWalker(_reader, ShapePolicy.KeepAll, ShapeNeeds.None, _limits.MaxGroupDepth);
        while (walker.Read() is var walkEvent && walkEvent != WalkEvent.End)
        {
            if (walkEvent != WalkEvent.ShapeStart)
            {
                continue;
            }

            ShapeHeader header = walker.Header;
            PlaceholderClass placeholderClass = PlaceholderClasses.Of(header.Type);
            if (header.Kind == ShapeKind.Shape && header.IsPlaceholder && placeholderClass == PlaceholderClass.Title && !sawTitle)
            {
                sawTitle = true;
                ListStyleReader.ReadShapeListStyle(walker, styles.TitlePlaceholder);
            }
            else if (header.Kind == ShapeKind.Shape && header.IsPlaceholder && placeholderClass == PlaceholderClass.Body && !sawBody)
            {
                sawBody = true;
                ListStyleReader.ReadShapeListStyle(walker, styles.BodyPlaceholder);
            }
            else
            {
                walker.SkipContent();
            }
        }
    }

    // p:txStyles follows the shape tree in the root element.
    private void ReadTextStyles(MasterStyles styles)
    {
        while (_reader.Read())
        {
            if (_reader.Kind != OoxmlEventKind.Start)
            {
                continue;
            }

            if (_reader.Depth == 1 && _reader.Namespace == NsClass.P && _reader.LocalName.SequenceEqual("txStyles"u8))
            {
                ReadTextStyleList(styles);
            }
            else
            {
                _reader.SkipChildren();
            }
        }
    }

    private void ReadTextStyleList(MasterStyles styles)
    {
        while (_reader.Read())
        {
            if (_reader.Kind == OoxmlEventKind.End && _reader.Depth == 1)
            {
                return;
            }

            if (_reader.Kind != OoxmlEventKind.Start)
            {
                continue;
            }

            ReadOnlySpan<byte> name = _reader.LocalName;
            if (_reader.Namespace != NsClass.P)
            {
                _reader.SkipChildren();
            }
            else if (name.SequenceEqual("titleStyle"u8))
            {
                ListStyleReader.ReadListStyle(_reader, styles.TitleStyle);
            }
            else if (name.SequenceEqual("bodyStyle"u8))
            {
                ListStyleReader.ReadListStyle(_reader, styles.BodyStyle);
            }
            else if (name.SequenceEqual("otherStyle"u8))
            {
                ListStyleReader.ReadListStyle(_reader, styles.OtherStyle);
            }
            else
            {
                _reader.SkipChildren();
            }
        }
    }
}
