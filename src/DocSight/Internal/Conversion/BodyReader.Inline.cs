using System.Runtime.InteropServices;
using System.Text;
using DocSight.Internal.Markdown;
using DocSight.Internal.Package;
using DocSight.Internal.Xml;
using static DocSight.Internal.Xml.Utf8WhiteSpace;

namespace DocSight.Internal.Conversion;

internal sealed partial class BodyReader
{

    private readonly FieldStack _fields = new();
    private readonly ControlState[] _controls = new ControlState[OoxmlReader.MaxElementDepth + 1];

    private byte[] _destination;
    private int _controlTop;

    // How many enclosing check box controls hide the text they contain.
    private int _checkboxDepth;

    // The marker that the open w14:checkbox control wrote, the control, and the hidden content of the control. The marker starts with the
    // w14:checked state. The glyph decides the state before the buffer writes the marker out (MD-SPC-03).
    private int _checkboxItem = -1;
    private int _checkboxControl;
    private int _glyphCount;
    private int _glyphCode;

    // The number of open content controls that show placeholder text (MD-SPC-02).
    private int _placeholderDepth;

    // A link that a HYPERLINK field opened is open in the paragraph buffer.
    private bool _fieldLinkOpen;

    // The bookmark names that links have named, and the names that the reader has passed (MD-LNK-04). It belongs to the conversion, so every part shares it,
    // and it is created at the first bookmark or link. The probe never touches it.
    private LinkTargetTable? _linkTargets;
    private readonly int _maxLinkTargets;

    private int _legacyChecked = -1;
    private bool _legacyDefault;

    private bool LinkAllowed() =>
        !_buffer.LinkOpen && _hiddenStories == 0 && _checkboxDepth == 0 && _deletedRows == 0 && !_fields.InInstruction;

    // ---- Links ----

    private void BeginHyperlink(int depth)
    {
        if (!LinkAllowed() || !TryBuildHyperlinkDestination(out int length, out InlineFlags flags))
        {
            return;
        }

        // A probe opens an external link, because an empty one writes its destination, and that makes the note visible (MD-NOTE-02).
        // An internal link writes nothing without text, and the probe must not read the link targets.
        if ((_probe && (flags & InlineFlags.InternalLink) != InlineFlags.None) || !IsUsableDestination(length, flags))
        {
            return;
        }

        if (OpenLink(_destination.AsSpan(0, length), flags))
        {
            _depthFlags[depth] |= FlagLink;
        }
    }

    // A relationship gives the target, and w:anchor gives the fragment. Both together give target#fragment (MD-LNK-06).
    private bool TryBuildHyperlinkDestination(out int length, out InlineFlags flags)
    {
        length = 0;
        flags = InlineFlags.None;
        ReadOnlySpan<byte> target = default;
        if (_reader.TryGetAttribute(NsClass.R, "id"u8, out ReadOnlySpan<byte> id) && _relationships.TryGet(id, out Relationship relationship))
        {
            target = relationship.Target;
        }

        ReadOnlySpan<byte> anchor = default;
        if (_reader.TryGetWordAttribute("anchor"u8, out ReadOnlySpan<byte> rawAnchor))
        {
            anchor = _cleaner.Clean(rawAnchor, isCData: false);
        }

        int total = target.Length + (anchor.IsEmpty ? 0 : anchor.Length + 1);
        if (total == 0 || total > InlineBuffer.MaxDestinationBytes)
        {
            return false;
        }

        target.CopyTo(_destination);
        length = target.Length;
        if (!anchor.IsEmpty)
        {
            _destination[length++] = (byte)'#';
            anchor.CopyTo(_destination.AsSpan(length));
            length += anchor.Length;
        }

        // A destination that starts with # is a bookmark name (MD-LNK-04).
        if (_destination[0] == (byte)'#')
        {
            if (length == 1)
            {
                return false;
            }

            _destination.AsSpan(1, length - 1).CopyTo(_destination);
            length--;
            flags = InlineFlags.InternalLink;
        }

        return true;
    }

    // A destination with the scheme javascript, vbscript or data is not a link: the link text stays as text (MD-LNK-03).
    private bool IsUsableDestination(int length, InlineFlags flags)
    {
        if ((flags & InlineFlags.InternalLink) != InlineFlags.None)
        {
            // The reader has passed the bookmark without an anchor, so the link has no target and its text stays as text (MD-LNK-04).
            if (_linkTargets is not null && _linkTargets.IsPassed(_destination.AsSpan(0, length)))
            {
                return false;
            }

            return true;
        }

        if (LinkDestination.IsUsable(_destination.AsSpan(0, length), isImage: false))
        {
            return true;
        }

        return false;
    }

    private bool OpenLink(ReadOnlySpan<byte> destination, InlineFlags flags)
    {
        AppendHeadingLabelBeforeLink();

        // The second attempt follows a piece that made room. A destination always fits an empty buffer.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (_buffer.AppendLinkStart(destination, flags))
            {
                return true;
            }

            if (!Overflow(itemCapReached: true))
            {
                return false;
            }
        }

        return false;
    }

    // The end of an internal link that showed text names its bookmark (MD-LNK-04). The probe names nothing.
    // A link in a code paragraph writes no link, so it names nothing.
    private void MarkLinkTarget(InlineBuffer buffer, in ParagraphContext paragraph)
    {
        if (_probe || !buffer.TryGetOpenInternalLinkName(out ReadOnlySpan<byte> name) || BlockStyleOf(in paragraph) == BlockStyle.Code)
        {
            return;
        }

        (_linkTargets ??= new LinkTargetTable(_maxLinkTargets)).MarkLinked(name);
    }

    private void CloseLink()
    {
        MarkLinkTarget(_buffer, in _para);
        while (!_buffer.AppendLinkEnd())
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    // ---- Fields (MD-SPC-05) ----

    private void ApplyFieldChar()
    {
        _reader.TryGetWordAttribute("fldCharType"u8, out ReadOnlySpan<byte> type);
        if (OoxmlValues.IsToken(type, "begin"u8))
        {
            _fields.Begin(_para.Serial);
        }
        else if (OoxmlValues.IsToken(type, "separate"u8))
        {
            OnSeparate();
        }
        else if (OoxmlValues.IsToken(type, "end"u8))
        {
            OnFieldEnd(_fields.End());
        }
    }

    private void OnSeparate()
    {
        switch (_fields.Separate())
        {
            case FieldKind.Hyperlink:
                OpenFieldLink();
                break;
        }
    }

    private void OpenFieldLink()
    {
        if (_probe || _fields.TopInstructionIsCut || !LinkAllowed()
            || !HyperlinkInstruction.TryParse(_fields.TopInstruction, _destination, out int length, out bool isInternal))
        {
            return;
        }

        InlineFlags flags = InlineFlags.FromField | (isInternal ? InlineFlags.InternalLink : InlineFlags.None);
        if (!IsUsableDestination(length, flags))
        {
            return;
        }

        if (OpenLink(_destination.AsSpan(0, length), flags))
        {
            _fields.MarkLinkOpened();
            _fieldLinkOpen = true;
        }
    }

    private void OnFieldEnd(FieldStack.FieldEnd end)
    {
        if (end.Links > 0 && _fieldLinkOpen)
        {
            CloseLink();
            _fieldLinkOpen = false;
        }
    }

    private void BeginSimpleField(int depth)
    {
        _fields.Begin(_para.Serial);
        _fieldIndexes[depth] = _fields.Count - 1;
        if (_reader.TryGetWordAttribute("instr"u8, out ReadOnlySpan<byte> instruction))
        {
            _fields.AppendInstruction(_cleaner.Clean(instruction, isCData: false));
        }

        OnSeparate();
    }

    private void EndSimpleField(int depth) => OnFieldEnd(_fields.PopTo(_fieldIndexes[depth]));

    // ---- Content controls (MD-SPC-02, MD-SPC-03, MD-SPC-07) ----

    // The start of sdtContent: sdtPr has been read, so the control knows what its content is.
    private Mode StartControlContent(int depth)
    {
        ref ControlState control = ref _controls[_controlTop - 1];
        Mode content = _contentModes[depth - 1];
        byte flags = 0;
        if (control.HasCheckbox)
        {
            if (_hiddenStories == 0 && _deletedRows == 0 && _checkboxDepth == 0 && !_fields.InInstruction)
            {
                _checkboxControl = _controlTop - 1;
                _glyphCount = 0;
                _glyphCode = 0;
                if (content == Mode.Inline)
                {
                    EmitControlCheckbox(control.Checked);
                }
                else if (content == Mode.Blocks)
                {
                    _pendingCheckbox = control.Checked ? 1 : 0;
                }
            }

            _checkboxDepth++;
            flags |= FlagCheckbox;
        }

        if (control.Placeholder)
        {
            _placeholderDepth++;
            flags |= FlagPlaceholder;
        }

        _depthFlags[depth] |= flags;
        return content;
    }

    // Undoes what an element did when it started: a link, a hidden control, a table of contents.
    private void EndFlaggedElement(byte flags)
    {
        if ((flags & FlagLink) != 0)
        {
            CloseLink();
        }

        if ((flags & FlagCheckbox) != 0)
        {
            ResolveCheckboxGlyph();
            _checkboxDepth--;
            _pendingCheckbox = -1;
        }

        if ((flags & FlagPlaceholder) != 0 && --_placeholderDepth == 0)
        {
            ClosePlaceholderMarker();
        }
    }

    // ---- Placeholder markers (MD-SPC-02) ----

    // Writes the start marker before the first visible text of a placeholder in this paragraph. The pair stays inside one paragraph buffer, so it
    // never crosses a block: the paragraph end and the start of a story close it.
    private void OpenPlaceholderMarker(ReadOnlySpan<byte> text)
    {
        if (_placeholderDepth > 0 && !_para.PlaceholderOpen && HasNonWhiteSpace(text) && _buffer.AppendMarker(AnchorKind.PlaceholderStart))
        {
            _para.PlaceholderOpen = true;
        }
    }

    private void ClosePlaceholderMarker()
    {
        if (_para.PlaceholderOpen)
        {
            _buffer.AppendMarker(AnchorKind.PlaceholderEnd);
            _para.PlaceholderOpen = false;
        }
    }

    // Writes the marker of a w14:checkbox control and keeps its item, so that the glyph can still change the state.
    private void EmitControlCheckbox(bool isChecked)
    {
        EmitCheckbox(isChecked);
        _checkboxItem = _probe ? -1 : _buffer.ItemCount - 1;
    }

    // Counts the characters of the hidden content of a check box. Counting stops at two, because only a single character is a glyph.
    private void CountGlyph(ReadOnlySpan<byte> text)
    {
        while (_glyphCount < 2 && !text.IsEmpty)
        {
            Rune.DecodeFromUtf8(text, out Rune rune, out int consumed);
            _glyphCode = rune.Value;
            _glyphCount++;
            text = text[consumed..];
        }
    }

    // Word shows the glyph of the control. A glyph that equals the declared (or default) symbol of one state decides the state, even when
    // w14:checked disagrees. Any other content keeps the w14:checked state (MD-SPC-03). The marker must still be in the buffer.
    private void ResolveCheckboxGlyph()
    {
        int item = _checkboxItem;
        _checkboxItem = -1;
        if (item < 0 || _glyphCount != 1)
        {
            return;
        }

        ref ControlState control = ref _controls[_checkboxControl];
        int checkedGlyph = control.CheckedGlyph != 0 ? control.CheckedGlyph : 0x2612;
        int uncheckedGlyph = control.UncheckedGlyph != 0 ? control.UncheckedGlyph : 0x2610;
        if (checkedGlyph == uncheckedGlyph || (_glyphCode != checkedGlyph && _glyphCode != uncheckedGlyph))
        {
            return;
        }

        bool isChecked = _glyphCode == checkedGlyph;
        if (_buffer.SetCheckbox(item, isChecked))
        {
            control.Checked = isChecked;
        }
    }

    private void EmitCheckbox(bool isChecked)
    {
        if (_probe)
        {
            _probeContent = true;
            return;
        }

        AppendPendingHeadingLabel();
        while (!_buffer.AppendCheckbox(isChecked))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }

    }

    private void ApplyLegacyCheckboxProperty(ReadOnlySpan<byte> local)
    {
        _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> value);
        if (Is(local, "checked"u8))
        {
            _legacyChecked = OoxmlValues.IsOn(value) ? 1 : 0;
        }
        else if (Is(local, "default"u8))
        {
            _legacyDefault = OoxmlValues.IsOn(value);
        }
    }

    // A form-field check box: w:checked decides, and w:default decides when w:checked is absent (MD-SPC-03).
    private void EmitLegacyCheckbox()
    {
        EnsureRun();
        if (_run.Value.IsHidden)
        {
            // A hidden check box in a link is suppressed link content (MD-LNK-03).
            _buffer.MarkLinkTextSuppressed();
            return;
        }

        if (_hiddenStories > 0 || _deletedRows > 0 || _checkboxDepth > 0 || _fields.InInstructionBelowTop)
        {
            return;
        }

        bool isChecked = _legacyChecked >= 0 ? _legacyChecked == 1 : _legacyDefault;
        EmitCheckbox(isChecked);
    }

    // ---- Bookmarks (MD-LNK-04) ----

    private void AddAnchor(bool inParagraph)
    {
        if (!_reader.TryGetWordAttribute("name"u8, out ReadOnlySpan<byte> raw))
        {
            return;
        }

        ReadOnlySpan<byte> name = _cleaner.Clean(raw, isCData: false);
        if (name.IsEmpty)
        {
            return;
        }

        // An anchor in text that is not shown is dropped with the text. A probe keeps no anchors and passes no name.
        if (_probe || _hiddenStories > 0 || _checkboxDepth > 0 || _deletedRows > 0 || _fields.InInstruction)
        {
            return;
        }

        // The anchor is written only when a link that showed text has named the bookmark. Otherwise the reader has passed the name, and a later link
        // to it is text (MD-LNK-04). The decision depends on the read order only.
        LinkTargetTable targets = _linkTargets ??= new LinkTargetTable(_maxLinkTargets);
        if (!targets.IsLinked(name))
        {
            targets.MarkPassed(name);
            return;
        }

        if (inParagraph)
        {
            _buffer.AppendAnchor(name);
        }
        else
        {
            _pendingAnchors.Add(name);
        }
    }

    [StructLayout(LayoutKind.Auto)]
    private struct ControlState
    {
        public bool Placeholder;
        public bool HasCheckbox;
        public bool Checked;

        // The w14:val of a declared state as a code point. Zero means that the state declares none, so the default symbol of Word applies.
        public int CheckedGlyph;
        public int UncheckedGlyph;
    }
}
