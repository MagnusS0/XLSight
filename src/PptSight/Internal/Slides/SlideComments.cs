using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Unicode;
using PptSight.Internal.Package;
using PptSight.Internal.Xml;
using Sight.Common.Office;
using Sight.Common.Text;

namespace PptSight.Internal.Slides;

/// <summary>
/// Reads the comments of one slide and writes them as the section <c>## Comments</c> (PS-CMT-01 to PS-CMT-05). A slide names its comments part by a
/// relationship: the modern format (<c>modernComment_*.xml</c>, with its replies inside each comment) or the legacy one (<c>commentN.xml</c>, with the
/// parent of a reply in <c>p15:parentCm</c>). The authors come from the parts that the presentation names, and are read once.
/// </summary>
/// <remarks>
/// The comments of a slide are kept in a table that is bounded by <see cref="PptxLimits.MaxSlideComments"/> and <see cref="PptxLimits.MaxSlideCommentBytes"/>,
/// because a legacy reply names its parent by author and number, and the parent can come after it. The part is read to its end before anything is
/// written, so the output has complete comments only, and the order does not depend on how far the part was read.
/// </remarks>
internal sealed class SlideComments : IDisposable
{
    // The list of one comments section. Replies are items one level down.
    private const int ListId = 1_000_000_000;

    // The root of a reply whose comment the table could not take.
    private const int Dropped = int.MaxValue;

    private static readonly ListLevel s_bullet = new(BulletKind.Bullet, NumberFormat.Arabic, NumberDelimiter.Period, 1);

    private readonly PptxPackage _package;
    private readonly PptxLimits _limits;
    private readonly InflateBudget _budget;
    private readonly RelationshipCache _relationships;
    private readonly SlideTextWriter _text;
    private readonly TextCleaner _cleaner = new();
    private OoxmlReader? _reader;

    // The authors: the id of the comment (a number in the legacy format, a GUID in the modern one) to the index of the name.
    private readonly Dictionary<string, int> _authorIds = new(StringComparer.Ordinal);
    private readonly List<byte[]> _authorNames = [];
    private bool _authorsRead;
    private int _authorsPast;

    // The comments of the slide that is read.
    private Entry[] _entries = [];
    private byte[] _arena = [];
    private int _count;
    private int _arenaLength;
    private int _dropped;
    private bool _authorMissed;

    // The comment whose text is read, and the state of its text.
    private int _target = -1;
    private int _root = -1;
    private bool _separatorPending;
    private bool _inBody;
    private bool _inText;

    public SlideComments(PptxPackage package, InflateBudget budget, RelationshipCache relationships, SlideTextWriter text)
    {
        _package = package;
        _limits = package.Limits;
        _budget = budget;
        _relationships = relationships;
        _text = text;
    }

    /// <summary>Reads the comments of a slide and writes the section.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="damaged"><see langword="true"/> when the comments part is damaged.</param>
    /// <returns><see langword="false"/> when the output limit cut the output.</returns>
    /// <exception cref="PptSightException">A part passes a limit, or the budget is used up.</exception>
    public bool Write(in SlideEntry slide, out bool damaged)
    {
        damaged = false;
        if (slide.EntryIndex < 0)
        {
            return true;
        }

        string slidePath = _package.Archive.Entries[slide.EntryIndex].FullName.Replace('\\', '/');
        RelationshipTable relationships = _relationships.Get(slidePath);

        // A slide with both formats has the modern comments only: PowerPoint keeps the legacy part for older readers, and both hold the same comments (PS-CMT-01).
        bool modern = relationships.TryGetFirst(RelationshipKind.ModernComments, internalOnly: true, out Relationship relationship);
        if (!modern && !relationships.TryGetFirst(RelationshipKind.Comments, internalOnly: true, out relationship))
        {
            return true;
        }

        if (PartPath.Resolve(slidePath, Encoding.UTF8.GetString(relationship.Target)) is not { } path)
        {
            return true;
        }

        int index = _package.IndexOfEntry(path);
        if (index < 0)
        {
            return true;
        }

        ReadAuthors();
        _count = _arenaLength = _dropped = 0;
        _authorMissed = false;
        damaged = !ReadComments(index, modern);
        return WriteSection();
    }

    public void Dispose()
    {
        _cleaner.Dispose();
        PooledArray.Release(ref _arena);
        if (_entries.Length > 0)
        {
            ArrayPool<Entry>.Shared.Return(_entries);
            _entries = [];
        }
    }

    // The authors of the deck, from the parts that the presentation names. A part that is damaged names nobody, and the comments have no author.
    private void ReadAuthors()
    {
        if (_authorsRead)
        {
            return;
        }

        _authorsRead = true;
        RelationshipTable relationships = _relationships.Get(_package.MainPartPath);
        foreach (RelationshipKind kind in (ReadOnlySpan<RelationshipKind>)[RelationshipKind.CommentAuthors, RelationshipKind.Authors])
        {
            if (relationships.TryGetFirst(kind, internalOnly: true, out Relationship relationship)
                && PartPath.Resolve(_package.MainPartPath, Encoding.UTF8.GetString(relationship.Target)) is { } path
                && _package.IndexOfEntry(path) is var index and >= 0)
            {
                ReadAuthorPart(index);
            }
        }
    }

    private void ReadAuthorPart(int entryIndex)
    {
        try
        {
            using XmlPart part = _package.OpenEntry(entryIndex, _limits.MaxAuxiliaryPartBytes, _budget);
            OoxmlReader reader = Reader();
            reader.Rebind(part);
            while (reader.Read())
            {
                if (reader.Kind != OoxmlEventKind.Start)
                {
                    continue;
                }

                if (reader.Namespace is NsClass.P or NsClass.P188 && (reader.LocalName.SequenceEqual("cmAuthor"u8) || reader.LocalName.SequenceEqual("author"u8)))
                {
                    AddAuthor(reader);
                }

                // The author elements are the children of the list, and have no children that matter.
                if (reader.Depth > 0)
                {
                    reader.SkipChildren();
                }
            }
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            // The names that were read stay, and the comments of the other authors have no name.
        }
    }

    private void AddAuthor(OoxmlReader reader)
    {
        if (!reader.TryGetAttribute(NsClass.Unbound, "id"u8, out ReadOnlySpan<byte> rawId) || rawId.IsEmpty || rawId.Length > 128)
        {
            return;
        }

        if (_authorNames.Count >= _limits.MaxCommentAuthors)
        {
            _authorsPast++;
            return;
        }

        string id = Encoding.UTF8.GetString(OoxmlValues.Decoded(rawId));
        if (_authorIds.ContainsKey(id))
        {
            return;
        }

        byte[] name = [];
        if (reader.TryGetAttribute(NsClass.Unbound, "name"u8, out ReadOnlySpan<byte> rawName))
        {
            _cleaner.Reset();
            ReadOnlySpan<byte> clean = Trim(_cleaner.Clean(rawName, isCData: false));
            name = clean[..Utf8CodePoints.Boundary(clean, _limits.MaxAuthorNameBytes)].ToArray();
        }

        _authorIds[id] = _authorNames.Count;
        _authorNames.Add(name);
    }

    private OoxmlReader Reader() => _reader ??= new OoxmlReader(_limits.MaxElementDepth);

    // Reads the part to its end into the table. Returns false when the part is damaged: the comments that were read stay.
    private bool ReadComments(int entryIndex, bool modern)
    {
        try
        {
            using XmlPart part = _package.OpenEntry(entryIndex, _limits.MaxSlidePartBytes, _budget);
            OoxmlReader reader = Reader();
            reader.Rebind(part);
            NsClass expected = modern ? NsClass.P188 : NsClass.P;
            if (!reader.Read() || reader.Kind != OoxmlEventKind.Start || reader.Depth != 0 || reader.Namespace != expected || !reader.LocalName.SequenceEqual("cmLst"u8))
            {
                return false;
            }

            _target = _root = -1;
            _separatorPending = false;
            if (modern)
            {
                ReadModern(reader);
            }
            else
            {
                ReadLegacy(reader);
            }

            return !reader.IsTruncated && reader.UnclosedAtEndCount == 0 && !reader.HasDocumentTypeDeclaration;
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            return false;
        }
    }

    // p188:cm with its p188:txBody and its replies in p188:replyLst (PS-CMT-02).
    private void ReadModern(OoxmlReader reader)
    {
        _inBody = _inText = false;
        while (reader.Read())
        {
            switch (reader.Kind)
            {
                case OoxmlEventKind.Start when reader.Namespace == NsClass.P188:
                    OnModernStart(reader);
                    break;
                case OoxmlEventKind.Start when _inBody && reader.Namespace == NsClass.A:
                    OnBodyStart(reader);
                    break;
                case OoxmlEventKind.Text when _inText && _target >= 0:
                    AppendText(_target, _cleaner.Clean(reader.Text, reader.IsCData), withSeparator: true);
                    break;
                case OoxmlEventKind.End when reader.Namespace == NsClass.A && reader.LocalName.SequenceEqual("t"u8):
                    _inText = false;
                    break;
                case OoxmlEventKind.End when reader.Namespace == NsClass.P188:
                    OnModernEnd(reader.LocalName);
                    break;
            }
        }
    }

    private void OnModernStart(OoxmlReader reader)
    {
        ReadOnlySpan<byte> name = reader.LocalName;
        if (name.SequenceEqual("cm"u8) && _root < 0)
        {
            _target = AddEntry(reader, reply: false, root: -1);
            _root = _target < 0 ? Dropped : _target;
            _separatorPending = false;
        }
        else if (name.SequenceEqual("reply"u8) && _root != -1)
        {
            _target = _root == Dropped ? DropReply() : AddEntry(reader, reply: true, _root);
            _separatorPending = false;
        }
        else if (name.SequenceEqual("txBody"u8) && _target >= 0 && _entries[_target].TextStart < 0)
        {
            _inBody = true;
            _entries[_target].TextStart = _arenaLength;
        }
        else if (!(name.SequenceEqual("cmLst"u8) || name.SequenceEqual("replyLst"u8)))
        {
            reader.SkipChildren();
        }
    }

    // The elements of the text body of a comment: paragraphs, breaks, runs and fields hold the text, and the properties hold none.
    private void OnBodyStart(OoxmlReader reader)
    {
        ReadOnlySpan<byte> name = reader.LocalName;
        if (name.SequenceEqual("t"u8))
        {
            _inText = true;
            _cleaner.Reset();
        }
        else if (name.SequenceEqual("p"u8) || name.SequenceEqual("br"u8))
        {
            _separatorPending = true;
        }
        else if (!(name.SequenceEqual("r"u8) || name.SequenceEqual("fld"u8)))
        {
            reader.SkipChildren();
        }
    }

    private void OnModernEnd(ReadOnlySpan<byte> name)
    {
        if (name.SequenceEqual("txBody"u8))
        {
            _inBody = _inText = false;
        }
        else if (name.SequenceEqual("reply"u8))
        {
            _target = _root == Dropped ? -1 : _root;
        }
        else if (name.SequenceEqual("cm"u8))
        {
            _target = _root = -1;
        }
    }

    // p:cm with its p:text, and p15:parentCm in its extensions (PS-CMT-02).
    private void ReadLegacy(OoxmlReader reader)
    {
        _inText = false;
        while (reader.Read())
        {
            switch (reader.Kind)
            {
                case OoxmlEventKind.Start when reader.Namespace == NsClass.P:
                    OnLegacyStart(reader);
                    break;
                case OoxmlEventKind.Start when reader.Namespace == NsClass.P15:
                    OnThreadStart(reader);
                    break;
                case OoxmlEventKind.Text when _inText && _target >= 0:
                    AppendText(_target, _cleaner.Clean(reader.Text, reader.IsCData), withSeparator: false);
                    break;
                case OoxmlEventKind.End when reader.Namespace == NsClass.P:
                    OnLegacyEnd(reader.LocalName);
                    break;
            }
        }
    }

    private void OnLegacyStart(OoxmlReader reader)
    {
        ReadOnlySpan<byte> name = reader.LocalName;
        if (name.SequenceEqual("cm"u8) && _root < 0)
        {
            _target = AddEntry(reader, reply: false, root: -1);
            _root = _target < 0 ? Dropped : _target;
            _separatorPending = false;
            if (_target >= 0)
            {
                _entries[_target].Key = KeyOf(reader);
            }
        }
        else if (name.SequenceEqual("text"u8) && _target >= 0 && _entries[_target].TextStart < 0)
        {
            _inText = true;
            _entries[_target].TextStart = _arenaLength;
            _cleaner.Reset();
        }
        else if (!(name.SequenceEqual("extLst"u8) || name.SequenceEqual("ext"u8)))
        {
            reader.SkipChildren();
        }
    }

    private void OnThreadStart(OoxmlReader reader)
    {
        if (reader.LocalName.SequenceEqual("parentCm"u8))
        {
            if (_target >= 0)
            {
                _entries[_target].Parent = KeyOf(reader);
            }

            reader.SkipChildren();
        }
        else if (!reader.LocalName.SequenceEqual("threadingInfo"u8))
        {
            reader.SkipChildren();
        }
    }

    private void OnLegacyEnd(ReadOnlySpan<byte> name)
    {
        if (name.SequenceEqual("text"u8))
        {
            _inText = false;
        }
        else if (name.SequenceEqual("cm"u8))
        {
            _target = _root = -1;
            _inText = false;
        }
    }

    // The author and the number of a legacy comment, as one value. A value that is not a number gives -1, which names no comment.
    private static long KeyOf(OoxmlReader reader)
    {
        if (OoxmlValues.TryParseNonNegative(Raw(reader, "authorId"u8), out int author) && OoxmlValues.TryParseNonNegative(Raw(reader, "idx"u8), out int number))
        {
            return ((long)author << 32) | (uint)number;
        }

        return -1;
    }

    private static ReadOnlySpan<byte> Raw(OoxmlReader reader, ReadOnlySpan<byte> name) =>
        reader.TryGetAttribute(NsClass.Unbound, name, out ReadOnlySpan<byte> value) ? value : default;

    // Adds a comment to the table. Returns -1 and counts the comment as left out when the table or the text area is full.
    private int AddEntry(OoxmlReader reader, bool reply, int root)
    {
        if (_count >= _limits.MaxSlideComments || _arenaLength >= _limits.MaxSlideCommentBytes)
        {
            _dropped++;
            return -1;
        }

        PooledArray.EnsureCapacity(ref _entries, _count + 1, _count, _limits.MaxSlideComments);
        int author = -1;
        if (reader.TryGetAttribute(NsClass.Unbound, "authorId"u8, out ReadOnlySpan<byte> rawAuthor)
            && _authorIds.TryGetValue(Encoding.UTF8.GetString(OoxmlValues.Decoded(rawAuthor)), out int found))
        {
            author = found;
        }
        else
        {
            _authorMissed = true;
        }

        int index = _count++;
        _entries[index] = new Entry { Author = author, TextStart = -1, Key = -1, Parent = -1, ParentIndex = -1, Reply = reply, Root = root < 0 ? index : root };
        return index;
    }

    // A reply of a comment that the table could not take is left out too.
    private int DropReply()
    {
        _dropped++;
        return -1;
    }

    private void AppendText(int target, ReadOnlySpan<byte> text, bool withSeparator)
    {
        if (text.IsEmpty)
        {
            return;
        }

        ref Entry entry = ref _entries[target];
        if (withSeparator && _separatorPending && entry.TextLength > 0 && !AppendBytes(ref entry, "\n"u8))
        {
            return;
        }

        _separatorPending = false;
        AppendBytes(ref entry, text);
    }

    // Appends to the text of the comment, which is the last text in the area. Returns false when the text is cut: the comment ends with an ellipsis.
    private bool AppendBytes(ref Entry entry, ReadOnlySpan<byte> text)
    {
        if (entry.Cut)
        {
            return false;
        }

        int room = Math.Min(_limits.MaxCommentTextBytes - entry.TextLength, _limits.MaxSlideCommentBytes - _arenaLength);
        if (text.Length > room)
        {
            text = text[..Utf8CodePoints.Boundary(text, Math.Max(room, 0))];
            entry.Cut = true;
        }

        PooledArray.EnsureCapacity(ref _arena, _arenaLength + text.Length, _arenaLength, _limits.MaxSlideCommentBytes);
        text.CopyTo(_arena.AsSpan(_arenaLength));
        _arenaLength += text.Length;
        entry.TextLength += text.Length;
        return !entry.Cut;
    }

    // Finds the top-level comment of each legacy reply, then writes the comments. Returns false when the output limit cut the output.
    private bool WriteSection()
    {
        ResolveThreads();
        _text.BeginComments();
        try
        {
            _text.BreakList();
            for (int top = 0; top < _count; top++)
            {
                if (_entries[top].Root != top)
                {
                    continue;
                }

                WriteItem(top);
                for (int reply = 0; reply < _count && !_text.Stopped; reply++)
                {
                    if (reply != top && _entries[reply].Root == top)
                    {
                        WriteItem(reply);
                    }
                }
            }

            WriteCountLines();
        }
        finally
        {
            _text.EndComments();
        }

        return !_text.Stopped;
    }

    // A legacy reply names its parent by author and number. The top-level comment of a reply is the end of the chain of parents. A reply to a comment that is not
    // in the table, and a chain that loops, give a top-level comment (PS-CMT-02). Modern comments have their roots already.
    private void ResolveThreads()
    {
        for (int i = 0; i < _count; i++)
        {
            ref Entry entry = ref _entries[i];
            if (entry.Parent < 0 || entry.Key == entry.Parent)
            {
                continue;
            }

            for (int j = 0; j < _count; j++)
            {
                if (j != i && _entries[j].Key == entry.Parent)
                {
                    entry.ParentIndex = j;
                    break;
                }
            }
        }

        for (int i = 0; i < _count; i++)
        {
            if (_entries[i].ParentIndex < 0)
            {
                continue;
            }

            int current = i;
            int steps = 0;
            while (_entries[current].ParentIndex >= 0)
            {
                current = _entries[current].ParentIndex;
                if (current == i || ++steps > _count)
                {
                    current = i;
                    break;
                }
            }

            _entries[i].Root = current;
            _entries[i].Reply = current != i;
        }
    }

    private void WriteItem(int index)
    {
        ref Entry entry = ref _entries[index];
        ReadOnlySpan<byte> body = entry.TextStart < 0 ? default : _arena.AsSpan(entry.TextStart, entry.TextLength);
        if (!Utf8WhiteSpace.HasNonWhiteSpace(body) || _text.Stopped)
        {
            return;
        }

        _text.BeginParagraph(new ParagraphList(s_bullet, entry.Reply ? 1 : 0, ListId, 0));
        if (entry.Author >= 0 && _authorNames[entry.Author].Length > 0)
        {
            _text.Text(_authorNames[entry.Author], RunFlags.None);
            _text.Text(": "u8, RunFlags.None);
        }

        while (!body.IsEmpty)
        {
            int end = body.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? body : body[..end];
            _text.Text(line, RunFlags.None);
            body = end < 0 ? default : body[(end + 1)..];
            if (!body.IsEmpty)
            {
                _text.LineBreak();
            }
        }

        if (entry.Cut)
        {
            _text.Text("…"u8, RunFlags.None);
        }

        _text.EndParagraph();
    }

    private void WriteCountLines()
    {
        Span<byte> line = stackalloc byte[128];
        if (_dropped > 0 && Utf8.TryWrite(line, CultureInfo.InvariantCulture, $"> **[PptSight: {_dropped} more comments not written]**", out int length))
        {
            _text.WriteStatement(line[..length]);
        }

        if (_authorsPast > 0 && _authorMissed
            && Utf8.TryWrite(line, CultureInfo.InvariantCulture, $"> **[PptSight: the authors past the first {_limits.MaxCommentAuthors} have no name]**", out length))
        {
            _text.WriteStatement(line[..length]);
        }
    }

    private static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> text) => text.Trim((byte)' ');

    [StructLayout(LayoutKind.Auto)]
    private struct Entry
    {
        public int Author;
        public int TextStart;
        public int TextLength;
        public int Root;
        public int ParentIndex;
        public long Key;
        public long Parent;
        public bool Reply;
        public bool Cut;
    }
}
