using System.Globalization;
using DocSight.Internal.Package;
using DocSight.Internal.Xml;
using static DocSight.Internal.Xml.Utf8WhiteSpace;

namespace DocSight.Internal.Conversion;

// Footnotes, endnotes and comments. A notes part or the comments part is read twice: a probe finds the notes that show something, and a second
// pass writes them. The reference in the text gives a note its number. The second pass writes the definition of each note that has a record, in
// file order. A comment is a note of the comments part: its marker is the reference, and its item in the comment list is the definition.
// A header or footer part is probed too, to compare its text with the parts that were written before it (MD-DOC-10).
internal sealed partial class BodyReader
{
    private readonly NoteTable? _notes;
    private readonly CommentTable? _comments;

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

    // The probe of a header or footer: a 128-bit FNV-1a hash of the text that it shows, without white space, and of its other content.
    private static readonly UInt128 FingerprintBasis = new(0x6C62272E07BB0142, 0x62B821756295C58D);
    private static readonly UInt128 FingerprintPrime = new(0x0000000001000000, 0x000000000000013B);
    private UInt128 _fingerprint;

    // The probe of a comment: the w14:paraId of its last paragraph, which names the comment in the threads, or 0.
    private uint _commentParagraph;

    // The comment list has its opening line. The comment of the last item at the top level of the list, which a reply can go under.
    private bool _commentListOpen;
    private int _lastTopComment;
    private bool _hasTopComment;

    // The author of a comment item, cleaned and escaped (MD-NOTE-05).
    private const int MaxAuthorBytes = 128;
    private readonly byte[] _author = new byte[MaxAuthorBytes * 2];

    /// <summary>Gets a value indicating whether the probe found content that the part shows.</summary>
    public bool ProbeHasContent => _probeContent;

    /// <summary>Gets the hash of the content that the probe of a header or footer part found. Two parts that show the same text have the same hash.</summary>
    public UInt128 ProbeFingerprint => _fingerprint;

    /// <summary>Gets a value indicating whether the second pass of the comments part wrote the opening line of the comment list.</summary>
    public bool CommentListOpen => _commentListOpen;

    private bool IsHeaderOrFooter => _root is StoryRoot.Header or StoryRoot.Footer;

    // The note table of the part: the comments have a table of their own.
    private NoteTable? PartNotes => _root == StoryRoot.Comments ? _comments?.Records : _notes;

    private Mode ClassifyRoot(ReadOnlySpan<byte> local, int depth) =>
        _root switch
        {
            StoryRoot.Footnotes => Is(local, "footnotes"u8) ? Mode.NotesRoot : Mode.Skip,
            StoryRoot.Endnotes => Is(local, "endnotes"u8) ? Mode.NotesRoot : Mode.Skip,
            StoryRoot.Comments => Is(local, "comments"u8) ? Mode.NotesRoot : Mode.Skip,
            StoryRoot.Header => StoryBlocks(Is(local, "hdr"u8), depth),
            StoryRoot.Footer => StoryBlocks(Is(local, "ftr"u8), depth),
            _ => Is(local, "document"u8) ? Mode.Root : Mode.Skip,
        };

    // The root of a header or footer holds blocks, as the body does.
    private Mode StoryBlocks(bool matches, int depth)
    {
        if (!matches)
        {
            return Mode.Skip;
        }

        _depthFlags[depth] |= FlagContainer;
        return Mode.Blocks;
    }

    // A child of the root of a notes part. Only the elements of the kind of the part are notes. A note that has no usable id, and the
    // separator notes that Word writes for the layout of the page, are never written, so they get no record.
    private Mode ClassifyNote(ReadOnlySpan<byte> local, int depth)
    {
        ReadOnlySpan<byte> name = _root switch
        {
            StoryRoot.Endnotes => "endnote"u8,
            StoryRoot.Comments => "comment"u8,
            _ => "footnote"u8,
        };

        if (!Is(local, name))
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
            _commentParagraph = 0;
            _depthFlags[depth] |= FlagContainer;
            return Mode.Note;
        }

        return ClassifyNoteToWrite(depth, ordinal, id);
    }

    // The second pass: write the note that has a record and shows something, and skip the others.
    private Mode ClassifyNoteToWrite(int depth, uint ordinal, int id)
    {
        bool endnote = _root == StoryRoot.Endnotes;
        NoteTable? notes = PartNotes;
        if (notes is not null && notes.TryFind(endnote, id, out int index))
        {
            ref NoteRecord record = ref notes[index];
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
                record.Number = (ushort)notes.IssueNumber();
            }

            BeginNoteState();
            if (_root != StoryRoot.Comments)
            {
                _writer.BeginNote(record.Number);
            }
            else if (!BeginCommentItem(id, record.Number))
            {
                return Mode.Skip;
            }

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
                if (_root == StoryRoot.Comments && _commentParagraph != 0)
                {
                    _comments!.MapParagraph(_commentParagraph, _noteId);
                }

                if (_probeContent)
                {
                    AddProbedNote();
                }

                break;
            case NoteRole.Write:
                PartNotes!.MarkWritten(_noteIndex);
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
        PartNotes!.TryAdd(_root == StoryRoot.Endnotes, _noteId, _noteStart);
        _noteRole = NoteRole.None;
    }

    // The probe of a comment maps each comment to the paragraph id of its last paragraph, also for a blank comment, which a reply can still name.
    private void ProbeCommentParagraph()
    {
        if (_reader.TryGetAttribute(NsClass.W14, "paraId"u8, out ReadOnlySpan<byte> raw) && CommentTable.TryParseParagraphId(raw, out uint paragraph))
        {
            _commentParagraph = paragraph;
        }
    }

    // The text is shown, which is all that the probe asks. Nothing reaches the paragraph buffer.
    private void ProbeShownText(ReadOnlySpan<byte> text)
    {
        _probeContent |= HasNonWhiteSpace(text);
        if (IsHeaderOrFooter)
        {
            AddToFingerprint(text);
        }
    }

    // Content that is not text: an image, an equation, a chart or a check box. A header or footer adds a mark and the text of the content
    // to its hash, so a part with an image does not match a part without it.
    private void ProbeMark(ReadOnlySpan<byte> text)
    {
        _probeContent = true;
        if (IsHeaderOrFooter)
        {
            _fingerprint = (_fingerprint ^ 0x01) * FingerprintPrime;
            AddToFingerprint(text);
        }
    }

    // White space does not count, so the hash does not depend on where the text events of the part split.
    private void AddToFingerprint(ReadOnlySpan<byte> text)
    {
        UInt128 hash = _fingerprint;
        foreach (byte b in text)
        {
            if (b is not ((byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r'))
            {
                hash = (hash ^ b) * FingerprintPrime;
            }
        }

        _fingerprint = hash;
    }

    // Starts the item of a comment in the comment list (MD-NOTE-05). The first item writes the opening line of the list. A reply goes under the
    // item before it when that item is the first comment of the reply's thread; any other comment is an item at the top level.
    private bool BeginCommentItem(int id, int number)
    {
        if (!_commentListOpen)
        {
            if (!_writer.WriteMarkerLine("<!-- comments -->"u8))
            {
                Stopped = true;
                return false;
            }

            _commentListOpen = true;
        }

        bool reply = _hasTopComment && _comments!.TryFindThreadRoot(id, out int root) && root == _lastTopComment;
        if (!reply)
        {
            _lastTopComment = id;
            _hasTopComment = true;
        }

        _writer.BeginComment(number, ReadAuthor(), reply);
        return true;
    }

    // The author of the comment: the text of w:author with each run of white space as one space, cut to MaxAuthorBytes at a character boundary.
    // The characters that Markdown reads as markup get a backslash (MD-NOTE-05).
    private ReadOnlySpan<byte> ReadAuthor()
    {
        if (!_reader.TryGetWordAttribute("author"u8, out ReadOnlySpan<byte> raw))
        {
            return default;
        }

        _cleaner.Reset();
        ReadOnlySpan<byte> text = _cleaner.Clean(raw, isCData: false);
        int length = 0;
        int written = 0;
        bool space = false;
        for (int i = 0; i < text.Length; i++)
        {
            byte b = text[i];
            if (b is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r')
            {
                space = length > 0;
                continue;
            }

            // A character is copied whole: its lead byte decides the length of its sequence.
            int sequence = b < 0x80 ? 1 : b >= 0xF0 ? 4 : b >= 0xE0 ? 3 : 2;
            int extra = (space ? 1 : 0) + sequence;
            if (length + extra > MaxAuthorBytes || i + sequence > text.Length)
            {
                break;
            }

            if (space)
            {
                _author[written++] = (byte)' ';
                space = false;
            }

            if (b is (byte)'\\' or (byte)'`' or (byte)'*' or (byte)'_' or (byte)'[' or (byte)']' or (byte)'<' or (byte)'>' or (byte)'&' or (byte)'~' or (byte)'$')
            {
                _author[written++] = (byte)'\\';
            }

            text.Slice(i, sequence).CopyTo(_author.AsSpan(written));
            written += sequence;
            length += extra;
            i += sequence - 1;
        }

        return _author.AsSpan(0, written);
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
        if (_probe)
        {
            ProbeReference(_notes, endnote, endnote ? "e"u8 : "f"u8);
            return;
        }

        if (_notes is null || _root == StoryRoot.Comments)
        {
            // A reference inside a comment writes nothing: the comment list comes after the notes, so its definition could not follow (MD-NOTE-05).
            return;
        }

        ApplyReference(_notes, endnote, comment: false);
    }

    // The anchor of a comment (MD-NOTE-04). It follows the rules of a note reference: a comment without a record, or whose anchor is not shown,
    // has no marker. A comment reference inside a comment writes nothing.
    private void ApplyCommentReference()
    {
        if (_probe)
        {
            ProbeReference(_comments?.Records, endnote: false, "c"u8);
            return;
        }

        if (_comments is null || _root == StoryRoot.Comments)
        {
            return;
        }

        ApplyReference(_comments.Records, endnote: false, comment: true);
    }

    // The probe of a header or footer counts a reference that the second pass writes as content, and adds its kind and id to the hash. It changes
    // no flag and no counter of the note table, so the second pass numbers the notes as if no probe had run.
    private void ProbeReference(NoteTable? notes, bool endnote, ReadOnlySpan<byte> kind)
    {
        if (!IsHeaderOrFooter || notes is null || IsSuppressed(Suppression.Instruction) || !AnchorShown()
            || !_reader.TryGetWordAttribute("id"u8, out ReadOnlySpan<byte> rawId) || !OoxmlValues.TryParseInt32(rawId, out int id)
            || !notes.TryFind(endnote, id, out int index) || (notes[index].Flags & NoteFlags.Dropped) != NoteFlags.None)
        {
            return;
        }

        Span<byte> digits = stackalloc byte[16];
        id.TryFormat(digits, out int written, default, CultureInfo.InvariantCulture);
        Span<byte> mark = stackalloc byte[24];
        kind.CopyTo(mark);
        digits[..written].CopyTo(mark[kind.Length..]);
        ProbeMark(mark[..(kind.Length + written)]);
    }

    private void ApplyReference(NoteTable notes, bool endnote, bool comment)
    {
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

        if (!notes.TryFind(endnote, id, out int index))
        {
            return;
        }

        ref NoteRecord record = ref notes[index];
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
            record.Number = (ushort)notes.IssueNumber();
        }

        AppendPendingHeadingLabel();
        while (!_buffer.AppendNoteRef(record.Number, comment))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }
}
