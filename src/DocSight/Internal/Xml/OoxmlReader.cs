using System.Runtime.InteropServices;
using DocSight.Internal.Package;
using Sight.Common.Xml;

namespace DocSight.Internal.Xml;

/// <summary>
/// Reads an XML part as a stream of namespace-resolved events: element start, element end and
/// text. The reader keeps its own element stack and namespace scope, repairs damaged nesting, and
/// hides content that DocSight does not read.
/// </summary>
/// <remarks>
/// <para>
/// The reader never reads <see cref="XmlLexer.Depth"/> and never calls <see cref="XmlLexer.SkipElement"/>.
/// End tags match start tags by their lexical names, and a skipped subtree is checked the same way,
/// so a missing end tag inside skipped content cannot move the structure that follows it.
/// </para>
/// <para>
/// Content that is hidden from the caller: elements in a namespace that is not one of
/// <see cref="NsClass"/>'s known classes (with their whole subtree), the <c>mc:AlternateContent</c>,
/// <c>mc:Choice</c> and <c>mc:Fallback</c> elements themselves (the children of the selected
/// branch appear in their place), the branches that are not selected, and text outside the root
/// element or directly inside <c>mc:AlternateContent</c>.
/// </para>
/// <para>
/// Repairs: an end tag that closes an outer element also closes every open element above it. An end
/// tag that closes nothing is ignored. A <c>w:p</c> inside an open paragraph, a <c>w:tr</c> inside
/// an open row and a <c>w:tc</c> inside an open cell close the open element first. Each closed
/// element yields an <see cref="OoxmlEventKind.End"/> event with <see cref="IsRepaired"/> set.
/// The reader allocates nothing per element.
/// </para>
/// <para>
/// Spans that the reader returns stay valid until the next call to <see cref="Read"/>. The reader
/// does not own the part.
/// </para>
/// </remarks>
internal sealed class OoxmlReader
{
    /// <summary>The deepest element nesting. A start tag beyond it throws <see cref="DocSightErrorKind.LimitExceeded"/>.</summary>
    public const int MaxElementDepth = 256;

    // The local name of an element is kept for its end event. Known WordprocessingML names are
    // shorter than this; a longer name is cut in the end event only.
    private const int NameSlotBytes = 32;
    private const int MaxLocalNameBytes = NameSlotBytes - 1;

    // A namespace URI that DocSight reads is shorter than this. A longer value is Other.
    private const int MaxNamespaceUriBytes = 128;

    private XmlPart _part;
    private XmlLexer _lexer;
    private readonly ElementFrame[] _frames = new ElementFrame[MaxElementDepth];
    private readonly byte[] _names = new byte[MaxElementDepth * NameSlotBytes];
    private readonly NamespaceScope _scope = new();

    private int _count;
    private int _visibleDepth;
    private int _popTo = -1;
    private int _unrepairedIndex = -1;
    private bool _startPending;
    private bool _inputEnded;

    private int _endNameSlot;
    private int _endNameLength;

    /// <summary>Creates a reader over <paramref name="part"/>. The caller keeps ownership of the part.</summary>
    public OoxmlReader(XmlPart part)
    {
        _part = part;
        _lexer = part.Lexer;
    }

    /// <summary>Creates a reader that is not bound to a part. Call <see cref="Rebind"/> before the first <see cref="Read"/>.</summary>
    public OoxmlReader()
    {
        _part = null!;
        _lexer = null!;
    }

    /// <summary>Points <paramref name="reader"/> at <paramref name="part"/>, or creates a reader over it when <paramref name="reader"/> is <see langword="null"/>.</summary>
    /// <param name="reader">The reader to reuse, or <see langword="null"/>.</param>
    /// <param name="part">The part to read. The caller keeps ownership of the part.</param>
    /// <returns>The reader that now reads <paramref name="part"/>.</returns>
    public static OoxmlReader Bind(OoxmlReader? reader, XmlPart part)
    {
        if (reader is null)
        {
            return new OoxmlReader(part);
        }

        reader.Rebind(part);
        return reader;
    }

    /// <summary>
    /// Starts reading another part with the same buffers. The reader forgets the open elements, the namespace
    /// bindings, the counters and the current event, so it behaves like a new reader over <paramref name="part"/>.
    /// A conversion that reads several parts uses one reader, because a new reader allocates about 14 KiB.
    /// </summary>
    /// <param name="part">The part to read. The caller keeps ownership of the part.</param>
    public void Rebind(XmlPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        _part = part;
        _lexer = part.Lexer;
        _scope.Truncate(0);
        _count = 0;
        _visibleDepth = 0;
        _popTo = -1;
        _unrepairedIndex = -1;
        _startPending = false;
        _inputEnded = false;
        _endNameSlot = 0;
        _endNameLength = 0;
        Kind = OoxmlEventKind.None;
        Namespace = default;
        Depth = 0;
        IsEmptyElement = false;
        IsRepaired = false;
        StrayEndTagCount = 0;
        MismatchedEndTagCount = 0;
        AutoClosedElementCount = 0;
        UnclosedAtEndCount = 0;
        SkippedUnknownNamespaceCount = 0;
        SkippedAlternateContentBranchCount = 0;
        OversizedStartTagCount = 0;
        PrefixRebindingCount = 0;
    }

    /// <summary>Gets the name of the part that the reader reads.</summary>
    public string PartPath => _part.PartPath;

    /// <summary>Gets the kind of the current event.</summary>
    public OoxmlEventKind Kind { get; private set; }

    /// <summary>Gets the namespace class of the current start or end event.</summary>
    public NsClass Namespace { get; private set; }

    /// <summary>Gets the nesting depth of the current event, counting only elements that were reported. The root element starts at depth 0.</summary>
    public int Depth { get; private set; }

    /// <summary>Gets a value indicating whether the current start event is an empty-element tag. Its end event follows.</summary>
    public bool IsEmptyElement { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the current end event closes an element that had no matching
    /// end tag at this position.
    /// </summary>
    public bool IsRepaired { get; private set; }

    /// <summary>Gets a value indicating whether the current text event came from a CDATA section.</summary>
    public bool IsCData => Kind == OoxmlEventKind.Text && _lexer.IsCData;

    /// <summary>Gets the local name of the current start or end event.</summary>
    public ReadOnlySpan<byte> LocalName => Kind switch
    {
        OoxmlEventKind.Start => _lexer.LocalName,
        OoxmlEventKind.End => _names.AsSpan(_endNameSlot * NameSlotBytes, _endNameLength),
        _ => default,
    };

    /// <summary>Gets the raw bytes of the current text event. Entities are not decoded.</summary>
    public ReadOnlySpan<byte> Text => Kind == OoxmlEventKind.Text ? _lexer.Text : default;

    /// <summary>Gets a value indicating whether the part ended inside markup.</summary>
    public bool IsTruncated => _lexer.IsTruncated;

    /// <summary>Gets a value indicating whether the part has a DOCTYPE declaration, which Office Open XML does not allow.</summary>
    public bool HasDocumentTypeDeclaration => _lexer.HasDocumentTypeDeclaration;

    /// <summary>Gets the number of end tags that matched no open element and were ignored.</summary>
    public int StrayEndTagCount { get; private set; }

    /// <summary>Gets the number of end tags that closed an outer element and so closed the elements above it.</summary>
    public int MismatchedEndTagCount { get; private set; }

    /// <summary>Gets the number of elements closed because a new paragraph, row or cell started inside them.</summary>
    public int AutoClosedElementCount { get; private set; }

    /// <summary>Gets the number of elements still open at the end of the part.</summary>
    public int UnclosedAtEndCount { get; private set; }

    /// <summary>Gets the number of elements in an unknown or unbound namespace whose subtree was skipped.</summary>
    public int SkippedUnknownNamespaceCount { get; private set; }

    /// <summary>Gets the number of <c>mc:Choice</c> and <c>mc:Fallback</c> branches that were not selected.</summary>
    public int SkippedAlternateContentBranchCount { get; private set; }

    /// <summary>Gets the number of start tags too large for their attributes to be read.</summary>
    public int OversizedStartTagCount { get; private set; }

    /// <summary>Gets the number of namespace declarations that rebound a prefix already bound to a different class.</summary>
    public int PrefixRebindingCount { get; private set; }

    /// <summary>Gets the number of repairs made to damaged nesting.</summary>
    public int RepairCount => StrayEndTagCount + MismatchedEndTagCount + AutoClosedElementCount + UnclosedAtEndCount;

    /// <summary>Advances to the next event.</summary>
    /// <returns><see langword="false"/> after the last event.</returns>
    /// <exception cref="DocSightException">
    /// The element nesting or the namespace scope exceeded its cap (<see cref="DocSightErrorKind.LimitExceeded"/>),
    /// or the part has an unsupported encoding or is damaged (<see cref="DocSightErrorKind.InvalidPackage"/>).
    /// </exception>
    public bool Read()
    {
        while (true)
        {
            if (_popTo >= 0 && _count > _popTo)
            {
                if (PopFrame())
                {
                    return true;
                }

                continue;
            }

            _popTo = -1;
            if (_startPending)
            {
                _startPending = false;
                if (ProcessStart())
                {
                    return true;
                }

                continue;
            }

            if (_inputEnded)
            {
                Kind = OoxmlEventKind.None;
                return false;
            }

            if (AdvanceLexer())
            {
                return true;
            }
        }
    }

    // Reads the next lexer token. Returns true when the token produced an event.
    private bool AdvanceLexer()
    {
        if (!_part.Read())
        {
            _inputEnded = true;
            if (_count > 0)
            {
                UnclosedAtEndCount += _count;
                _popTo = 0;
                _unrepairedIndex = -1;
            }

            return false;
        }

        switch (_lexer.Kind)
        {
            case XmlTokenKind.Text when AcceptsText():
                Kind = OoxmlEventKind.Text;
                Depth = _visibleDepth;
                return true;
            case XmlTokenKind.StartElement:
                return ProcessStart();
            case XmlTokenKind.EndElement:
                ProcessEnd();
                return false;
            default:
                return false;
        }
    }

    /// <summary>
    /// Finds an attribute of the current start element by namespace class and local name. The
    /// attribute prefix resolves through the namespace scope, so <c>w:val</c>, <c>ns0:val</c> and a
    /// Strict-namespace <c>w:val</c> all match <see cref="NsClass.W"/>.
    /// </summary>
    /// <param name="ns">The class of the attribute's namespace. <see cref="NsClass.Unbound"/> matches only an unprefixed attribute, which has no namespace.</param>
    /// <param name="localName">The local name as UTF-8.</param>
    /// <param name="rawValue">The raw value, with entities not decoded. It stays valid until the next call to <see cref="Read"/>.</param>
    /// <returns>
    /// <see langword="false"/> when the current event is not a start event, the attribute is absent,
    /// or the start tag was too large for its attributes to be read. When the tag repeats the
    /// attribute, the first occurrence wins.
    /// </returns>
    public bool TryGetAttribute(NsClass ns, ReadOnlySpan<byte> localName, out ReadOnlySpan<byte> rawValue)
    {
        if (Kind == OoxmlEventKind.Start)
        {
            XmlAttributeReader attributes = _lexer.Attributes;
            while (attributes.MoveNext())
            {
                if (!attributes.LocalName.SequenceEqual(localName))
                {
                    continue;
                }

                ReadOnlySpan<byte> prefix = attributes.Prefix;
                bool matches = prefix.IsEmpty
                    ? ns == NsClass.Unbound
                    : ns != NsClass.Unbound && _scope.Resolve(NameKey.Of(prefix)) == ns;
                if (matches)
                {
                    rawValue = attributes.RawValue;
                    return true;
                }
            }
        }

        rawValue = default;
        return false;
    }

    /// <summary>
    /// Finds a WordprocessingML attribute of the current start element. An attribute whose prefix is
    /// bound to <see cref="NsClass.W"/> wins over an unprefixed attribute of the same name, because
    /// some producers write <c>val</c> without a prefix and Word accepts it.
    /// </summary>
    /// <param name="localName">The local name as UTF-8.</param>
    /// <param name="rawValue">The raw value, valid until the next call to <see cref="Read"/>.</param>
    /// <returns><see langword="false"/> when neither form is present.</returns>
    public bool TryGetWordAttribute(ReadOnlySpan<byte> localName, out ReadOnlySpan<byte> rawValue) =>
        TryGetAttribute(NsClass.W, localName, out rawValue) || TryGetAttribute(NsClass.Unbound, localName, out rawValue);

    /// <summary>
    /// Hides the children of the element that the current start event opened. Its end event is
    /// still reported. Skipped children are checked against their end tags like any other element.
    /// </summary>
    /// <exception cref="InvalidOperationException">The current event is not a start event.</exception>
    public void SkipChildren()
    {
        if (Kind != OoxmlEventKind.Start)
        {
            throw new InvalidOperationException("SkipChildren requires the reader to be on a start event.");
        }

        if (!IsEmptyElement)
        {
            _frames[_count - 1].Flags |= FrameFlags.SkipChildren;
        }
    }

    private bool AcceptsText()
    {
        if (_count == 0)
        {
            return false;
        }

        ref readonly ElementFrame top = ref _frames[_count - 1];
        return !Has(top.Flags, (FrameFlags.Skip | FrameFlags.SkipChildren)) && top.Role != FrameRole.AlternateContent;
    }

    // Pops the top frame. Returns true when the pop produced an end event.
    private bool PopFrame()
    {
        _count--;
        ref readonly ElementFrame frame = ref _frames[_count];
        _scope.Truncate(frame.BindingMark);
        if (Has(frame.Flags, (FrameFlags.Skip | FrameFlags.Silent)))
        {
            return false;
        }

        _visibleDepth--;
        Kind = OoxmlEventKind.End;
        Namespace = frame.Ns;
        Depth = _visibleDepth;
        IsRepaired = _count != _unrepairedIndex;
        _endNameSlot = _count;
        _endNameLength = frame.NameLength;
        return true;
    }

    private void ProcessEnd()
    {
        ulong key = NameKey.Of(_lexer.Name);
        int match = _count - 1;
        while (match >= 0 && _frames[match].NameKey != key)
        {
            match--;
        }

        if (match < 0)
        {
            StrayEndTagCount++;
            return;
        }

        if (match != _count - 1)
        {
            MismatchedEndTagCount++;
        }

        _popTo = match;
        _unrepairedIndex = match;
    }

    // Handles the lexer's current start tag. Returns true when it produced a start event.
    private bool ProcessStart()
    {
        if (_count == MaxElementDepth)
        {
            throw new DocSightException(
                DocSightErrorKind.LimitExceeded,
                $"The part '{_part.PartPath}' nests elements deeper than {MaxElementDepth} levels.");
        }

        ulong key = NameKey.Of(_lexer.Name);
        int mark = _scope.Count;
        bool empty = _lexer.IsEmptyElement;

        if (_count > 0 && Has(_frames[_count - 1].Flags, (FrameFlags.Skip | FrameFlags.SkipChildren)))
        {
            Push(key, mark, NsClass.Unbound, FrameRole.Other, FrameFlags.Skip | FrameFlags.Silent, empty, copyName: false);
            return false;
        }

        int rebindingsBefore = PrefixRebindingCount;
        int oversizedBefore = OversizedStartTagCount;
        DeclareNamespaces();
        NsClass ns = _scope.Resolve(NameKey.Of(_lexer.Prefix));
        FrameRole parentRole = _count > 0 ? _frames[_count - 1].Role : FrameRole.Other;
        ChooseFrame(ns, parentRole, out FrameRole role, out FrameFlags flags);
        if (role is FrameRole.Paragraph or FrameRole.Row or FrameRole.Cell)
        {
            int closeTo = FindFrameToAutoClose(role);
            if (closeTo >= 0)
            {
                // The declarations of this start tag are made, and counted, again when the tag is processed after the close.
                _scope.Truncate(mark);
                PrefixRebindingCount = rebindingsBefore;
                OversizedStartTagCount = oversizedBefore;
                AutoClosedElementCount += _count - closeTo;
                _popTo = closeTo;
                _unrepairedIndex = -1;
                _startPending = true;
                return false;
            }
        }

        if (Has(flags, FrameFlags.Skip) && parentRole == FrameRole.AlternateContent)
        {
            SkippedAlternateContentBranchCount++;
        }

        return Push(key, mark, ns, role, flags, empty, copyName: !Has(flags, FrameFlags.Skip));
    }

    // Decides how the reader treats the current start tag, given its namespace and its parent's role.
    private void ChooseFrame(NsClass ns, FrameRole parentRole, out FrameRole role, out FrameFlags flags)
    {
        role = FrameRole.Other;
        flags = FrameFlags.Skip | FrameFlags.Silent;
        if (parentRole == FrameRole.AlternateContent)
        {
            if (ns == NsClass.MC && SelectBranch(_lexer.LocalName, ref _frames[_count - 1], out role))
            {
                flags = FrameFlags.Silent;
            }
        }
        else if (ns == NsClass.MC)
        {
            if (_lexer.LocalName.SequenceEqual("AlternateContent"u8))
            {
                role = FrameRole.AlternateContent;
                flags = FrameFlags.Silent;
            }
        }
        else if (ns is NsClass.Unbound or NsClass.Other or NsClass.Xml)
        {
            SkippedUnknownNamespaceCount++;
        }
        else
        {
            flags = FrameFlags.None;
            if (ns == NsClass.W)
            {
                role = RoleOf(_lexer.LocalName);
            }
        }
    }

    // Pushes a frame for the current start tag. Returns true when the frame is reported to the caller.
    private bool Push(ulong key, int mark, NsClass ns, FrameRole role, FrameFlags flags, bool empty, bool copyName)
    {
        ref ElementFrame frame = ref _frames[_count];
        frame.NameKey = key;
        frame.BindingMark = mark;
        frame.Ns = ns;
        frame.Role = role;
        frame.Flags = flags;
        frame.NameLength = 0;
        if (copyName)
        {
            ReadOnlySpan<byte> local = _lexer.LocalName;
            int length = Math.Min(local.Length, MaxLocalNameBytes);
            local[..length].CopyTo(_names.AsSpan(_count * NameSlotBytes, length));
            frame.NameLength = (byte)length;
        }

        _count++;
        if (empty)
        {
            _popTo = _count - 1;
            _unrepairedIndex = _count - 1;
        }

        if (Has(flags, (FrameFlags.Skip | FrameFlags.Silent)))
        {
            return false;
        }

        Kind = OoxmlEventKind.Start;
        Namespace = ns;
        Depth = _visibleDepth++;
        IsEmptyElement = empty;
        return true;
    }

    // Decides whether an mc:Choice or mc:Fallback child of mc:AlternateContent is the selected branch.
    private bool SelectBranch(ReadOnlySpan<byte> local, ref ElementFrame alternateContent, out FrameRole role)
    {
        bool isChoice = local.SequenceEqual("Choice"u8);
        role = isChoice ? FrameRole.Choice : FrameRole.Fallback;
        if (!isChoice && !local.SequenceEqual("Fallback"u8))
        {
            role = FrameRole.Other;
            return false;
        }

        if (Has(alternateContent.Flags, FrameFlags.BranchTaken) || (isChoice && !RequiresAreUnderstood()))
        {
            return false;
        }

        alternateContent.Flags |= FrameFlags.BranchTaken;
        return true;
    }

    // A missing Requires attribute counts as understood. Each prefix resolves in the scope of the Choice element.
    private bool RequiresAreUnderstood()
    {
        if (!_lexer.TryGetAttribute(default, "Requires"u8, out ReadOnlySpan<byte> requires))
        {
            return true;
        }

        while (true)
        {
            requires = requires.TrimStart(" \t\r\n"u8);
            if (requires.IsEmpty)
            {
                return true;
            }

            int end = requires.IndexOfAny(" \t\r\n"u8);
            ReadOnlySpan<byte> prefix = end < 0 ? requires : requires[..end];
            if (!NamespaceClassifier.IsUnderstood(_scope.Resolve(NameKey.Of(prefix))))
            {
                return false;
            }

            if (end < 0)
            {
                return true;
            }

            requires = requires[end..];
        }
    }

    private void DeclareNamespaces()
    {
        if (!_lexer.AttributesAvailable)
        {
            OversizedStartTagCount++;
            return;
        }

        if (_lexer.AttributeBytes.IndexOf("xmlns"u8) < 0)
        {
            return;
        }

        XmlAttributeReader attributes = _lexer.Attributes;
        while (attributes.MoveNext())
        {
            ReadOnlySpan<byte> name = attributes.Name;
            ulong prefixKey;
            if (name.SequenceEqual("xmlns"u8))
            {
                prefixKey = 0;
            }
            else if (name.StartsWith("xmlns:"u8))
            {
                prefixKey = NameKey.Of(name[6..]);
            }
            else
            {
                continue;
            }

            NsClass cls = ClassifyDeclaration(attributes.RawValue);
            NsClass previous = _scope.Resolve(prefixKey);
            if (previous != NsClass.Unbound && previous != cls)
            {
                PrefixRebindingCount++;
            }

            if (!_scope.TryAdd(prefixKey, cls))
            {
                throw new DocSightException(
                    DocSightErrorKind.LimitExceeded,
                    $"The part '{_part.PartPath}' declares more than {NamespaceScope.MaxBindings} namespace prefixes in scope at once.");
            }
        }
    }

    private static NsClass ClassifyDeclaration(ReadOnlySpan<byte> rawValue)
    {
        if (rawValue.Length > MaxNamespaceUriBytes)
        {
            return NsClass.Other;
        }

        if (!Utf8XmlText.NeedsDecoding(rawValue))
        {
            return NamespaceClassifier.FromUri(rawValue);
        }

        Span<byte> decoded = stackalloc byte[MaxNamespaceUriBytes];
        int length = Utf8XmlText.Decode(rawValue, decoded);
        return NamespaceClassifier.FromUri(decoded[..length]);
    }

    private static FrameRole RoleOf(ReadOnlySpan<byte> local)
    {
        if (local.SequenceEqual("p"u8))
        {
            return FrameRole.Paragraph;
        }

        if (local.SequenceEqual("tbl"u8))
        {
            return FrameRole.Table;
        }

        if (local.SequenceEqual("tr"u8))
        {
            return FrameRole.Row;
        }

        if (local.SequenceEqual("tc"u8))
        {
            return FrameRole.Cell;
        }

        return local.SequenceEqual("body"u8) || local.SequenceEqual("txbxContent"u8) || local.SequenceEqual("footnote"u8)
            || local.SequenceEqual("endnote"u8) || local.SequenceEqual("hdr"u8) || local.SequenceEqual("ftr"u8)
            || local.SequenceEqual("comment"u8) || local.SequenceEqual("docPart"u8)
            ? FrameRole.Barrier
            : FrameRole.Other;
    }

    // A new paragraph, row or cell closes the open one of the same kind in the same story.
    // Returns the index of the frame that the close stops at (that frame is closed too), or -1.
    private int FindFrameToAutoClose(FrameRole starting) => starting switch
    {
        FrameRole.Paragraph => FindOpenFrame(FrameRole.Paragraph, StopMask(FrameRole.Cell, FrameRole.Barrier, FrameRole.Table, FrameRole.Row)),
        FrameRole.Row => FindOpenFrame(FrameRole.Row, StopMask(FrameRole.Table, FrameRole.Barrier)),
        FrameRole.Cell => FindOpenFrame(FrameRole.Cell, StopMask(FrameRole.Row, FrameRole.Table, FrameRole.Barrier)),
        _ => -1,
    };

    private static uint StopMask(params ReadOnlySpan<FrameRole> roles)
    {
        uint mask = 0;
        foreach (FrameRole role in roles)
        {
            mask |= 1u << (int)role;
        }

        return mask;
    }

    private int FindOpenFrame(FrameRole target, uint stopMask)
    {
        for (int i = _count - 1; i >= 0; i--)
        {
            FrameRole role = _frames[i].Role;
            if (role == target)
            {
                return i;
            }

            if ((stopMask & (1u << (int)role)) != 0)
            {
                return -1;
            }
        }

        return -1;
    }

    private static bool Has(FrameFlags flags, FrameFlags mask) => (flags & mask) != FrameFlags.None;

    [Flags]
    private enum FrameFlags : byte
    {
        None = 0,

        // The frame is inside skipped content: it is checked against end tags and reports nothing.
        Skip = 1,

        // The frame reports no start or end event (mc wrappers).
        Silent = 2,

        // An mc:AlternateContent frame whose branch was chosen.
        BranchTaken = 4,

        // The caller asked to skip the children but wants the frame's own end event.
        SkipChildren = 8,
    }

    private enum FrameRole : byte
    {
        Other,
        Paragraph,
        Table,
        Row,
        Cell,

        // The root of a story: a paragraph, row or cell cannot close an element beyond it.
        Barrier,
        AlternateContent,
        Choice,
        Fallback,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ElementFrame
    {
        // Lexical key of the qualified name, used to match end tags.
        public ulong NameKey;

        // The number of namespace bindings before this element declared its own.
        public int BindingMark;

        public NsClass Ns;
        public FrameRole Role;
        public FrameFlags Flags;
        public byte NameLength;
    }
}
