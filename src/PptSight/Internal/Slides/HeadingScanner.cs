using PptSight.Internal.Package;
using PptSight.Internal.Xml;

namespace PptSight.Internal.Slides;

/// <summary>
/// Finds the heading of a slide (<c>ScanHeading</c>): the hidden flag from the root element and the text of the first title
/// placeholder with a <c>type</c> of its own that has visible text, else of the first title whose type came from the layout. The scan walks the
/// shape tree in skim mode and stops inflating the slide part at a title with its own type, so the part after it is never read. A title that the
/// layout typed makes the scan go on to the end of the part.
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
/// <see cref="HeadingText"/>. The scanner is not thread safe. It holds one reader, for the slide. A <see cref="LayoutCache"/> that the caller shares holds the layout tables.
/// </para>
/// </remarks>
internal sealed class HeadingScanner : IDisposable
{
    private readonly PptxPackage _package;
    private readonly InflateBudget _budget;

    // Charged when the check of the limits opens a part again at an output cap. That open comes once, right before the conversion ends, and the part is within the size limit of a part.
    private readonly InflateBudget _reopenBudget = new(long.MaxValue);
    private readonly PptxLimits _limits;
    private readonly OoxmlReader _slideReader;
    private readonly TextCleaner _cleaner = new();
    private HeadingText _title;

    // The text of the first title whose type came from the layout, kept while the scan looks for a title with a type of its own. Its shape ordinal is -1 when there is none.
    private HeadingText _resolvedTitle;
    private int _resolvedOrdinal;
    private readonly PlaceholderTypeResolver _resolver;
    private string _slidePath = string.Empty;
    private bool _hidden;

    // True when the last scan ended without reading the shape tree, so the limits of the reader were not checked against the part.
    private bool _unverified;
    private readonly LayoutCache _layouts;
    private LayoutPlaceholders? _layout;
    private XmlPart? _retained;
    private long _retainedCharge;

    public HeadingScanner(PptxPackage package, InflateBudget budget, LayoutCache layouts)
    {
        _package = package;
        _budget = budget;
        _layouts = layouts;
        _limits = package.Limits;
        _slideReader = new OoxmlReader(_limits.MaxElementDepth);
        _title = new HeadingText(_limits.MaxHeadingBytes);
        _resolvedTitle = new HeadingText(_limits.MaxHeadingBytes);
        _resolver = ResolveType;
    }

    /// <summary>Gets the plain text of the title found by the last <see cref="Scan"/>, with an ellipsis when it was cut. It is valid until the next scan.</summary>
    public ReadOnlySpan<byte> Title => _title.Text;

    /// <summary>Gets the number of bytes that the last <see cref="Scan"/> inflated from the slide part. A scan that finds a title stops there.</summary>
    internal long InflatedBytes { get; private set; }

    /// <summary>Scans a slide, and can keep the part open for the render pass.</summary>
    /// <param name="slide">The slide from the slide list.</param>
    /// <param name="stopIfHidden">Whether the scan ends at the root element when the slide is hidden.</param>
    /// <param name="retain">
    /// Whether to keep the part. When the scan ends with the start of the part still in the lexer buffer, the part stays open and
    /// <see cref="TakeRetained"/> gives it to the caller, who reads it again from its start without inflating those bytes twice.
    /// </param>
    /// <returns>The hidden flag and the title.</returns>
    /// <exception cref="PptSightException">The slide part passes a limit.</exception>
    public HeadingScan Scan(in SlideEntry slide, bool stopIfHidden, bool retain = false)
    {
        _title.Clear();
        _resolvedTitle.Clear();
        _resolvedOrdinal = -1;
        InflatedBytes = 0;
        _hidden = false;
        _unverified = false;
        _retained?.Dispose();
        _retained = null;
        if (slide.EntryIndex < 0)
        {
            return new HeadingScan(IsHidden: false, HasTitle: false, TitleOrdinal: -1);
        }

        try
        {
            long before = _budget.Remaining;
            XmlPart part = _package.OpenEntry(slide.EntryIndex, _limits.MaxSlidePartBytes, _budget);
            long charge = before - _budget.Remaining;
            bool keep = false;
            try
            {
                part.RetainForRewind();
                HeadingScan result = ScanPart(slide, ref part, stopIfHidden);
                keep = retain && !(result.IsHidden && stopIfHidden) && part.CanRewind;
                if (keep)
                {
                    _retained = part;
                    _retainedCharge = charge;
                }

                return result;
            }
            finally
            {
                InflatedBytes = part.Source?.BytesRead ?? 0;
                if (!keep)
                {
                    part.Dispose();
                }
            }
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            // A damaged slide part keeps its number, the flag that its root element gave and a complete title that the layout typed. The render pass finds the same damage and reports it.
            return PickFallbackTitle();
        }
    }

    /// <summary>
    /// Gives the part that the last <see cref="Scan"/> kept, and the number of bytes that opening it charged to the inflate budget. The caller owns the part.
    /// </summary>
    /// <param name="charge">The charge of one open of the part. The caller charges it again when it reads the part again, as a new open would.</param>
    /// <returns>The part, or <see langword="null"/> when the scan kept none.</returns>
    public XmlPart? TakeRetained(out long charge)
    {
        XmlPart? part = _retained;
        _retained = null;
        charge = _retainedCharge;
        return part;
    }

    /// <summary>
    /// Checks the part of the last <see cref="Scan"/> against the limits of the reader when that scan did not read it: an element nesting, a
    /// namespace scope or a group nesting past its limit fails here, as it failed in the scan before the scan skipped slides without a placeholder.
    /// The render pass finds the same limits when it reads the whole part, so a caller needs this only when it ends the slide before that.
    /// </summary>
    /// <param name="slide">The slide of the last scan.</param>
    /// <exception cref="PptSightException">The part passes a limit (<see cref="PptSightErrorKind.LimitExceeded"/>).</exception>
    public void ThrowIfPartExceedsLimits(in SlideEntry slide)
    {
        if (!_unverified)
        {
            return;
        }

        _unverified = false;
        try
        {
            using XmlPart part = _package.OpenEntry(slide.EntryIndex, _limits.MaxSlidePartBytes, _reopenBudget);
            if (ReadRoot(part, stopIfHidden: false) is null)
            {
                WalkShapes(part);
            }
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            // Damage is not a limit, and the render pass reports it.
        }
    }

    private HeadingScan ScanPart(in SlideEntry slide, ref XmlPart part, bool stopIfHidden)
    {
        if (ReadRoot(part, stopIfHidden) is { } early)
        {
            return early;
        }

        // A title is a placeholder, and a placeholder is an element named ph. A slide without one is untitled, whatever else it holds. Damage in it
        // gives the same answer as the walk below (the catch in Scan), and the render pass reports it.
        if (!part.Lexer.ContainsElementName("ph"u8))
        {
            _unverified = true;
            return new HeadingScan(_hidden, HasTitle: false, TitleOrdinal: -1);
        }

        if (!part.TryRewind())
        {
            // The part is larger than the buffer of the lexer, and the name came late. The part opens again, and the open is charged: a slide of this kind is inflated three times.
            part.Dispose();
            part = _package.OpenEntry(slide.EntryIndex, _limits.MaxSlidePartBytes, _budget);
            part.RetainForRewind();
        }

        ReadRoot(part, stopIfHidden);
        return WalkShapes(part);
    }

    // Walks the shape tree of the part, whose root element the reader just read, to the first title with text or to the end of the part.
    private HeadingScan WalkShapes(XmlPart part)
    {
        _slidePath = part.PartPath.Replace('\\', '/');
        _layout = null;
        var walker = new ShapeTreeWalker(_slideReader, ShapePolicy.Markdown, ShapeNeeds.None, _limits.MaxGroupDepth, _resolver);
        while (true)
        {
            switch (walker.Read())
            {
                case WalkEvent.End:
                    SlidePartChecks.ThrowIfDamaged(_slideReader, part.PartPath);
                    return PickFallbackTitle();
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
                        if (!header.HasType)
                        {
                            // The type came from the layout. Keep the text of the first such title and look on for one with a type of its own.
                            if (_resolvedOrdinal < 0)
                            {
                                _resolvedOrdinal = header.Ordinal;
                                (_title, _resolvedTitle) = (_resolvedTitle, _title);
                            }

                            _title.Clear();
                            walker.SkipContent();
                            break;
                        }

                        // The scan stops inflating here. The render pass reads the whole part and reports its damage.
                        return new HeadingScan(_hidden, HasTitle: true, header.Ordinal);
                    }

                    break;
            }
        }
    }

    // No placeholder with a type of its own had text, so the first title that the layout typed stands, when the walk recorded a complete one.
    // The walk ends here at its end and at damage, so a damaged slide keeps such a title too. Else the slide has no title.
    private HeadingScan PickFallbackTitle()
    {
        if (_resolvedOrdinal >= 0)
        {
            (_title, _resolvedTitle) = (_resolvedTitle, _title);
            return new HeadingScan(_hidden, HasTitle: true, _resolvedOrdinal);
        }

        _title.Clear();
        _resolvedTitle.Clear();
        return new HeadingScan(_hidden, HasTitle: false, TitleOrdinal: -1);
    }

    // Reads the root element and sets the hidden flag. Returns the result of the scan when the root ends it, else null.
    private HeadingScan? ReadRoot(XmlPart part, bool stopIfHidden)
    {
        _slideReader.Rebind(part);
        if (!_slideReader.Read() || _slideReader.Kind != OoxmlEventKind.Start || !SlidePartChecks.IsRoot(_slideReader, "sld"u8))
        {
            throw new PptSightException(
                PptSightErrorKind.InvalidPackage,
                $"The slide part '{part.PartPath}' is not a PresentationML slide.");
        }

        bool hidden = _hidden = _slideReader.TryGetAttribute(NsClass.Unbound, "show"u8, out ReadOnlySpan<byte> show) && !OoxmlValues.IsOn(show);
        if (hidden && stopIfHidden)
        {
            return new HeadingScan(IsHidden: true, HasTitle: false, TitleOrdinal: -1);
        }

        if (_slideReader.HasDocumentTypeDeclaration)
        {
            throw SlidePartChecks.Damaged(part.PartPath);
        }

        return null;
    }

    public void Dispose()
    {
        _retained?.Dispose();
        _cleaner.Dispose();
    }

    // The layout of the slide is read at the first placeholder without a type.
    private PlaceholderType ResolveType(in ShapeHeader header) => (_layout ??= _layouts.Load(_slidePath)).ResolveTypeless(header);

    // Reads the text of the title shape that the walker just opened, to the end of the shape. The heading keeps the text up to its limit.
    // Returns true when the title has text and no equation.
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
                case OoxmlEventKind.Start when reader.Namespace == NsClass.A14 && reader.LocalName.SequenceEqual("m"u8):
                    // The heading holds plain text only. A title with an equation is no heading: its shape is written in place with the equation (PS-MTH-06).
                    _title.Clear();
                    walker.SkipContent();
                    return false;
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
                    // A full heading takes no more text, but the shape is read to its end: an equation after the cut still keeps the title out of the heading.
                    if (!_title.IsFull)
                    {
                        _title.Append(_cleaner.Clean(reader.Text, reader.IsCData));
                    }

                    break;
            }
        }

        return _title.HasText;
    }

    // A paragraph, a line break and a field each separate the text before them from the text after them.
    private static bool IsBreak(ReadOnlySpan<byte> name) => name.SequenceEqual("p"u8) || name.SequenceEqual("br"u8) || name.SequenceEqual("fld"u8);
}
