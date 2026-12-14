using PptSight.Internal.Xml;

namespace PptSight.Internal.Slides;

/// <summary>
/// The only code that decides which shapes of a slide, layout or master exist. It walks <c>p:cSld/p:spTree</c> in
/// document order, descends into groups, applies a <see cref="ShapePolicy"/>, and reports every dropped shape as one
/// <see cref="WalkEvent.Skipped"/> event.
/// </summary>
/// <remarks>
/// <para>
/// The walker reads from an <see cref="OoxmlReader"/>, which chooses the <c>mc:AlternateContent</c> branch: the first
/// <c>mc:Choice</c> whose <c>Requires</c> names only understood namespaces (p, a, r, a14, p14), else the <c>mc:Fallback</c>,
/// never both. Content of other namespaces is hidden. So a consumer sees the shapes that PowerPoint would show.
/// </para>
/// <para>
/// There are two modes, and they differ only in what the consumer does after <see cref="WalkEvent.ShapeStart"/>. The skim
/// mode calls <see cref="SkipContent"/> for the shapes it does not want, so the walker lexes their bytes and reports
/// nothing. The render mode reads the <see cref="WalkEvent.Content"/> events of every shape. A group has no content: its
/// children arrive as shapes, and the elements of the group itself (<c>grpSpPr</c>, extensions) are skipped.
/// </para>
/// <para>A consumer must drive the walker to <see cref="WalkEvent.End"/> or abandon it. The walker owns no resource.</para>
/// </remarks>
internal sealed class ShapeTreeWalker
{
    private const int ShapeTreeLevel = 2;

    private readonly OoxmlReader _reader;
    private readonly ShapePolicy _policy;
    private readonly ShapeNeeds _needs;
    private readonly int _maxGroupDepth;
    private readonly PlaceholderTypeResolver? _resolver;
    private readonly ShapeDescription? _description;

    private int _treeDepth = -1;
    private int _openGroups;
    private int _ordinal;
    private bool _inShape;
    private bool _pending;
    private bool _finished;

    /// <summary>Creates a walker over a reader that has consumed the root element and nothing after it.</summary>
    /// <param name="reader">The reader, bound to the part, whose current event is the start of the root element.</param>
    /// <param name="policy">The filter policy.</param>
    /// <param name="needs">What the consumer needs from shape headers.</param>
    /// <param name="maxGroupDepth">The deepest nesting of kept groups.</param>
    /// <param name="resolver">Gives the type of a placeholder without a <c>type</c>, or <see langword="null"/> to leave it <see cref="PlaceholderType.Obj"/>.</param>
    /// <param name="description">Receives the alt text and the media relationship ids of each header that <paramref name="needs"/> asks for.</param>
    public ShapeTreeWalker(
        OoxmlReader reader,
        ShapePolicy policy,
        ShapeNeeds needs,
        int maxGroupDepth,
        PlaceholderTypeResolver? resolver = null,
        ShapeDescription? description = null)
    {
        _resolver = resolver;
        _description = description;
        _reader = reader;
        _policy = policy;
        _needs = needs;
        _maxGroupDepth = maxGroupDepth;
    }

    /// <summary>Gets the reader. A consumer reads <see cref="WalkEvent.Content"/> events from it.</summary>
    public OoxmlReader Reader => _reader;

    /// <summary>Gets the header of the shape of the last <see cref="WalkEvent.ShapeStart"/> or <see cref="WalkEvent.Skipped"/> event.</summary>
    public ShapeHeader Header { get; private set; }

    /// <summary>Gets the reason of the last <see cref="WalkEvent.Skipped"/> event.</summary>
    public SkipReason SkipReason { get; private set; }

    /// <summary>Gets the depth of the shape level: the element depth of the children of the open group, or of the tree.</summary>
    private int ShapeLevel => _treeDepth + 1 + _openGroups;

    /// <summary>Advances to the next event.</summary>
    /// <returns>The kind of the event.</returns>
    /// <exception cref="PptSightException">Groups nest deeper than the limit (<see cref="PptSightErrorKind.LimitExceeded"/>), or the part is damaged.</exception>
    public WalkEvent Read()
    {
        while (!_finished)
        {
            if (_pending)
            {
                _pending = false;
            }
            else if (!_reader.Read())
            {
                _finished = true;
                break;
            }

            switch (_reader.Kind)
            {
                case OoxmlEventKind.Start:
                    if (_treeDepth < 0)
                    {
                        LocateTree();
                    }
                    else if (_inShape)
                    {
                        return WalkEvent.Content;
                    }
                    else if (TryReadShape(out WalkEvent shapeEvent))
                    {
                        return shapeEvent;
                    }

                    break;
                case OoxmlEventKind.End when _treeDepth >= 0 && TryReadEnd(out WalkEvent endEvent):
                    return endEvent;
                case OoxmlEventKind.Text when _inShape:
                    return WalkEvent.Content;
            }
        }

        return WalkEvent.End;
    }

    /// <summary>
    /// Skips the rest of the shape that the last <see cref="WalkEvent.ShapeStart"/> opened. The next event is its
    /// <see cref="WalkEvent.ShapeEnd"/>. Calling it on a group or outside a shape does nothing.
    /// </summary>
    public void SkipContent()
    {
        if (_inShape)
        {
            SkipToShapeEnd(ShapeLevel, ref _pending, stopBeforeEnd: true);
        }
    }

    // Handles an end event inside the tree. Returns true when the walker reports it.
    private bool TryReadEnd(out WalkEvent walkEvent)
    {
        walkEvent = WalkEvent.End;
        if (_inShape)
        {
            if (_reader.Depth != ShapeLevel)
            {
                walkEvent = WalkEvent.Content;
                return true;
            }

            _inShape = false;
            walkEvent = WalkEvent.ShapeEnd;
            return true;
        }

        if (_openGroups > 0 && _reader.Depth == ShapeLevel - 1)
        {
            _openGroups--;
            walkEvent = WalkEvent.ShapeEnd;
            return true;
        }

        if (_reader.Depth == _treeDepth)
        {
            _finished = true;
        }

        return false;
    }

    // Finds p:cSld/p:spTree below the root. The tree is the first spTree. Everything else on the way is skipped.
    private void LocateTree()
    {
        int depth = _reader.Depth;
        bool onTheWay = depth == 1
            ? _reader.Namespace == NsClass.P && _reader.LocalName.SequenceEqual("cSld"u8)
            : depth == ShapeTreeLevel && _reader.Namespace == NsClass.P && _reader.LocalName.SequenceEqual("spTree"u8);
        if (!onTheWay)
        {
            _reader.SkipChildren();
        }
        else if (depth == ShapeTreeLevel)
        {
            _treeDepth = depth;
        }
    }

    private bool TryReadShape(out WalkEvent walkEvent)
    {
        walkEvent = WalkEvent.End;
        if (_reader.Depth != ShapeLevel || !TryClassify(out ShapeKind kind))
        {
            _reader.SkipChildren();
            return false;
        }

        var header = new ShapeHeader { Kind = kind, Ordinal = _ordinal++ };
        int level = ShapeLevel;
        bool pending = ShapeHeaderReader.Read(_reader, _needs, ref header, _description);
        if (_resolver is not null && header.IsPlaceholder && !header.HasType)
        {
            header.Type = _resolver(header);
        }

        Header = header;
        if (_policy.TryDrop(header, out SkipReason reason))
        {
            SkipToShapeEnd(level, ref pending, stopBeforeEnd: false);
            SkipReason = reason;
            walkEvent = WalkEvent.Skipped;
            return true;
        }

        _pending = pending;
        if (kind == ShapeKind.Group)
        {
            if (_openGroups >= _maxGroupDepth)
            {
                throw new PptSightException(
                    PptSightErrorKind.LimitExceeded,
                    $"The part '{_reader.PartPath}' nests groups deeper than {_maxGroupDepth} levels.");
            }

            _openGroups++;
        }
        else
        {
            _inShape = true;
        }

        walkEvent = WalkEvent.ShapeStart;
        return true;
    }

    private bool TryClassify(out ShapeKind kind)
    {
        kind = default;
        if (_reader.Namespace != NsClass.P)
        {
            return false;
        }

        ReadOnlySpan<byte> name = _reader.LocalName;
        if (name.SequenceEqual("sp"u8))
        {
            kind = ShapeKind.Shape;
        }
        else if (name.SequenceEqual("pic"u8))
        {
            kind = ShapeKind.Picture;
        }
        else if (name.SequenceEqual("graphicFrame"u8))
        {
            kind = ShapeKind.GraphicFrame;
        }
        else if (name.SequenceEqual("grpSp"u8))
        {
            kind = ShapeKind.Group;
        }
        else if (name.SequenceEqual("cxnSp"u8))
        {
            kind = ShapeKind.Connector;
        }
        else if (name.SequenceEqual("contentPart"u8))
        {
            kind = ShapeKind.ContentPart;
        }
        else
        {
            return false;
        }

        return true;
    }

    // Reads to the end tag of the shape at the given level. A start at the level below it is skipped with its children, so the
    // cost of a skipped shape is the lexing of its bytes. A pending event belongs to the shape. With stopBeforeEnd the end event stays pending.
    private void SkipToShapeEnd(int level, ref bool pending, bool stopBeforeEnd)
    {
        while (true)
        {
            if (pending)
            {
                pending = false;
            }
            else if (!_reader.Read())
            {
                _finished = true;
                return;
            }

            if (_reader.Kind == OoxmlEventKind.Start && _reader.Depth == level + 1)
            {
                _reader.SkipChildren();
            }
            else if (_reader.Kind == OoxmlEventKind.End && _reader.Depth == level)
            {
                pending = stopBeforeEnd;
                return;
            }
        }
    }
}
