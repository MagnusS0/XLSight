using DocSight.Internal.Package;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

// Footnotes and endnotes. A notes part is read twice: a probe finds the notes that show something (D5, D8), and a second pass writes them.
// The reference in the body gives a note its number. The second pass writes the definition of each note that has a record, in file order.
internal sealed partial class BodyReader
{
    private readonly NoteTable? _notes;

    // What the reader does with the note that is open.
    private enum NoteRole : byte
    {
        None,

        // The probe finds out whether the note shows something.
        Classify,

        // The second pass writes the definition.
        Write,

        // The second pass reads a note that it does not write, so that the sidecar can name the text that DocSight drops.
        Report,
    }

    // The kind of part that is bound.
    private StoryRoot _root;

    // The reader writes nothing and keeps no state outside the note table: it probes a notes part, or reads a note only to report it.
    private bool _probe;

    // The part is probed, as opposed to a note that is read for the report. Set by Bind.
    private bool _probePass;

    // The probe saw text, a check box or a table cell with text in the current note.
    private bool _probeContent;

    // The note that is open, its role and, for a note that has a record, the index of the record. Its id and position are in _noteId and _noteStart.
    private NoteRole _noteRole;
    private int _noteIndex;
    private int _noteId;
    private uint _noteStart;

    // The rule under which a note that is read for the report is dropped: its text is words that anydoc writes (MD-NOTE-02, D4).
    private string _reportRule = "MD-NOTE-02";

    // Whether the references that were dropped for the note are also words that anydoc writes: the note has no record.
    private bool _reportCountsReferences;

    // Only a conversion with a recorder: the references that were dropped because their note has no record, by kind and id. A note that DocSight
    // finds blank and anydoc does not has references that anydoc writes (MD-NOTE-02). The counts never change the output.
    private Dictionary<long, int>? _droppedReferences;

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
        if (Is(type, "separator"u8) || Is(type, "continuationSeparator"u8) || Is(type, "continuationNotice"u8))
        {
            return Mode.Skip;
        }

        if (!_reader.TryGetWordAttribute("id"u8, out ReadOnlySpan<byte> rawId) || !OoxmlValues.TryParseInt32(rawId, out int id))
        {
            return Mode.Skip;
        }

        _noteId = id;
        _noteStart = ordinal;
        if (_probePass)
        {
            BeginNoteState();
            _noteRole = NoteRole.Classify;
            _probeContent = false;
            _depthFlags[depth] |= FlagContainer;
            return Mode.Note;
        }

        return ClassifyNoteToWrite(depth, ordinal, id);
    }

    // The second pass: write the note that has a record and shows something, and read the others for the report.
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
                // Every reference is in content that is not shown, so the note is part of that content (D4). A reference that a later note
                // shows finds the flag and is dropped, because the definition cannot be written after its turn has passed.
                record.Flags |= NoteFlags.Dropped;
                return BeginReportNote(depth, "MD-DOC-05");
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

        // The note has no record: it is blank, or above the cap. The note shows nothing, unless it has text that DocSight drops.
        return BeginReportNote(depth, "MD-LIM-04");
    }

    // Reads a note that is not written, only to report its text. Without a recorder there is nothing to report, and the note is skipped.
    private Mode BeginReportNote(int depth, string rule)
    {
        if (_outputRecorder is null)
        {
            return Mode.Skip;
        }

        BeginNoteState();
        _probe = true;
        _recorder = null;
        _reportRule = rule;
        _reportCountsReferences = !string.Equals(rule, "MD-DOC-05", StringComparison.Ordinal);
        _noteRole = NoteRole.Report;
        _outputRecorder.BeginNote();
        _depthFlags[depth] |= FlagContainer;
        return Mode.Note;
    }

    // A note starts with no open field, no table of contents and no paragraph of the note before it (MD-SPC-05).
    private void BeginNoteState()
    {
        _fields.Reset();
        _tocDepth = 0;
        _pageRefDepth = 0;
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
            case NoteRole.Report:
                ReportDroppedNote();
                break;
        }

        _noteRole = NoteRole.None;
    }

    private void AddProbedNote()
    {
        _notes!.TryAdd(_root == StoryRoot.Endnotes, _noteId, _noteStart);
        _noteRole = NoteRole.None;
    }

    // The note was read for the report: it is not written. When the read met text, anydoc writes the note and DocSight does not.
    private void ReportDroppedNote()
    {
        _probe = false;
        _recorder = _outputRecorder;
        if (!_recorder!.EndDroppedNote(_reportRule) || !_reportCountsReferences)
        {
            return;
        }

        // The references to this note are text that anydoc writes too (MD-NOTE-02).
        bool endnote = _root == StoryRoot.Endnotes;
        if (_droppedReferences is not null && _droppedReferences.Remove(ReferenceKey(endnote, _noteId), out int references))
        {
            _recorder.Structure("MD-NOTE-02", "footnote_refs", -references);
        }
    }

    // The text is shown, which is all that the probe asks. Nothing reaches the paragraph buffer.
    private void ProbeShownText(ReadOnlySpan<byte> text)
    {
        _probeContent |= HasNonWhiteSpace(text);
        if (_noteRole == NoteRole.Report)
        {
            // A note that is read for the report is not written, so its shown text is dropped text too.
            _outputRecorder!.Dropped(_reportRule, text);
        }
    }

    private static long ReferenceKey(bool endnote, int id) => ((endnote ? 1L : 0L) << 32) | (uint)id;

    // ---- References in the text ----

    // With a recorder, counts a reference to a note that has no record, for the sidecar. It never changes the output.
    private void CountDroppedReference(bool endnote, int id)
    {
        if (_recorder is not null)
        {
            _droppedReferences ??= [];
            _droppedReferences[ReferenceKey(endnote, id)] = _droppedReferences.GetValueOrDefault(ReferenceKey(endnote, id)) + 1;
        }
    }

    // A footnote or endnote reference (MD-NOTE-01). A reference to a note without a record writes nothing: the note is blank, missing or over the
    // cap (MD-NOTE-02). A reference whose anchor is not shown follows the content that holds it and is dropped (MD-DOC-05).
    private void ApplyNoteReference(bool endnote)
    {
        if (_probe || _notes is null)
        {
            return;
        }

        if (_fields.InInstruction)
        {
            // The instruction of a field is not text (MD-SPC-05), and anydoc drops what it holds. The note is not suppressed: no reference
            // to it was in content that is shown or hidden, so it stays a note that nothing refers to.
            return;
        }

        if (!_reader.TryGetWordAttribute("id"u8, out ReadOnlySpan<byte> rawId) || !OoxmlValues.TryParseInt32(rawId, out int id))
        {
            return;
        }

        if (!_notes.TryFind(endnote, id, out int index))
        {
            CountDroppedReference(endnote, id);
            return;
        }

        ref NoteRecord record = ref _notes[index];
        if ((record.Flags & NoteFlags.Dropped) != NoteFlags.None)
        {
            // The note was dropped earlier in its part (D4): no definition will follow, so no reference is written.
            _recorder?.Structure("MD-DOC-05", "footnote_refs", -1);
            return;
        }

        if (!AnchorShown(out string? rule))
        {
            record.Flags |= NoteFlags.RefSuppressed;
            _recorder?.Structure(rule!, "footnote_refs", -1);
            return;
        }

        record.Flags |= NoteFlags.RefShown;
        if (record.Number == 0)
        {
            record.Number = (ushort)_notes.IssueNumber();
        }

        while (!_buffer.AppendNoteRef(record.Number))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }

        if (_recorder is not null)
        {
            _para.Visible = true;
            _recorder.VisibleText();
        }
    }
}
