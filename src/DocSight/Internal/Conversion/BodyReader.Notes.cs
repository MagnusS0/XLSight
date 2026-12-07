using DocSight.Internal.Package;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

// Footnotes and endnotes. A notes part is read twice: a probe finds the notes that show something (D5, D8), and a second pass writes them.
// Slice 4 has the probe only. The second pass opens the part and skips its notes.
internal sealed partial class BodyReader
{
    private readonly NoteTable? _notes;

    // The kind of part that is bound.
    private StoryRoot _root;

    // The part is read to find out which notes show something. The reader writes nothing and keeps no state outside the note table.
    private bool _probe;

    // The probe saw text, a check box or a table cell with text in the current note.
    private bool _probeContent;

    // A note that the probe classifies is open. Its id and position are in _noteId and _noteStart.
    private bool _noteOpen;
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
        if (Is(type, "separator"u8) || Is(type, "continuationSeparator"u8) || Is(type, "continuationNotice"u8))
        {
            return Mode.Skip;
        }

        if (!_reader.TryGetWordAttribute("id"u8, out ReadOnlySpan<byte> rawId) || !OoxmlValues.TryParseInt32(rawId, out int id))
        {
            return Mode.Skip;
        }

        if (!_probe)
        {
            // Slice 5 writes the definition here.
            return Mode.Skip;
        }

        BeginNoteState();
        _noteOpen = true;
        _noteId = id;
        _noteStart = ordinal;
        _probeContent = false;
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
        if (_probe && _noteOpen)
        {
            if (_probeContent)
            {
                AddProbedNote();
            }

            _noteOpen = false;
        }
    }

    private void AddProbedNote()
    {
        _notes!.TryAdd(_root == StoryRoot.Endnotes, _noteId, _noteStart);
        _noteOpen = false;
    }
}
