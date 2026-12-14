using System.Runtime.InteropServices;
using PptSight.Internal.Package;
using Sight.Common.Xml;

namespace PptSight.Internal.Xml;

/// <summary>
/// Reads an XML part as a stream of namespace-resolved events: element start, element end and
/// text. The reader keeps its own element stack and namespace scope, repairs damaged nesting, and
/// hides content that PptSight does not read.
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
/// <c>mc:Choice</c> and <c>mc:Fallback</c> elements themselves, the branches that are not selected, and text outside
/// the root element or directly inside <c>mc:AlternateContent</c>. The first <c>mc:Choice</c> whose <c>Requires</c>
/// prefixes all name an understood namespace wins, else the <c>mc:Fallback</c>; the children of the selected branch
/// appear in place of the wrapper, and never both branches.
/// </para>
/// <para>
/// Repairs: an end tag that closes an outer element also closes every open element above it. An end
/// tag that closes nothing is ignored. Each closed element yields an <see cref="OoxmlEventKind.End"/> event with
/// <see cref="IsRepaired"/> set. The reader allocates nothing per element.
/// </para>
/// <para>
/// Spans that the reader returns stay valid until the next call to <see cref="Read"/>. The reader
/// does not own the part.
/// </para>
/// </remarks>
internal sealed class OoxmlReader
{
    /// <summary>The default for the deepest element nesting.</summary>
    public const int DefaultMaxElementDepth = 256;

    // The local name of an element is kept for its end event. Known PresentationML names are
    // shorter than this; a longer name is cut in the end event only.
    private const int NameSlotBytes = 32;
    private const int MaxLocalNameBytes = NameSlotBytes - 1;

    private const int InitialDepth = 32;

    private readonly int _maxElementDepth;
    private XmlPart _part;
    private XmlLexer _lexer;

    // Both arrays start small and double up to the depth cap. Most parts nest far less than the cap.
    private ElementFrame[] _frames = new ElementFrame[InitialDepth];
    private byte[] _names = new byte[InitialDepth * NameSlotBytes];
    private readonly NamespaceScope _scope = new();

    private int _count;
    private int _visibleDepth;
    private int _popTo = -1;
    private int _unrepairedIndex = -1;
    private bool _inputEnded;

    private int _endNameSlot;
    private int _endNameLength;

    /// <summary>Creates a reader that is not bound to a part. Call <see cref="Rebind"/> before the first <see cref="Read"/>.</summary>
    /// <param name="maxElementDepth">The deepest element nesting. A start tag beyond it throws <see cref="PptSightErrorKind.LimitExceeded"/>.</param>
    public OoxmlReader(int maxElementDepth = DefaultMaxElementDepth)
    {
        _maxElementDepth = maxElementDepth;
        _part = null!;
        _lexer = null!;
    }

    /// <summary>
    /// Starts reading a part. The reader forgets the open elements, the namespace bindings, the counters and the current event.
    /// A conversion reads several parts with one reader, so that the element stack and the namespace scope grow once.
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
        _inputEnded = false;
        _endNameSlot = 0;
        _endNameLength = 0;
        Kind = OoxmlEventKind.None;
        Namespace = default;
        Depth = 0;
        IsEmptyElement = false;
        IsRepaired = false;
        UnclosedAtEndCount = 0;
        OversizedStartTagCount = 0;
    }

    public string PartPath => _part.PartPath;

    public OoxmlEventKind Kind { get; private set; }

    public NsClass Namespace { get; private set; }

    /// <summary>Gets the nesting depth of the current event, counting only elements that were reported. The root element starts at depth 0.</summary>
    public int Depth { get; private set; }

    /// <summary>Gets a value indicating whether the current start event is an empty-element tag. Its end event follows.</summary>
    public bool IsEmptyElement { get; private set; }

    /// <summary>Gets a value indicating whether the current end event closes an element that had no matching end tag at this position.</summary>
    public bool IsRepaired { get; private set; }

    /// <summary>Gets a value indicating whether the current text event came from a CDATA section.</summary>
    public bool IsCData => Kind == OoxmlEventKind.Text && _lexer.IsCData;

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

    /// <summary>Gets the number of elements still open at the end of the part.</summary>
    public int UnclosedAtEndCount { get; private set; }

    /// <summary>Gets the number of start tags too large for their attributes to be read.</summary>
    public int OversizedStartTagCount { get; private set; }

    /// <summary>Advances to the next event.</summary>
    /// <returns><see langword="false"/> after the last event.</returns>
    /// <exception cref="PptSightException">
    /// The element nesting or the namespace scope exceeded its cap (<see cref="PptSightErrorKind.LimitExceeded"/>),
    /// or the part has an unsupported encoding or is damaged (<see cref="PptSightErrorKind.InvalidPackage"/>).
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
            if (_inputEnded)
            {
                Kind = OoxmlEventKind.None;
                return false;
            }

            if (_count > 0 && Has(_frames[_count - 1].Flags, FrameFlags.Skip | FrameFlags.SkipChildren))
            {
                ReadSkippedContent();
                continue;
            }

            if (AdvanceLexer())
            {
                return true;
            }
        }
    }

    /// <summary>
    /// Finds an attribute of the current start element by namespace class and local name. The
    /// attribute prefix resolves through the namespace scope, so <c>r:id</c>, <c>ns0:id</c> and a
    /// Strict-namespace <c>r:id</c> all match <see cref="NsClass.R"/>.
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
        return !Has(top.Flags, FrameFlags.Skip | FrameFlags.SkipChildren) && !top.IsAlternateContent;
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

    // Reads the lexer tokens of content that the caller does not see: the children of an element whose children are skipped, and an element
    // in a namespace that the reader does not read, with its subtree. It does what
    // AdvanceLexer, ProcessStart, ProcessEnd and PopFrame do for such content, with one frame push for each start tag that has content and one
    // pop for each end tag that closes skipped elements. It returns when the skipped content ends, when an end tag closes an element that is not
    // skipped (the general path reports it as a repaired or a normal end event), and when the input ends.
    private void ReadSkippedContent()
    {
        XmlLexer lexer = _lexer;
        while (lexer.Read())
        {
            if (lexer.Kind == XmlTokenKind.StartElement)
            {
                if (_count == _maxElementDepth)
                {
                    throw new PptSightException(
                        PptSightErrorKind.LimitExceeded,
                        $"The part '{_part.PartPath}' nests elements deeper than {_maxElementDepth} levels.");
                }

                if (!lexer.IsEmptyElement)
                {
                    PushSkipped(NameKey.Of(lexer.Name));
                }
            }
            else if (lexer.Kind == XmlTokenKind.EndElement)
            {
                ulong key = NameKey.Of(lexer.Name);
                int match = _count - 1;
                while (match >= 0 && _frames[match].NameKey != key)
                {
                    match--;
                }

                if (match < 0)
                {
                    continue;
                }

                if (!Has(_frames[match].Flags, FrameFlags.Skip))
                {
                    _popTo = match;
                    _unrepairedIndex = match;
                    return;
                }

                // Every frame above a skipped frame is skipped too, so the pops are silent. A skipped frame that the general path pushed can hold
                // namespace bindings, and the content below it is no longer skipped when the frame under it is not.
                _scope.Truncate(_frames[match].BindingMark);
                _count = match;
                if (_count == 0 || !Has(_frames[_count - 1].Flags, FrameFlags.Skip | FrameFlags.SkipChildren))
                {
                    return;
                }
            }
        }

        _inputEnded = true;
        UnclosedAtEndCount += _count;
        _popTo = 0;
        _unrepairedIndex = -1;
    }

    private void PushSkipped(ulong key)
    {
        if (_count == _frames.Length)
        {
            int length = Math.Min(_maxElementDepth, _frames.Length * 2);
            Array.Resize(ref _frames, length);
            Array.Resize(ref _names, length * NameSlotBytes);
        }

        ref ElementFrame frame = ref _frames[_count++];
        frame.NameKey = key;
        frame.BindingMark = _scope.Count;
        frame.Ns = NsClass.Unbound;
        frame.IsAlternateContent = false;
        frame.Flags = FrameFlags.Skip | FrameFlags.Silent;
        frame.NameLength = 0;
    }

    // Pops the top frame. Returns true when the pop produced an end event.
    private bool PopFrame()
    {
        _count--;
        ref readonly ElementFrame frame = ref _frames[_count];
        _scope.Truncate(frame.BindingMark);
        if (Has(frame.Flags, FrameFlags.Skip | FrameFlags.Silent))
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
            return;
        }

        _popTo = match;
        _unrepairedIndex = match;
    }

    // Handles the lexer's current start tag. Returns true when it produced a start event.
    private bool ProcessStart()
    {
        if (_count == _maxElementDepth)
        {
            throw new PptSightException(
                PptSightErrorKind.LimitExceeded,
                $"The part '{_part.PartPath}' nests elements deeper than {_maxElementDepth} levels.");
        }

        ulong key = NameKey.Of(_lexer.Name);
        int mark = _scope.Count;
        bool empty = _lexer.IsEmptyElement;

        if (_count > 0 && Has(_frames[_count - 1].Flags, FrameFlags.Skip | FrameFlags.SkipChildren))
        {
            return Push(key, mark, NsClass.Unbound, alternateContent: false, FrameFlags.Skip | FrameFlags.Silent, empty, copyName: false);
        }

        DeclareNamespaces();
        NsClass ns = _scope.Resolve(NameKey.Of(_lexer.Prefix));
        bool parentIsAlternateContent = _count > 0 && _frames[_count - 1].IsAlternateContent;
        ChooseFrame(ns, parentIsAlternateContent, out bool alternateContent, out FrameFlags flags);
        return Push(key, mark, ns, alternateContent, flags, empty, copyName: !Has(flags, FrameFlags.Skip));
    }

    // Decides how the reader treats the current start tag, given its namespace and whether its parent is mc:AlternateContent.
    private void ChooseFrame(NsClass ns, bool parentIsAlternateContent, out bool alternateContent, out FrameFlags flags)
    {
        alternateContent = false;
        flags = FrameFlags.Skip | FrameFlags.Silent;
        if (parentIsAlternateContent)
        {
            if (ns == NsClass.MC && SelectBranch(_lexer.LocalName, ref _frames[_count - 1]))
            {
                flags = FrameFlags.Silent;
            }
        }
        else if (ns == NsClass.MC)
        {
            if (_lexer.LocalName.SequenceEqual("AlternateContent"u8))
            {
                alternateContent = true;
                flags = FrameFlags.Silent;
            }
        }
        else if (ns is not (NsClass.Unbound or NsClass.Other or NsClass.Xml))
        {
            flags = FrameFlags.None;
        }
    }

    // Pushes a frame for the current start tag. Returns true when the frame is reported to the caller.
    private bool Push(ulong key, int mark, NsClass ns, bool alternateContent, FrameFlags flags, bool empty, bool copyName)
    {
        if (_count == _frames.Length)
        {
            // The caller checked _count against the depth cap, so the doubled size never passes it.
            int length = Math.Min(_maxElementDepth, _frames.Length * 2);
            Array.Resize(ref _frames, length);
            Array.Resize(ref _names, length * NameSlotBytes);
        }

        ref ElementFrame frame = ref _frames[_count];
        frame.NameKey = key;
        frame.BindingMark = mark;
        frame.Ns = ns;
        frame.IsAlternateContent = alternateContent;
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

        if (Has(flags, FrameFlags.Skip | FrameFlags.Silent))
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
    private bool SelectBranch(ReadOnlySpan<byte> local, ref ElementFrame alternateContent)
    {
        bool isChoice = local.SequenceEqual("Choice"u8);
        if (!isChoice && !local.SequenceEqual("Fallback"u8))
        {
            return false;
        }

        if (Has(alternateContent.Flags, FrameFlags.BranchTaken) || (isChoice && !RequiresAreUnderstood()))
        {
            return false;
        }

        alternateContent.Flags |= FrameFlags.BranchTaken;
        return true;
    }

    // A missing Requires attribute counts as understood. Each prefix resolves in the scope of the Choice element: ProcessStart binds
    // the namespaces that the Choice declares before it asks for the branch.
    private bool RequiresAreUnderstood()
    {
        if (!_lexer.TryGetAttribute(default, "Requires"u8, out ReadOnlySpan<byte> requires))
        {
            return true;
        }

        // A prefix can be spelled with character references, as in Requires="&#112;".
        requires = OoxmlValues.Decoded(requires);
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

            NsClass cls = NamespaceClassifier.FromRawValue(attributes.RawValue);
            if (!_scope.TryAdd(prefixKey, cls))
            {
                throw new PptSightException(
                    PptSightErrorKind.LimitExceeded,
                    $"The part '{_part.PartPath}' declares more than {NamespaceScope.MaxBindings} namespace prefixes in scope at once.");
            }
        }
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

    [StructLayout(LayoutKind.Sequential)]
    private struct ElementFrame
    {
        // Lexical key of the qualified name, used to match end tags.
        public ulong NameKey;

        // The number of namespace bindings before this element declared its own.
        public int BindingMark;

        public NsClass Ns;
        public bool IsAlternateContent;
        public FrameFlags Flags;
        public byte NameLength;
    }
}
