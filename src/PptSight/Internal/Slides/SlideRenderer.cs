using System.Buffers.Text;
using System.Globalization;
using System.Text;
using System.Text.Unicode;
using PptSight.Internal.Package;
using PptSight.Internal.Xml;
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
/// <para>The renderer holds one reader and is not thread safe.</para>
/// </remarks>
/// <typeparam name="TSink">The sink type.</typeparam>
internal sealed class SlideRenderer<TSink> : IDisposable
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

    private string _slidePath = string.Empty;
    private int _slideNumber;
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

    public SlideRenderer(PptxPackage package, InflateBudget budget, LayoutCache layouts)
    {
        _package = package;
        _limits = package.Limits;
        _budget = budget;
        _layouts = layouts;
        _reader = new OoxmlReader(_limits.MaxElementDepth);
        _resolver = ResolveType;
    }

    /// <summary>Reads a slide and gives its content to the sink.</summary>
    /// <param name="slide">The slide from the slide list. A slide whose part is missing has no content.</param>
    /// <param name="number">The deck number of the slide.</param>
    /// <param name="sink">The sink. The renderer stops early when the sink reports <see cref="IContentSink.Stopped"/>.</param>
    /// <param name="cancellationToken">A token that cancels the pass before the next shape.</param>
    /// <exception cref="PptSightException">The slide part is damaged or passes a limit.</exception>
    public void Render(in SlideEntry slide, int number, ref TSink sink, CancellationToken cancellationToken)
    {
        if (slide.EntryIndex < 0)
        {
            return;
        }

        using XmlPart part = _package.OpenEntry(slide.EntryIndex, _limits.MaxSlidePartBytes, _budget);
        _reader.Rebind(part);
        if (!_reader.Read() || !SlidePartChecks.IsRoot(_reader, "sld"u8))
        {
            throw new PptSightException(PptSightErrorKind.InvalidPackage, $"The slide part '{part.PartPath}' is not a PresentationML slide.");
        }

        if (_reader.HasDocumentTypeDeclaration)
        {
            throw SlidePartChecks.Damaged(part.PartPath);
        }

        BeginSlide(part.PartPath, number);
        WalkShapes(part.PartPath, ref sink, cancellationToken);
    }

    private void BeginSlide(string partPath, int number)
    {
        _slidePath = partPath.Replace('\\', '/');
        _slideNumber = number;
        _layout = null;
        _relationships = null;
        _inParagraph = _inRunProperties = _inText = _inSlideNumberField = _hasPending = _linkOpen = _paragraphStarted = false;
    }

    private void WalkShapes(string partPath, ref TSink sink, CancellationToken cancellationToken)
    {
        var walker = new ShapeTreeWalker(_reader, ShapePolicy.Markdown, ShapeNeeds.None, _limits.MaxGroupDepth, _resolver);
        bool inShape = false;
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
                    inShape |= StartShape(walker, ref sink);
                    break;
                case WalkEvent.ShapeEnd when inShape:
                    inShape = false;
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

    // Returns true when the sink takes the text of the shape. A group has no text, and a shape that the sink declines is skipped.
    private bool StartShape(ShapeTreeWalker walker, ref TSink sink)
    {
        ShapeHeader header = walker.Header;
        if (header.Kind == ShapeKind.Group)
        {
            return false;
        }

        if (header.Kind == ShapeKind.Shape && sink.BeginShape(header))
        {
            _shape = header;
            _listId++;
            Array.Clear(_shapeStyle);
            _counters.Reset();
            return true;
        }

        walker.SkipContent();
        return false;
    }

    public void Dispose() => _cleaner.Dispose();

    private void ReadContent(ref TSink sink)
    {
        switch (_reader.Kind)
        {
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
            // The shape children other than the text body carry no text.
            if (!name.SequenceEqual("txBody"u8))
            {
                _reader.SkipChildren();
            }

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
            // bodyPr and anything else outside a paragraph. The list style of the shape is read here.
            if (name.SequenceEqual("lstStyle"u8))
            {
                ListStyleReader.ReadListStyle(_reader, _shapeStyle);
            }
            else
            {
                _reader.SkipChildren();
            }
        }
        else
        {
            OnParagraphContentStart(name, ref sink);
        }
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
        if (name.SequenceEqual("rPr"u8))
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
            if (!_paragraphStarted)
            {
                StartParagraph(ref sink);
            }

            _inParagraph = false;
            CloseLink(ref sink);
            sink.EndParagraph();
            if (_paragraphHasText)
            {
                // A paragraph that writes nothing does not break a run of numbers.
                _counters.Commit(_level, _list.Style, _list.Number);
            }
        }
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

        ReadOnlySpan<ListLevel> inherited = (_layout ??= _layouts.Load(_slidePath)).StyleOf(_shape);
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
            ReadOnlySpan<byte> text = OoxmlValues.Decoded(baseline).TrimEnd((byte)'%');
            if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) && value != 0)
            {
                _flags |= value > 0 ? RunFlags.Superscript : RunFlags.Subscript;
            }
        }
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

        RelationshipTable relationships = _relationships ??= _package.ReadRelationships(_slidePath, _budget);
        if (!relationships.TryGet(OoxmlValues.Decoded(id), out Relationship relationship))
        {
            return;
        }

        if (action.IsEmpty)
        {
            if (relationship.IsExternal && relationship.Target.Length is > 0 and <= InlineBuffer.MaxDestinationBytes)
            {
                relationship.Target.CopyTo(_pending);
                SetPending(relationship.Target.Length, LinkKind.External);
            }
        }
        else if (action.SequenceEqual("ppaction://hlinksldjump"u8) && !relationship.IsExternal && relationship.Kind == RelationshipKind.Slide)
        {
            string target = Encoding.UTF8.GetString(relationship.Target);
            if (PartPath.Resolve(_slidePath, target) is { } path && _package.Presentation.TryGetSlideNumber(path, out int number))
            {
                Utf8.TryWrite(_pending, CultureInfo.InvariantCulture, $"slide-{number}", out int length);
                SetPending(length, LinkKind.SlideJump);
            }
        }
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

    // The layout of the slide is read at the first placeholder without a type.
    private PlaceholderType ResolveType(in ShapeHeader header) => (_layout ??= _layouts.Load(_slidePath)).ResolveTypeless(header);
}
