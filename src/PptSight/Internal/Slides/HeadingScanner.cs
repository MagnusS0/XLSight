using System.Text;
using PptSight.Internal.Package;
using PptSight.Internal.Xml;
using Sight.Common.Office;

namespace PptSight.Internal.Slides;

/// <summary>
/// Finds the heading of a slide (<c>ScanHeading</c>): the hidden flag from the root element and the text of the first title
/// placeholder that has visible text. The scan walks the shape tree in skim mode and stops inflating the slide part at that
/// title, so the part after the title is never read.
/// </summary>
/// <remarks>
/// <para>
/// A title is a placeholder of the type <c>title</c> or <c>ctrTitle</c>. A placeholder without a <c>type</c> takes the type of the layout
/// placeholder with the same index, so the scan reads the slide relationships and a table of the placeholders of the layout, with no geometry.
/// The tables of at most <see cref="PptxLimits.MaxLayoutCacheEntries"/> layouts stay in memory. When the cache is full it is
/// cleared, and a layout is read again when a later slide needs it. A table is a function of the layout part alone, so the headings do not
/// depend on the size of the cache. Re-reads charge the inflate budget.
/// </para>
/// <para>
/// The text is plain: a paragraph, a line break and a field each give a space, runs and field texts are joined, and the result follows
/// <see cref="HeadingText"/>. The scanner is not thread safe. It holds two readers, for the slide and for one layout at a time.
/// </para>
/// </remarks>
internal sealed class HeadingScanner : IDisposable
{
    private readonly PptxPackage _package;
    private readonly InflateBudget _budget;
    private readonly PptxLimits _limits;
    private readonly OoxmlReader _slideReader;
    private readonly OoxmlReader _layoutReader;
    private readonly TextCleaner _cleaner = new();
    private readonly HeadingText _title;
    private readonly PlaceholderTypeResolver _resolver;
    private string _slidePath = string.Empty;
    private LayoutPlaceholders? _layout;
    private readonly Dictionary<string, LayoutPlaceholders> _layouts = new(StringComparer.OrdinalIgnoreCase);

    public HeadingScanner(PptxPackage package, InflateBudget budget)
    {
        _package = package;
        _budget = budget;
        _limits = package.Limits;
        _slideReader = new OoxmlReader(_limits.MaxElementDepth);
        _layoutReader = new OoxmlReader(_limits.MaxElementDepth);
        _title = new HeadingText(_limits.MaxHeadingBytes);
        _resolver = ResolveType;
    }

    /// <summary>Gets the plain text of the title found by the last <see cref="Scan"/>, with an ellipsis when it was cut. It is valid until the next scan.</summary>
    public ReadOnlySpan<byte> Title => _title.Text;

    /// <summary>Scans a slide.</summary>
    /// <param name="slide">The slide from the slide list. A slide whose part is missing (a dangling relationship) has no title and is not hidden.</param>
    /// <param name="stopIfHidden">Whether the scan ends at the root element when the slide is hidden, because the caller skips hidden slides.</param>
    /// <returns>The hidden flag and the title.</returns>
    /// <exception cref="PptSightException">The slide part is damaged or passes a limit.</exception>
    public HeadingScan Scan(in SlideEntry slide, bool stopIfHidden)
    {
        _title.Clear();
        if (slide.EntryIndex < 0)
        {
            return new HeadingScan(IsHidden: false, HasTitle: false, TitleOrdinal: -1);
        }

        using XmlPart part = _package.OpenEntry(slide.EntryIndex, _limits.MaxSlidePartBytes, _budget);
        _slideReader.Rebind(part);
        if (!_slideReader.Read() || _slideReader.Kind != OoxmlEventKind.Start || !IsRoot(_slideReader, "sld"u8))
        {
            throw new PptSightException(
                PptSightErrorKind.InvalidPackage,
                $"The slide part '{part.PartPath}' is not a PresentationML slide.");
        }

        bool hidden = _slideReader.TryGetAttribute(NsClass.Unbound, "show"u8, out ReadOnlySpan<byte> show) && !OoxmlValues.IsOn(show);
        if (hidden && stopIfHidden)
        {
            return new HeadingScan(IsHidden: true, HasTitle: false, TitleOrdinal: -1);
        }

        if (_slideReader.HasDocumentTypeDeclaration)
        {
            throw Damaged(part.PartPath);
        }

        _slidePath = part.PartPath.Replace('\\', '/');
        _layout = null;
        var walker = new ShapeTreeWalker(_slideReader, ShapePolicy.Markdown, ShapeNeeds.None, _limits.MaxGroupDepth, _resolver);
        while (true)
        {
            switch (walker.Read())
            {
                case WalkEvent.End:
                    ThrowIfDamaged(_slideReader, part.PartPath);
                    return new HeadingScan(hidden, HasTitle: false, TitleOrdinal: -1);
                case WalkEvent.ShapeStart:
                    ShapeHeader header = walker.Header;
                    if (header.Kind != ShapeKind.Shape || !header.IsPlaceholder)
                    {
                        walker.SkipContent();
                        break;
                    }

                    if (header.Type is not (PlaceholderType.Title or PlaceholderType.CtrTitle))
                    {
                        walker.SkipContent();
                    }
                    else if (ReadTitle(walker))
                    {
                        // The rest of the part is read, so that a damaged slide fails whatever the position of its title.
                        DrainTree(walker);
                        ThrowIfDamaged(_slideReader, part.PartPath);
                        return new HeadingScan(hidden, HasTitle: true, header.Ordinal);
                    }

                    break;
            }
        }
    }

    public void Dispose() => _cleaner.Dispose();

    // The lexer does not throw at the end of a cut part or at a DOCTYPE declaration, which Office Open XML does not allow. A part that
    // ends with elements still open is cut too. The check reads the part to its end first, so the answer depends on the file only.
    private static void ThrowIfDamaged(OoxmlReader reader, string partPath)
    {
        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.Start)
            {
                reader.SkipChildren();
            }
        }

        if (reader.IsTruncated || reader.UnclosedAtEndCount > 0 || reader.HasDocumentTypeDeclaration)
        {
            throw Damaged(partPath);
        }
    }

    private static PptSightException Damaged(string partPath) =>
        new(PptSightErrorKind.InvalidPackage, $"The slide part '{partPath}' is damaged: it ends inside markup or has a DOCTYPE declaration.");

    // Reads the rest of the shape tree without looking at its content.
    private static void DrainTree(ShapeTreeWalker walker)
    {
        walker.SkipContent();
        while (walker.Read() != WalkEvent.End)
        {
            walker.SkipContent();
        }
    }

    // The layout of the slide is read at the first placeholder without a type.
    private PlaceholderType ResolveType(in ShapeHeader header) => (_layout ??= LoadLayout(_slidePath)).ResolveTypeless(header);

    private static bool IsRoot(OoxmlReader reader, ReadOnlySpan<byte> name) =>
        reader.Depth == 0 && reader.Namespace == NsClass.P && reader.LocalName.SequenceEqual(name);

    // Reads the text of the title shape that the walker just opened, up to the end of the shape or the limit of the heading.
    // Returns true when the title has text. The walker is not driven to the end of the shape in that case, so the part is abandoned.
    private bool ReadTitle(ShapeTreeWalker walker)
    {
        _title.Clear();
        _cleaner.Reset();
        OoxmlReader reader = walker.Reader;
        bool inText = false;
        while (walker.Read() == WalkEvent.Content)
        {
            switch (reader.Kind)
            {
                case OoxmlEventKind.Start when reader.Namespace == NsClass.A:
                    if (reader.LocalName.SequenceEqual("t"u8))
                    {
                        inText = true;
                        _cleaner.Reset();
                    }
                    else if (IsBreak(reader.LocalName))
                    {
                        _title.AddSeparator();
                    }

                    break;
                case OoxmlEventKind.End when reader.Namespace == NsClass.A:
                    if (reader.LocalName.SequenceEqual("t"u8))
                    {
                        inText = false;
                    }
                    else if (reader.LocalName.SequenceEqual("fld"u8))
                    {
                        _title.AddSeparator();
                    }

                    break;
                case OoxmlEventKind.Text when inText:
                    _title.Append(_cleaner.Clean(reader.Text, reader.IsCData));
                    if (_title.IsFull)
                    {
                        return true;
                    }

                    break;
            }
        }

        return _title.HasText;
    }

    // A paragraph, a line break and a field each separate the text before them from the text after them.
    private static bool IsBreak(ReadOnlySpan<byte> name) => name.SequenceEqual("p"u8) || name.SequenceEqual("br"u8) || name.SequenceEqual("fld"u8);

    // The type of a placeholder that has none comes from the layout of the slide. A layout that is missing or damaged gives an empty table.
    private LayoutPlaceholders LoadLayout(string slidePart)
    {
        RelationshipTable relationships = _package.ReadRelationships(slidePart, _budget);
        if (!relationships.TryGetFirst(RelationshipKind.SlideLayout, internalOnly: true, out Relationship relationship)
            || PartPath.Resolve(slidePart, Encoding.UTF8.GetString(relationship.Target)) is not { } layoutPath)
        {
            return LayoutPlaceholders.Empty;
        }

        if (_layouts.TryGetValue(layoutPath, out LayoutPlaceholders? cached))
        {
            return cached;
        }

        LayoutPlaceholders table = ReadLayout(layoutPath);
        if (_layouts.Count >= _limits.MaxLayoutCacheEntries)
        {
            _layouts.Clear();
        }

        _layouts[layoutPath] = table;
        return table;
    }

    private LayoutPlaceholders ReadLayout(string layoutPath)
    {
        int entryIndex = _package.IndexOfEntry(layoutPath);
        if (entryIndex < 0)
        {
            return LayoutPlaceholders.Empty;
        }

        try
        {
            using XmlPart part = _package.OpenEntry(entryIndex, _limits.MaxSlidePartBytes, _budget);
            _layoutReader.Rebind(part);
            if (!_layoutReader.Read() || _layoutReader.Kind != OoxmlEventKind.Start || !IsRoot(_layoutReader, "sldLayout"u8))
            {
                return LayoutPlaceholders.Empty;
            }

            var entries = new List<LayoutPlaceholders.Entry>();
            var walker = new ShapeTreeWalker(_layoutReader, ShapePolicy.KeepAll, ShapeNeeds.None, _limits.MaxGroupDepth);
            while (walker.Read() is var walkEvent && walkEvent != WalkEvent.End)
            {
                if (walkEvent != WalkEvent.ShapeStart)
                {
                    continue;
                }

                ShapeHeader header = walker.Header;
                if (header.Kind == ShapeKind.Shape && header.IsPlaceholder && entries.Count < _limits.MaxLayoutPlaceholders)
                {
                    entries.Add(new LayoutPlaceholders.Entry(header.HasIndex, header.Index, header.Type));
                }

                walker.SkipContent();
            }

            return entries.Count == 0 ? LayoutPlaceholders.Empty : new LayoutPlaceholders([.. entries]);
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            // A damaged layout only leaves its placeholders without a type, so the slide keeps its heading and its other content.
            return LayoutPlaceholders.Empty;
        }
    }
}
