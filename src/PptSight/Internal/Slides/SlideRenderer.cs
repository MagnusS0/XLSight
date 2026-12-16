using System.Buffers.Text;
using System.Globalization;
using System.Text;
using System.Text.Unicode;
using PptSight.Internal.Package;
using PptSight.Internal.Xml;
using Sight.Common.Images;
using Sight.Common.Markdown;
using Sight.Common.Office;
using Sight.Common.Text;

namespace PptSight.Internal.Slides;

/// <summary>
/// The render pass over one slide: it walks the shape tree in z-order, which is the order of the document, and gives the text of the shapes that
/// the filter policy keeps to a content sink. It reads the whole slide part, so it owns the detection of damage in the part.
/// </summary>
/// <remarks>
/// <para>
/// The sink is a type argument, so the events are direct calls and a second output can use the same reader. A group has no text of its
/// own: its children are read in place. The text of a shape is read from its <c>p:txBody</c>: paragraphs, runs, line breaks and fields. A run has
/// its direct properties only (bold, italic, strike, baseline). A field writes its cached text, except the slide number, which the
/// renderer computes from the position of the slide and <c>firstSlideNum</c> (PS-TXT-05).
/// </para>
/// <para>
/// A paragraph is a list item when its bullet says so (PS-LST-01). The bullet comes from the first tier of the cascade that sets it, for the level of
/// the paragraph: <c>a:pPr</c>, the <c>a:lstStyle</c> of the shape, then the table of the layout, which has the layout placeholder, the master placeholder,
/// the text style of the master and the defaults of the presentation already resolved (PS-LST-02). The layout is read when a paragraph needs it. The numbers
/// of automatic numbering are counted for each text body (PS-LST-03). Notes can use the same code with their own table of inherited levels.
/// </para>
/// <para>
/// A picture, a picture fill and a media file name a part of the package. The renderer writes the destination of that part and never opens it
/// (PS-IMG-01 to PS-IMG-06). Every other shape that has alt text writes it as a paragraph before its content (PS-EXC-14). A table streams its rows
/// and cells to the sink, which gives the paragraphs of a cell to the table writer (PS-TBL-01 to PS-TBL-04).
/// </para>
/// <para>
/// <see cref="RenderNotes"/> reads the notes page of a slide with the same code: the shapes come in z-order, the filter policy also drops the header and slide-image placeholders, and the list cascade has the notes
/// master in place of the layout (PS-NOT-02, PS-NOT-03). After the damage of a part, <see cref="CloseOpenConstructs"/> closes the paragraph, table and shape that the part ended in.
/// </para>
/// <para>The renderer holds one reader and is not thread safe.</para>
/// </remarks>
/// <typeparam name="TSink">The sink type.</typeparam>
internal sealed partial class SlideRenderer<TSink> : IDisposable
    where TSink : struct, IContentSink
{
    private readonly PptxPackage _package;
    private readonly PptxLimits _limits;
    private readonly InflateBudget _budget;
    private readonly LayoutCache _layouts;
    private readonly OoxmlReader _reader;
    private readonly TextCleaner _cleaner = new();
    private readonly PlaceholderTypeResolver _resolver;

    // The destination of the link that the next text belongs to, and of the link that is open in the sink.
    private readonly byte[] _pending = new byte[InlineBuffer.MaxDestinationBytes];
    private readonly byte[] _open = new byte[InlineBuffer.MaxDestinationBytes];
    private int _pendingLength;
    private LinkKind _pendingKind;
    private bool _hasPending;
    private int _openLength;
    private LinkKind _openKind;
    private bool _linkOpen;

    // The click link of the shape that is read, resolved when the shape starts, and whether a run link of the shape has the same kind and destination.
    private readonly byte[] _click = new byte[InlineBuffer.MaxDestinationBytes];
    private int _clickLength;
    private LinkKind _clickKind;
    private bool _clickWrittenInRun;

    // The destination of the picture or media file that the shape names: the base URL and the part name, or an external target.
    private readonly byte[] _destination = new byte[InlineBuffer.MaxDestinationBytes];
    private readonly byte[]? _imageBaseUrl;
    private readonly ShapeDescription _description;

    // The shape whose content is read. The alt text of the shape waits until its first content shows whether a picture replaces it.
    private ShapeKind _kind;
    private bool _altPending;
    private bool _imageDone;

    // The table that is read. A table has no tables inside it.
    private bool _inTable;
    private bool _firstRowIsHeader;
    private int _gridColumns;
    private int _rows;
    private int _cells;

    private string _slidePath = string.Empty;
    private int _slideNumber;
    private bool _isNotes;
    private ShapePolicy _policy = ShapePolicy.Markdown;
    private bool _inShape;
    private bool _rowOpen;
    private bool _cellOpen;
    private LayoutPlaceholders? _layout;
    private RelationshipTable? _relationships;

    private bool _inParagraph;
    private bool _inRunProperties;
    private bool _inText;
    private bool _inSlideNumberField;
    private RunFlags _flags;

    // The list cascade. The shape holds the lstStyle of the shape that is read and its header, the paragraph holds its own bullet and level.
    private readonly ListLevel[] _shapeStyle = new ListLevel[ListLevel.Count];
    private readonly ListCounters _counters = new();
    private ShapeHeader _shape;
    private int _listId;
    private bool _paragraphStarted;
    private int _level;
    private ListLevel _own;
    private ParagraphList _list;
    private bool _paragraphHasText;

    /// <param name="package">The open package.</param>
    /// <param name="budget">The inflate budget of the conversion.</param>
    /// <param name="layouts">The layout cache of the conversion.</param>
    /// <param name="imageBaseUrl">The text that goes before the part name of a picture or media file, as UTF-8, or <see langword="null"/>.</param>
    public SlideRenderer(PptxPackage package, InflateBudget budget, LayoutCache layouts, byte[]? imageBaseUrl = null)
    {
        _package = package;
        _limits = package.Limits;
        _budget = budget;
        _layouts = layouts;
        _imageBaseUrl = imageBaseUrl;
        _partRemaining = _limits.MaxDrawingPartInflateBytes;
        _reader = new OoxmlReader(_limits.MaxElementDepth);
        _resolver = ResolveType;
        _description = new ShapeDescription(_cleaner, _limits.MaxAltTextBytes);
    }

    /// <summary>Reads a slide and gives its content to the sink.</summary>
    /// <param name="slide">The slide from the slide list. A slide whose part is missing has no content.</param>
    /// <param name="number">The deck number of the slide.</param>
    /// <param name="sink">The sink. The renderer stops early when the sink reports <see cref="IContentSink.Stopped"/>.</param>
    /// <param name="cancellationToken">A token that cancels the pass before the next shape.</param>
    /// <exception cref="PptSightException">The slide part is damaged (<see cref="PptSightErrorKind.InvalidPackage"/>) or passes a limit.</exception>
    public void Render(in SlideEntry slide, int number, ref TSink sink, CancellationToken cancellationToken) =>
        Render(slide, number, ref sink, retained: null, retainedCharge: 0, cancellationToken);

    /// <summary>Reads a slide and gives its content to the sink, from a part that the heading scan kept open.</summary>
    /// <param name="slide">The slide from the slide list.</param>
    /// <param name="number">The deck number of the slide.</param>
    /// <param name="sink">The sink.</param>
    /// <param name="retained">
    /// The part that <see cref="HeadingScanner.TakeRetained"/> gave, or <see langword="null"/> to open the part. The renderer rewinds it, reads it and
    /// disposes it, also when it throws.
    /// </param>
    /// <param name="retainedCharge">The charge of one open of the part. The renderer charges it again, as the open that the part replaces would.</param>
    /// <param name="cancellationToken">A token that cancels the pass before the next shape.</param>
    /// <exception cref="PptSightException">The slide part is damaged (<see cref="PptSightErrorKind.InvalidPackage"/>) or passes a limit.</exception>
    public void Render(in SlideEntry slide, int number, ref TSink sink, XmlPart? retained, long retainedCharge, CancellationToken cancellationToken)
    {
        if (slide.EntryIndex >= 0)
        {
            RenderPart(slide.EntryIndex, "sld"u8, isNotes: false, number, ref sink, retained, retainedCharge, cancellationToken);
            return;
        }

        retained?.Dispose();
    }

    /// <summary>
    /// Reads the notes page of a slide and gives its content to the sink. The slide names the page by a relationship of the type <c>notesSlide</c>. A slide
    /// without one, a relationship that names no part of the package, and a slide whose part is missing have no notes.
    /// </summary>
    /// <param name="slide">The slide from the slide list.</param>
    /// <param name="number">The deck number of the slide.</param>
    /// <param name="sink">The sink.</param>
    /// <param name="cancellationToken">A token that cancels the pass before the next shape.</param>
    /// <exception cref="PptSightException">The notes part is damaged (<see cref="PptSightErrorKind.InvalidPackage"/>) or passes a limit.</exception>
    public void RenderNotes(in SlideEntry slide, int number, ref TSink sink, CancellationToken cancellationToken)
    {
        if (slide.EntryIndex < 0)
        {
            return;
        }

        string slidePath = _package.Archive.Entries[slide.EntryIndex].FullName.Replace('\\', '/');
        RelationshipTable relationships = _layouts.Relationships.Get(slidePath);
        if (!relationships.TryGetFirst(RelationshipKind.NotesSlide, internalOnly: true, out Relationship relationship)
            || PartPath.Resolve(slidePath, Encoding.UTF8.GetString(relationship.Target)) is not { } notesPath)
        {
            return;
        }

        int index = _package.IndexOfEntry(notesPath);
        if (index < 0)
        {
            return;
        }

        RenderPart(index, "notes"u8, isNotes: true, number, ref sink, retained: null, retainedCharge: 0, cancellationToken);
    }

    private void RenderPart(
        int entryIndex,
        ReadOnlySpan<byte> rootName,
        bool isNotes,
        int number,
        ref TSink sink,
        XmlPart? retained,
        long retainedCharge,
        CancellationToken cancellationToken)
    {
        XmlPart part;
        if (retained is null)
        {
            part = _package.OpenEntry(entryIndex, _limits.MaxSlidePartBytes, _budget);
        }
        else
        {
            part = retained;
            try
            {
                _budget.Charge(retainedCharge);
                part.TryRewind();
            }
            catch
            {
                part.Dispose();
                throw;
            }
        }

        using XmlPart owned = part;
        _reader.Rebind(part);
        string kind = isNotes ? "notes page" : "slide";
        if (!_reader.Read() || !SlidePartChecks.IsRoot(_reader, rootName))
        {
            throw new PptSightException(PptSightErrorKind.InvalidPackage, $"The part '{part.PartPath}' is not a PresentationML {kind}.");
        }

        if (_reader.HasDocumentTypeDeclaration)
        {
            throw SlidePartChecks.Damaged(part.PartPath);
        }

        BeginSlide(part.PartPath, number, isNotes);
        WalkShapes(part.PartPath, ref sink, cancellationToken);
    }

    /// <summary>
    /// Closes what the damage of a part left open, so that the writers hold only complete constructs: the paragraph, the table cell, the row, the
    /// table and the shape that the part ended in. The text that was read before the damage stays in the output.
    /// </summary>
    /// <param name="sink">The sink that received the events.</param>
    public void CloseOpenConstructs(ref TSink sink)
    {
        if (_inParagraph)
        {
            EndParagraph(ref sink);
        }

        if (_cellOpen)
        {
            _cellOpen = false;
            sink.EndCell();
        }

        if (_rowOpen)
        {
            _rowOpen = false;
            sink.EndRow();
        }

        if (_inTable)
        {
            _inTable = false;
            sink.EndTable();
        }

        if (_inShape)
        {
            _inShape = false;
            sink.EndShape();
        }
    }

    private void BeginSlide(string partPath, int number, bool isNotes)
    {
        _slidePath = partPath.Replace('\\', '/');
        _slideNumber = number;
        _isNotes = isNotes;
        _policy = isNotes ? ShapePolicy.Notes : ShapePolicy.Markdown;
        _layout = null;
        _relationships = null;
        _inParagraph = _inRunProperties = _inText = _inSlideNumberField = _hasPending = _linkOpen = _paragraphStarted = false;
        _inTable = _altPending = _inShape = _rowOpen = _cellOpen = false;
    }

    private void WalkShapes(string partPath, ref TSink sink, CancellationToken cancellationToken)
    {
        var walker = new ShapeTreeWalker(_reader, _policy, ShapeNeeds.AltText | ShapeNeeds.Media, _limits.MaxGroupDepth, _resolver, _description);
        while (true)
        {
            switch (walker.Read())
            {
                case WalkEvent.End:
                    SlidePartChecks.ThrowIfDamaged(_reader, partPath);
                    return;
                case WalkEvent.Skipped:
                    sink.Skipped(walker.SkipReason, walker.Header);
                    break;
                case WalkEvent.ShapeStart:
                    cancellationToken.ThrowIfCancellationRequested();
                    _inShape |= StartShape(walker, ref sink);
                    break;
                case WalkEvent.ShapeEnd when _inShape:
                    _inShape = false;
                    FlushAltText(ref sink);
                    WriteClickLink(ref sink);
                    sink.EndShape();
                    if (sink.Stopped)
                    {
                        return;
                    }

                    break;
                case WalkEvent.Content:
                    ReadContent(ref sink);
                    if (sink.Stopped)
                    {
                        return;
                    }

                    break;
            }
        }
    }

    // Returns true when the shape has content to read, so that the sink gets its end. A group has no content of its own, and a shape that the sink
    // declines, a connector, an ink part and a decorative picture are skipped.
    private bool StartShape(ShapeTreeWalker walker, ref TSink sink)
    {
        ShapeHeader header = walker.Header;
        ReadOnlySpan<byte> alt = header.IsDecorative ? default : _description.Alt;
        if (header.Kind == ShapeKind.Group)
        {
            if (!alt.IsEmpty)
            {
                sink.AltText(alt);
            }

            return false;
        }

        bool isPicture = header.Kind == ShapeKind.Picture;
        if (header.Kind is ShapeKind.Connector or ShapeKind.ContentPart || (isPicture && header.IsDecorative) || !sink.BeginShape(header))
        {
            walker.SkipContent();
            return false;
        }

        _kind = header.Kind;
        _frameData = NsClass.Unbound;
        _shape = header;
        _shape.IsPlaceholder &= header.Kind == ShapeKind.Shape;
        _imageDone = header.IsDecorative;
        _inTable = false;
        _altPending = isPicture || !alt.IsEmpty;
        _listId++;
        _clickLength = ResolveClickLink(out _clickKind);
        _clickWrittenInRun = false;
        Array.Clear(_shapeStyle);
        _counters.Reset();
        if (header.Media != MediaKind.None)
        {
            WriteMedia(header.Media, ref sink);
            walker.SkipContent();
        }

        return true;
    }

    // The alt text of the shape goes out as a paragraph when no picture has taken its place.
    private void FlushAltText(ref TSink sink)
    {
        if (_altPending)
        {
            _altPending = false;
            ReadOnlySpan<byte> alt = _description.Alt;
            if (!alt.IsEmpty)
            {
                sink.AltText(alt);
            }
        }
    }

    // The click link of a shape is a line of its own after the content of the shape (PS-EXC-18). It has no text of the shape: the destination is the
    // information, and the shape already wrote its own text and alt text. A link that PptSight cannot resolve, or that the output refuses, writes nothing.
    // A shape whose runs already wrote a link with the same kind and the same destination, byte for byte, writes no line (PS-TXT-11).
    private void WriteClickLink(ref TSink sink)
    {
        if (_clickLength > 0 && !_clickWrittenInRun)
        {
            sink.LinkLine(_click.AsSpan(0, _clickLength), _clickKind);
        }

        _clickLength = 0;
    }

    // Puts the destination of the click link of the shape that just started into the click buffer. Returns its length, or 0 when the shape has no link that PptSight writes.
    private int ResolveClickLink(out LinkKind kind)
    {
        kind = LinkKind.External;
        ReadOnlySpan<byte> id = _description.ClickId;
        if (id.IsEmpty)
        {
            return 0;
        }

        if (!Relationships.TryGet(id, out Relationship relationship))
        {
            return 0;
        }

        if (_description.ClickIsSlideJump)
        {
            kind = LinkKind.SlideJump;
            return TryWriteSlideJump(relationship, _click, out int jump) ? jump : 0;
        }

        return TryCopyExternalLink(relationship, _click, out int length) ? length : 0;
    }

    // A picture that plays media writes a link to the media file, never its poster. Without a usable target it writes its alt text (PS-IMG-05).
    private void WriteMedia(MediaKind kind, ref TSink sink)
    {
        _altPending = false;
        int length = 0;
        ReadOnlySpan<byte> embed = _description.EmbedId;
        ReadOnlySpan<byte> link = _description.LinkId;
        bool found = !embed.IsEmpty && TryBuildDestination(embed, isMedia: true, out length);
        found = found || (!link.IsEmpty && TryBuildDestination(link, isMedia: true, out length));
        ReadOnlySpan<byte> alt = _description.Alt;
        if (!found)
        {
            sink.AltText(alt);
        }
        else if (!alt.IsEmpty)
        {
            sink.MediaLink(alt, _destination.AsSpan(0, length));
        }
        else
        {
            ReadOnlySpan<byte> label = kind switch
            {
                MediaKind.Video => "Video"u8,
                MediaKind.Audio => "Audio"u8,
                _ => "Media"u8,
            };
            sink.MediaLink(label, _destination.AsSpan(0, length));
        }
    }

    // a:blip of a picture, or of the picture fill of a shape: r:embed names the picture part, else r:link names an external picture. A target that the
    // output cannot write leaves the alt text to stand for the picture (PS-IMG-02).
    private void ReadPicture(ref TSink sink)
    {
        if (_imageDone)
        {
            return;
        }

        _imageDone = true;
        if (!_reader.TryGetAttribute(NsClass.R, "embed"u8, out ReadOnlySpan<byte> id) && !_reader.TryGetAttribute(NsClass.R, "link"u8, out id))
        {
            return;
        }

        if (TryBuildDestination(id, isMedia: false, out int length))
        {
            _altPending = false;
            sink.Image(_description.Alt, _destination.AsSpan(0, length));
        }
    }

    // The destination of the part or the external target that a relationship names, in the destination buffer (PS-IMG-03, PS-IMG-04).
    private bool TryBuildDestination(ReadOnlySpan<byte> rawId, bool isMedia, out int length)
    {
        length = 0;
        if (!Relationships.TryGet(OoxmlValues.Decoded(rawId), out Relationship relationship))
        {
            return false;
        }

        if (relationship.IsExternal)
        {
            ReadOnlySpan<byte> target = relationship.Target;
            if (target.Length is 0 or > InlineBuffer.MaxDestinationBytes || !LinkDestination.IsUsable(target, isImage: true))
            {
                return false;
            }

            target.CopyTo(_destination);
            length = target.Length;
            return true;
        }

        bool kindMatches = isMedia
            ? relationship.Kind is RelationshipKind.Video or RelationshipKind.Audio or RelationshipKind.Media
            : relationship.Kind == RelationshipKind.Image;
        return kindMatches && TryBuildPartDestination(relationship.Target, out length);
    }

    // The base URL and the name of the zip entry, as the zip directory spells it. The part is not opened. A target that leaves the package or names no
    // part, an XML part, a name with a colon, and a destination over the size limit give none.
    private bool TryBuildPartDestination(ReadOnlySpan<byte> target, out int length)
    {
        length = 0;
        ReadOnlySpan<byte> prefix = _imageBaseUrl;
        int index = _package.ResolveImagePart(_slidePath, target, prefix.Length);
        if (index < 0)
        {
            return false;
        }

        string name = ImagePartNames.Of(_package.Archive.Entries[index]);
        prefix.CopyTo(_destination);
        length = prefix.Length + Encoding.UTF8.GetBytes(name, _destination.AsSpan(prefix.Length));

        // The base URL was checked when it was set, so only a bare part name can bring a scheme.
        return LinkDestination.IsUsable(_destination.AsSpan(0, length), isImage: prefix.IsEmpty);
    }

    public void Dispose()
    {
        _cleaner.Dispose();
        _partCleaner?.Dispose();
        _chartBuffer?.Dispose();
        _diagramTree?.Dispose();
        _equations?.Dispose();
    }

    private void ReadContent(ref TSink sink)
    {
        switch (_reader.Kind)
        {
            case OoxmlEventKind.Start when _reader.Namespace == NsClass.A14:
                // An equation is read where it stands, and no other element of this namespace carries text.
                if (_inParagraph && !_inRunProperties && _reader.LocalName.SequenceEqual("m"u8))
                {
                    ReadEquation(ref sink);
                }

                break;
            case OoxmlEventKind.Start:
                OnStart(ref sink);
                break;
            case OoxmlEventKind.End:
                OnEnd(ref sink);
                break;
            case OoxmlEventKind.Text when _inText && !_inSlideNumberField:
                ReadOnlySpan<byte> text = _cleaner.Clean(_reader.Text, _reader.IsCData);
                _paragraphHasText |= Utf8WhiteSpace.HasNonWhiteSpace(text);
                SyncLink(text, ref sink);
                sink.Text(text, _flags);
                break;
        }
    }

    private void OnStart(ref TSink sink)
    {
        ReadOnlySpan<byte> name = _reader.LocalName;
        if (_reader.Namespace == NsClass.P)
        {
            // The shape children other than the text body, and the places of a picture fill, carry no text.
            if (name.SequenceEqual("txBody"u8))
            {
                FlushAltText(ref sink);
            }
            else if (_kind == ShapeKind.GraphicFrame && name.SequenceEqual("oleObj"u8))
            {
                WriteObject(ref sink);
            }
            else if (!((_kind == ShapeKind.Picture && name.SequenceEqual("blipFill"u8)) || (_kind == ShapeKind.Shape && name.SequenceEqual("spPr"u8))))
            {
                _reader.SkipChildren();
            }

            return;
        }

        if (_reader.Namespace is NsClass.Chart or NsClass.Cx or NsClass.Dgm)
        {
            OnDrawingPartElementStart(ref sink);
            return;
        }

        if (_reader.Namespace != NsClass.A)
        {
            return;
        }

        if (_inRunProperties)
        {
            if (name.SequenceEqual("hlinkClick"u8))
            {
                ReadLink();
            }

            _reader.SkipChildren();
        }
        else if (name.SequenceEqual("p"u8))
        {
            // The paragraph reaches the sink at its first child that is not a:pPr, because its list properties come from a:pPr.
            _inParagraph = true;
            _hasPending = false;
            _paragraphStarted = false;
            _paragraphHasText = false;
            _level = 0;
            _own = default;
        }
        else if (!_inParagraph)
        {
            OnStructureStart(name, ref sink);
        }
        else
        {
            OnParagraphContentStart(name, ref sink);
        }
    }

    // An element of the DrawingML that is not in a paragraph: the list style of the shape, the picture fill, and the table of a frame. Anything else
    // (bodyPr and the other properties) carries no text.
    private void OnStructureStart(ReadOnlySpan<byte> name, ref TSink sink)
    {
        if (name.SequenceEqual("lstStyle"u8))
        {
            ListStyleReader.ReadListStyle(_reader, _shapeStyle);
        }
        else if (name.SequenceEqual("blipFill"u8) && _kind == ShapeKind.Shape)
        {
            // The picture fill of a shape: the a:blip inside it comes next.
        }
        else if (name.SequenceEqual("blip"u8) && _kind is ShapeKind.Shape or ShapeKind.Picture)
        {
            ReadPicture(ref sink);
            _reader.SkipChildren();
        }
        else if (_kind == ShapeKind.GraphicFrame)
        {
            OnFrameStart(name, ref sink);
        }
        else
        {
            _reader.SkipChildren();
        }
    }

    // The elements of a graphic frame down to the table: a:graphic, a:graphicData, a:tbl. A frame without a table has no text here; a chart is read
    // from its own part (PS-CHT-03).
    private void OnFrameStart(ReadOnlySpan<byte> name, ref TSink sink)
    {
        if (_inTable)
        {
            OnTableStart(name, ref sink);
        }
        else if (name.SequenceEqual("graphicData"u8))
        {
            BeginFrameData();
        }
        else if (name.SequenceEqual("tbl"u8))
        {
            FlushAltText(ref sink);
            _inTable = true;
            _firstRowIsHeader = false;
            _gridColumns = _rows = _cells = 0;
            sink.BeginTable();
        }
        else if (!name.SequenceEqual("graphic"u8))
        {
            _reader.SkipChildren();
        }
    }

    // The elements of a table: its properties, grid, rows and cells. Tables have no tables inside, and the text body of a cell is a:txBody.
    private void OnTableStart(ReadOnlySpan<byte> name, ref TSink sink)
    {
        if (name.SequenceEqual("tblPr"u8))
        {
            _firstRowIsHeader = _reader.TryGetAttribute(NsClass.Unbound, "firstRow"u8, out ReadOnlySpan<byte> firstRow) && OoxmlValues.IsOn(firstRow);
        }
        else if (name.SequenceEqual("gridCol"u8))
        {
            _gridColumns++;
        }
        else if (name.SequenceEqual("tr"u8))
        {
            if (++_rows > _limits.MaxTableRows)
            {
                throw new PptSightException(PptSightErrorKind.LimitExceeded, $"The part '{_reader.PartPath}' has a table with more than {_limits.MaxTableRows} rows.");
            }

            _rowOpen = true;
            sink.BeginRow(_firstRowIsHeader && _rows == 1);
            return;
        }
        else if (name.SequenceEqual("tc"u8))
        {
            StartCell(ref sink);
            return;
        }
        else if (name.SequenceEqual("tblGrid"u8))
        {
            _gridColumns = 0;
            return;
        }
        else if (name.SequenceEqual("graphic"u8) || name.SequenceEqual("graphicData"u8) || name.SequenceEqual("txBody"u8))
        {
            return;
        }

        _reader.SkipChildren();
    }

    // A cell. The merge flags are attributes. A cell that a merge covers has no content (PS-TBL-03), and the paragraphs of the others are lists of their own.
    private void StartCell(ref TSink sink)
    {
        if (++_cells > _limits.MaxTableCells)
        {
            throw new PptSightException(PptSightErrorKind.LimitExceeded, $"The part '{_reader.PartPath}' has a table with more than {_limits.MaxTableCells} cells.");
        }

        bool right = _reader.TryGetAttribute(NsClass.Unbound, "hMerge"u8, out ReadOnlySpan<byte> h) && OoxmlValues.IsOn(h);
        bool down = _reader.TryGetAttribute(NsClass.Unbound, "vMerge"u8, out ReadOnlySpan<byte> v) && OoxmlValues.IsOn(v);
        _cellOpen = true;
        if (sink.BeginCell(right, down) || right)
        {
            _reader.SkipChildren();
            return;
        }

        _listId++;
        Array.Clear(_shapeStyle);
        _counters.Reset();
    }

    private void OnParagraphContentStart(ReadOnlySpan<byte> name, ref TSink sink)
    {
        if (!_paragraphStarted)
        {
            if (name.SequenceEqual("pPr"u8))
            {
                ReadParagraphProperties();
                return;
            }

            StartParagraph(ref sink);
        }

        if (name.SequenceEqual("r"u8) || name.SequenceEqual("fld"u8))
        {
            _flags = RunFlags.None;
            _hasPending = false;
            _inSlideNumberField = name.SequenceEqual("fld"u8)
                && _reader.TryGetAttribute(NsClass.Unbound, "type"u8, out ReadOnlySpan<byte> type)
                && OoxmlValues.IsToken(type, "slidenum"u8);
        }
        else if (name.SequenceEqual("rPr"u8))
        {
            _inRunProperties = !_reader.IsEmptyElement;
            ReadRunProperties();
        }
        else if (name.SequenceEqual("t"u8))
        {
            _inText = true;
            _cleaner.Reset();
        }
        else if (name.SequenceEqual("br"u8))
        {
            CloseLink(ref sink);
            sink.LineBreak();
            _reader.SkipChildren();
        }
        else if (name.SequenceEqual("pPr"u8) || name.SequenceEqual("endParaRPr"u8))
        {
            _reader.SkipChildren();
        }
    }

    private void OnEnd(ref TSink sink)
    {
        if (_reader.Namespace != NsClass.A)
        {
            return;
        }

        ReadOnlySpan<byte> name = _reader.LocalName;
        if (_inTable && !_inParagraph && OnTableEnd(name, ref sink))
        {
            return;
        }

        if (name.SequenceEqual("graphicData"u8))
        {
            EndFrameData(ref sink);
        }
        else if (name.SequenceEqual("rPr"u8))
        {
            _inRunProperties = false;
        }
        else if (name.SequenceEqual("t"u8))
        {
            _inText = false;
        }
        else if (name.SequenceEqual("fld"u8) && _inSlideNumberField)
        {
            _inSlideNumberField = false;
            Span<byte> digits = stackalloc byte[24];
            Utf8Formatter.TryFormat((long)_package.Presentation.FirstSlideNumber + _slideNumber - 1, digits, out int written);
            _paragraphHasText = true;
            SyncLink(digits[..written], ref sink);
            sink.Text(digits[..written], _flags);
        }
        else if (name.SequenceEqual("p"u8) && _inParagraph)
        {
            EndParagraph(ref sink);
            if (_paragraphHasText)
            {
                // A paragraph that writes nothing does not break a run of numbers.
                _counters.Commit(_level, _list.Style, _list.Number);
            }
        }
    }

    // The end of a table element. Returns true when the element was one.
    private bool OnTableEnd(ReadOnlySpan<byte> name, ref TSink sink)
    {
        if (name.SequenceEqual("tc"u8))
        {
            _cellOpen = false;
            sink.EndCell();
        }
        else if (name.SequenceEqual("tr"u8))
        {
            _rowOpen = false;
            sink.EndRow();
        }
        else if (name.SequenceEqual("tblGrid"u8))
        {
            sink.SetGrid(_gridColumns);
        }
        else if (name.SequenceEqual("tbl"u8))
        {
            _inTable = false;
            sink.EndTable();
        }
        else
        {
            return false;
        }

        return true;
    }

    // a:pPr: the level of the paragraph and its own bullet. The attributes and the children are read together, so the reader leaves the element.
    private void ReadParagraphProperties()
    {
        if (_reader.TryGetAttribute(NsClass.Unbound, "lvl"u8, out ReadOnlySpan<byte> raw) && OoxmlValues.TryParseUInt32(raw, out uint level))
        {
            _level = (int)Math.Min(level, ListLevel.Count - 1);
        }

        _own = ListStyleReader.ReadLevel(_reader);
    }

    // Ends the open paragraph, at its end tag or when a cut closes it. One that has no child but a:pPr gets its start here first.
    private void EndParagraph(ref TSink sink)
    {
        if (!_paragraphStarted)
        {
            StartParagraph(ref sink);
        }

        _inParagraph = false;
        CloseLink(ref sink);
        sink.EndParagraph();
    }

    private void StartParagraph(ref TSink sink)
    {
        _paragraphStarted = true;
        ListLevel style = ResolveStyle(_level);
        _list = new ParagraphList(style, _level, _listId, style.Kind == BulletKind.Number ? _counters.Next(_level, style) : 0);
        sink.BeginParagraph(in _list);
    }

    // The first tier that sets the bullet of the level wins. The layout is read only when no tier above it decides.
    private ListLevel ResolveStyle(int level)
    {
        if (_own.Kind != BulletKind.Inherit)
        {
            return _own;
        }

        if (_shapeStyle[level].Kind != BulletKind.Inherit)
        {
            return _shapeStyle[level];
        }

        ReadOnlySpan<ListLevel> inherited = CurrentLayout().StyleOf(_shape);
        return level < inherited.Length ? inherited[level] : default;
    }

    // The attributes of a:rPr. Only the properties that the Markdown output expresses are read, and only as the run states them.
    private void ReadRunProperties()
    {
        _flags = RunFlags.None;
        if (_reader.TryGetAttribute(NsClass.Unbound, "b"u8, out ReadOnlySpan<byte> bold) && OoxmlValues.IsOn(bold))
        {
            _flags |= RunFlags.Bold;
        }

        if (_reader.TryGetAttribute(NsClass.Unbound, "i"u8, out ReadOnlySpan<byte> italic) && OoxmlValues.IsOn(italic))
        {
            _flags |= RunFlags.Italic;
        }

        if (_reader.TryGetAttribute(NsClass.Unbound, "strike"u8, out ReadOnlySpan<byte> strike) && !OoxmlValues.IsToken(strike, "noStrike"u8))
        {
            _flags |= RunFlags.Strike;
        }

        if (_reader.TryGetAttribute(NsClass.Unbound, "baseline"u8, out ReadOnlySpan<byte> baseline))
        {
            // ST_Percentage: an integer in thousandths of a percent, or a number with a percent sign in the Strict schema. Only the sign matters.
            int sign = BaselineSign(OoxmlValues.Decoded(baseline));
            if (sign != 0)
            {
                _flags |= sign > 0 ? RunFlags.Superscript : RunFlags.Subscript;
            }
        }
    }

    // The sign of a baseline: an integer, or a signed decimal number with a percent sign. Anything else, and zero, gives 0.
    private static int BaselineSign(ReadOnlySpan<byte> text)
    {
        if (text.EndsWith("%"u8))
        {
            return decimal.TryParse(text[..^1], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal percent)
                ? Math.Sign(percent)
                : 0;
        }

        return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) ? Math.Sign(value) : 0;
    }

    // a:hlinkClick of a run: an external URL, or a jump to a slide of the presentation. Every other action writes the text only (PS-TXT-06, PS-TXT-07).
    private void ReadLink()
    {
        _hasPending = false;
        if (!_reader.TryGetAttribute(NsClass.R, "id"u8, out ReadOnlySpan<byte> id) || id.IsEmpty)
        {
            return;
        }

        ReadOnlySpan<byte> action = default;
        if (_reader.TryGetAttribute(NsClass.Unbound, "action"u8, out ReadOnlySpan<byte> rawAction))
        {
            action = OoxmlValues.Decoded(rawAction);
        }

        if (!Relationships.TryGet(OoxmlValues.Decoded(id), out Relationship relationship))
        {
            return;
        }

        if (action.IsEmpty)
        {
            if (TryCopyExternalLink(relationship, _pending, out int length))
            {
                SetPending(length, LinkKind.External);
            }
        }
        else if (action.SequenceEqual("ppaction://hlinksldjump"u8) && TryWriteSlideJump(relationship, _pending, out int jump))
        {
            SetPending(jump, LinkKind.SlideJump);
        }
    }

    // The destination of a link to a slide of the deck, written as slide-N. A relationship that is not a slide of the deck gives none.
    private bool TryWriteSlideJump(in Relationship relationship, byte[] destination, out int length)
    {
        length = 0;
        return !relationship.IsExternal
            && relationship.Kind == RelationshipKind.Slide
            && PartPath.Resolve(_slidePath, Encoding.UTF8.GetString(relationship.Target)) is { } path
            && _package.Presentation.TryGetSlideNumber(path, out int number)
            && Utf8.TryWrite(destination, CultureInfo.InvariantCulture, $"slide-{number}", out length);
    }

    // The destination of a link to an address outside the package, when the output can write it.
    private static bool TryCopyExternalLink(in Relationship relationship, byte[] destination, out int length)
    {
        length = relationship.Target.Length;
        if (!relationship.IsExternal || length is 0 or > InlineBuffer.MaxDestinationBytes || !LinkDestination.IsUsable(relationship.Target, isImage: false))
        {
            length = 0;
            return false;
        }

        relationship.Target.CopyTo(destination);
        return true;
    }

    private void SetPending(int length, LinkKind kind)
    {
        _pendingLength = length;
        _pendingKind = kind;
        _hasPending = true;
    }

    // Makes the open link the link of the run whose text arrives now. Runs in a row that have the same destination share one link. A link
    // opens with its first text that is not white space, so a link without visible text writes no link and no destination.
    private void SyncLink(ReadOnlySpan<byte> text, ref TSink sink)
    {
        if (_hasPending)
        {
            ReadOnlySpan<byte> pending = _pending.AsSpan(0, _pendingLength);
            if (_linkOpen && _openKind == _pendingKind && pending.SequenceEqual(_open.AsSpan(0, _openLength)))
            {
                return;
            }

            CloseLink(ref sink);
            if (!Utf8WhiteSpace.HasNonWhiteSpace(text))
            {
                return;
            }

            sink.BeginLink(pending, _pendingKind);
            _clickWrittenInRun |= _clickLength > 0 && _pendingKind == _clickKind && pending.SequenceEqual(_click.AsSpan(0, _clickLength));
            pending.CopyTo(_open);
            _openLength = _pendingLength;
            _openKind = _pendingKind;
            _linkOpen = true;
        }
        else
        {
            CloseLink(ref sink);
        }
    }

    private void CloseLink(ref TSink sink)
    {
        if (_linkOpen)
        {
            _linkOpen = false;
            sink.EndLink();
        }
    }

    // The relationships of the slide or notes page, read at first use.
    private RelationshipTable Relationships => _relationships ??= _layouts.Relationships.Get(_slidePath);

    // The layout is read at the first placeholder without a type.
    private PlaceholderType ResolveType(in ShapeHeader header) => CurrentLayout().ResolveTypeless(header);

    // The table of the layout of a slide, or of the notes master of a notes page.
    private LayoutPlaceholders CurrentLayout() => _layout ??= _isNotes ? _layouts.LoadNotes(_slidePath) : _layouts.Load(_slidePath);
}
