using DocSight.Internal.Package;
using DocSight.Internal.Xml;
using static DocSight.Internal.Xml.Utf8WhiteSpace;

namespace DocSight.Internal.Conversion;

// Footnotes and endnotes. A notes part is read twice: a probe finds the notes that show something, and a second pass writes them.
// The reference in the body gives a note its number. The second pass writes the definition of each note that has a record, in file order.
internal sealed partial class BodyReader
{
    private readonly NoteTable? _notes;

    private enum NoteRole : byte
    {
        None,

        // The probe finds out whether the note shows something.
        Classify,

        // The second pass writes the definition.
        Write,
    }

    private StoryRoot _root;

    // The reader writes nothing and keeps no state outside the note table: it probes a notes part.
    private bool _probe;

    // The probe saw text, a check box or a table cell with text in the current note.
    private bool _probeContent;

    // The note that is open, its role and, for a note that has a record, the index of the record. Its id and position are in _noteId and _noteStart.
    private NoteRole _noteRole;
    private int _noteIndex;
    private int _noteId;
    private uint _noteStart;

    // The number of note elements that the part had so far, counting those that are not notes in the document sense (separators).
    private uint _noteOrdinal;

    private Mode ClassifyRoot(ReadOnlySpan<byte> local) =>
        _root switch
        {
            StoryRoot.Footnotes => Is(local, "footnotes"u8) ? Mode.NotesRoot : Mode.Skip,
            StoryRoot.Endnotes => Is(local, "endnotes"u8) ? Mode.NotesRoot : Mode.Skip,
            _ => Is(local, "document"u8) ? Mode.Root : Mode.Skip,
        };

    // A child of the root of a notes part. Only the elements of the kind of the part are notes. A note that has no usable id, and the
    // separator notes that Word writes for the layout of the page, are never written, so they get no record.
    private Mode ClassifyNote(ReadOnlySpan<byte> local, int depth)
    {
        bool endnote = _root == StoryRoot.Endnotes;
        if (!Is(local, endnote ? "endnote"u8 : "footnote"u8))
        {
            return Mode.Skip;
        }

        uint ordinal = _noteOrdinal++;
        _reader.TryGetWordAttribute("type"u8, out ReadOnlySpan<byte> type);
        if (OoxmlValues.IsToken(type, "separator"u8) || OoxmlValues.IsToken(type, "continuationSeparator"u8) || OoxmlValues.IsToken(type, "continuationNotice"u8))
        {
            return Mode.Skip;
        }

        if (!_reader.TryGetWordAttribute("id"u8, out ReadOnlySpan<byte> rawId) || !OoxmlValues.TryParseInt32(rawId, out int id))
        {
            return Mode.Skip;
        }

        _noteId = id;
        _noteStart = ordinal;
        if (_probe)
        {
            BeginNoteState();
            _noteRole = NoteRole.Classify;
            _probeContent = false;
            _depthFlags[depth] |= FlagContainer;
            return Mode.Note;
        }

        return ClassifyNoteToWrite(depth, ordinal, id);
    }

    // The second pass: write the note that has a record and shows something, and skip the others.
    private Mode ClassifyNoteToWrite(int depth, uint ordinal, int id)
    {
        bool endnote = _root == StoryRoot.Endnotes;
        if (_notes is not null && _notes.TryFind(endnote, id, out int index))
        {
            ref NoteRecord record = ref _notes[index];
            if (record.Ordinal != ordinal)
            {
                // A later definition of an id: the first one that shows something wins (MD-NOTE-02).
                return Mode.Skip;
            }

            if ((record.Flags & (NoteFlags.RefShown | NoteFlags.RefSuppressed)) == NoteFlags.RefSuppressed)
            {
                // Every reference is in content that is not shown, so the note is part of that content. A reference that a later note
                // shows finds the flag and is dropped, because the definition cannot be written after its turn has passed.
                record.Flags |= NoteFlags.Dropped;
                return Mode.Skip;
            }

            if (record.Number == 0)
            {
                record.Number = (ushort)_notes.IssueNumber();
            }

            BeginNoteState();
            _writer.BeginNote(record.Number);
            _noteRole = NoteRole.Write;
            _noteIndex = index;
            _depthFlags[depth] |= FlagContainer;
            return Mode.Note;
        }

        // The note has no record: it is blank, or above the cap. The note shows nothing.
        return Mode.Skip;
    }

    // A note starts with no open field and no paragraph of the note before it (MD-SPC-05).
    private void BeginNoteState()
    {
        _fields.Reset();
        _rubyBaseDepth = 0;
        _fieldLinkOpen = false;
        _pendingCheckbox = -1;
        _para.Reset();
        _run.Reset();
    }

    private void EndNote()
    {
        // No paragraph of the note follows a held one, so the held chain ends with the note.
        FlushHeldParagraphs();
        _pendingAnchors.Clear();
        switch (_noteRole)
        {
            case NoteRole.Classify:
                if (_probeContent)
                {
                    AddProbedNote();
                }

                break;
            case NoteRole.Write:
                _notes!.MarkWritten(_noteIndex);
                if (!_writer.EndNote())
                {
                    Stopped = true;
                }

                break;
        }

        _noteRole = NoteRole.None;
    }

    private void AddProbedNote()
    {
        _notes!.TryAdd(_root == StoryRoot.Endnotes, _noteId, _noteStart);
        _noteRole = NoteRole.None;
    }

    // The text is shown, which is all that the probe asks. Nothing reaches the paragraph buffer.
    private void ProbeShownText(ReadOnlySpan<byte> text)
    {
        _probeContent |= HasNonWhiteSpace(text);
    }

    // The paragraph buffer of a probe holds no text, only the external links that the probe opened and whether their text was hidden or
    // deleted. A link that writes its destination makes the note visible, by the rule that the second pass renders with (MD-NOTE-02).
    private void ProbeBuffer()
    {
        _probeContent |= _buffer.HasVisibleContent();
        _buffer.Clear();
    }

    // ---- References in the text ----

    // A footnote or endnote reference (MD-NOTE-01). A reference to a note without a record writes nothing: the note is blank, missing or over the
    // cap (MD-NOTE-02). A reference whose anchor is not shown follows the content that holds it and is dropped (MD-DOC-05).
    private void ApplyNoteReference(bool endnote)
    {
        if (_probe || _notes is null)
        {
            return;
        }

        if (IsSuppressed(Suppression.Instruction))
        {
            // The instruction of a field is not text (MD-SPC-05), so a note reference inside it writes nothing. The note is not suppressed: no reference
            // to it was in content that is shown or hidden, so it stays a note that nothing refers to.
            return;
        }

        if (!_reader.TryGetWordAttribute("id"u8, out ReadOnlySpan<byte> rawId) || !OoxmlValues.TryParseInt32(rawId, out int id))
        {
            return;
        }

        if (!_notes.TryFind(endnote, id, out int index))
        {
            return;
        }

        ref NoteRecord record = ref _notes[index];
        if ((record.Flags & NoteFlags.Dropped) != NoteFlags.None)
        {
            // The note was dropped earlier in its part: no definition will follow, so no reference is written.
            return;
        }

        if (!AnchorShown())
        {
            record.Flags |= NoteFlags.RefSuppressed;
            return;
        }

        record.Flags |= NoteFlags.RefShown;
        if (record.Number == 0)
        {
            record.Number = (ushort)_notes.IssueNumber();
        }

        AppendPendingHeadingLabel();
        while (!_buffer.AppendNoteRef(record.Number))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }
}
