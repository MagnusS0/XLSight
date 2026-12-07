using System.Runtime.InteropServices;
using System.Text;
using DocSight.Internal.Markdown;
using DocSight.Internal.Package;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

// Fields, links, content controls, check boxes, bookmark anchors and deleted table rows.
internal sealed partial class BodyReader
{
    // Set on the row element, so that the end of the row undoes the deletion (MD-SPC-04).
    private const byte FlagRowDeleted = 32;

    private readonly FieldStack _fields = new();
    private readonly ControlState[] _controls = new ControlState[OoxmlReader.MaxElementDepth + 1];
    private readonly int[] _rowDepths = new int[OoxmlReader.MaxElementDepth + 1];
    private readonly StringBuilder? _tocOurs;
    private readonly StringBuilder? _tocAnydoc;
    private readonly StringBuilder? _checkboxGlyph;

    private byte[] _destination;
    private int _controlTop;
    private int _rowTop;

    // How many enclosing constructs hide the text they contain. Each one counts separately because each reports a different rule.
    private int _placeholderDepth;
    private int _checkboxDepth;
    private int _deletedRows;

    // Table of contents (MD-SPC-07): the fields and content controls that are open, and the page numbers inside them that are dropped.
    private int _tocDepth;
    private int _pageRefDepth;
    private bool _tocDropped;

    // A link that a HYPERLINK field opened is open in the paragraph buffer.
    private bool _fieldLinkOpen;

    private int _legacyChecked = -1;
    private bool _legacyDefault;

    private bool LinkAllowed() =>
        !_buffer.LinkOpen && _tocDepth == 0 && _placeholderDepth == 0 && _checkboxDepth == 0 && _deletedRows == 0 && _pageRefDepth == 0 && !_fields.InInstruction;

    // ---- Links ----

    private void BeginHyperlink(int depth)
    {
        if (!LinkAllowed() || !TryBuildHyperlinkDestination(out int length, out InlineFlags flags))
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

    private bool OpenLink(ReadOnlySpan<byte> destination, InlineFlags flags)
    {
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

    private void CloseLink()
    {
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
        if (type.SequenceEqual("begin"u8))
        {
            _fields.Begin(_paragraphSerial);
        }
        else if (type.SequenceEqual("separate"u8))
        {
            OnSeparate();
        }
        else if (type.SequenceEqual("end"u8))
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
            case FieldKind.Toc:
                _tocDepth++;
                _fields.MarkToc();
                break;
            case FieldKind.PageRef when _tocDepth > 0:
                // Inside a table of contents the page number is not part of the entry (MD-SPC-07).
                _pageRefDepth++;
                _fields.MarkPageRefSuppressed();
                break;
        }
    }

    private void OpenFieldLink()
    {
        if (_fields.TopInstructionIsCut || !LinkAllowed()
            || !HyperlinkInstruction.TryParse(_fields.TopInstruction, _destination, out int length, out bool isInternal))
        {
            return;
        }

        InlineFlags flags = InlineFlags.FromField | (isInternal ? InlineFlags.InternalLink : InlineFlags.None);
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

        _tocDepth -= end.Tocs;
        _pageRefDepth -= end.PageRefs;
    }

    private void BeginSimpleField(int depth)
    {
        _fields.Begin(_paragraphSerial);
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
            if (_placeholderDepth == 0 && _deletedRows == 0 && _checkboxDepth == 0 && _pageRefDepth == 0 && !_fields.InInstruction)
            {
                control.CheckboxShown = true;
                _checkboxGlyph?.Clear();
                if (content == Mode.Inline)
                {
                    EmitCheckbox(control.Checked);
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

        if (control.IsToc)
        {
            _tocDepth++;
            flags |= FlagToc;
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
            _checkboxDepth--;
            _pendingCheckbox = -1;
            ReportCheckbox(in _controls[_controlTop - 1]);
        }

        if ((flags & FlagPlaceholder) != 0)
        {
            _placeholderDepth--;
        }

        if ((flags & FlagToc) != 0)
        {
            _tocDepth--;
        }
    }

    // anydoc writes the glyph of the control as text. DocSight writes the state (MD-SPC-03).
    private void ReportCheckbox(in ControlState control)
    {
        if (_recorder is null || !control.CheckboxShown)
        {
            return;
        }

        string glyph = _checkboxGlyph!.ToString().Trim();
        _checkboxGlyph.Clear();
        string state = control.Checked ? "[x]" : "[ ]";
        if (glyph.Length == 0)
        {
            _recorder.Added("MD-SPC-03", Encoding.UTF8.GetBytes(state));
        }
        else
        {
            _recorder.Replaced("MD-SPC-03", glyph, state);
        }
    }

    private void EmitCheckbox(bool isChecked)
    {
        while (!_buffer.AppendCheckbox(isChecked))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }

        if (_recorder is not null)
        {
            _paragraphVisible = true;
            _recorder.VisibleText();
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
        if (_run.IsHidden || _placeholderDepth > 0 || _deletedRows > 0 || _checkboxDepth > 0 || _pageRefDepth > 0 || _fields.InInstructionBelowTop)
        {
            return;
        }

        bool isChecked = _legacyChecked >= 0 ? _legacyChecked == 1 : _legacyDefault;
        EmitCheckbox(isChecked);
        _recorder?.Added("MD-SPC-03", isChecked ? "[x]"u8 : "[ ]"u8);
    }

    // ---- Bookmarks (MD-LNK-04) ----

    private void AddAnchor(bool inParagraph)
    {
        if (!_reader.TryGetWordAttribute("name"u8, out ReadOnlySpan<byte> raw))
        {
            return;
        }

        ReadOnlySpan<byte> name = _cleaner.Clean(raw, isCData: false);
        if (name.IsEmpty || name.SequenceEqual("_GoBack"u8) || name.StartsWith("_Toc"u8))
        {
            return;
        }

        // An anchor in text that is not shown is dropped with the text.
        if (_placeholderDepth > 0 || _checkboxDepth > 0 || _deletedRows > 0 || _pageRefDepth > 0 || _fields.InInstruction)
        {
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

    // ---- Table rows (MD-SPC-04) ----

    // The row has a tracked deletion: the accepted view has no such row, so its text is not shown.
    private void MarkRowDeleted()
    {
        int row = _rowDepths[_rowTop - 1];
        if ((_depthFlags[row] & FlagRowDeleted) == 0)
        {
            _depthFlags[row] |= FlagRowDeleted;
            _deletedRows++;
        }
    }

    private void EndRow(int depth)
    {
        _rowTop--;
        if ((_depthFlags[depth] & FlagRowDeleted) != 0)
        {
            _deletedRows--;
        }
    }

    [StructLayout(LayoutKind.Auto)]
    private struct ControlState
    {
        public bool Placeholder;
        public bool HasCheckbox;
        public bool Checked;
        public bool IsToc;
        public bool CheckboxShown;
    }
}
