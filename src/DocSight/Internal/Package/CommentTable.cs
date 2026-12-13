using System.Globalization;
using System.Text;
using Sight.Common.Xml;

namespace DocSight.Internal.Package;

/// <summary>
/// The comments of a document that have visible content, and the threads that link a reply to the comment that it answers.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Records"/> works as the note table does for notes: a blank comment takes no record, a reference gives a comment its number, and
/// the flags record whether a reference was shown. Comments have a number sequence of their own.
/// </para>
/// <para>
/// The threads come from the <c>commentsExtended</c> part. It names a comment by the <c>w14:paraId</c> of the last paragraph of the comment, and
/// a reply names its parent the same way. The probe of the comments part maps each paragraph id to its comment. Each map holds at most as many
/// entries as the record cap, and the entries after the cap are dropped.
/// </para>
/// <para>The table is not thread safe. <see cref="Dispose"/> returns the record array to the pool.</para>
/// </remarks>
internal sealed class CommentTable : IDisposable
{
    // A chain of replies longer than this, or a chain that loops, has no thread root.
    private const int MaxThreadSteps = 64;

    private readonly int _maxEntries;
    private readonly Dictionary<uint, uint> _parentParagraph = [];
    private readonly Dictionary<uint, int> _commentOfParagraph = [];
    private readonly Dictionary<int, uint> _paragraphOfComment = [];

    /// <summary>Creates an empty table.</summary>
    /// <param name="maxComments">The most records the table holds, and the most entries of each thread map.</param>
    public CommentTable(int maxComments)
    {
        _maxEntries = maxComments;
        Records = new NoteTable(maxComments);
    }

    /// <summary>Gets the records of the comments with visible content. A comment is a footnote record in this table.</summary>
    public NoteTable Records { get; }

    /// <summary>Reads the threads from a <c>commentsExtended</c> part. Elements and attributes match by local name.</summary>
    /// <param name="part">The part. The method reads it to the end.</param>
    public void ReadThreads(XmlPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        XmlLexer lexer = part.Lexer;
        while (part.Read())
        {
            if (lexer.Kind != XmlTokenKind.StartElement || !lexer.LocalName.SequenceEqual("commentEx"u8))
            {
                continue;
            }

            uint paragraph = 0;
            uint parent = 0;
            bool hasParagraph = false;
            bool hasParent = false;
            XmlAttributeReader attributes = lexer.Attributes;
            while (attributes.MoveNext())
            {
                if (attributes.LocalName.SequenceEqual("paraId"u8))
                {
                    hasParagraph = TryParseParagraphId(attributes.RawValue, out paragraph);
                }
                else if (attributes.LocalName.SequenceEqual("paraIdParent"u8))
                {
                    hasParent = TryParseParagraphId(attributes.RawValue, out parent);
                }
            }

            if (hasParagraph && hasParent && paragraph != parent && _parentParagraph.Count < _maxEntries)
            {
                _parentParagraph.TryAdd(paragraph, parent);
            }
        }
    }

    /// <summary>Records the paragraph id of the last paragraph of a comment that has a record.</summary>
    /// <param name="paragraph">The value of <c>w14:paraId</c>.</param>
    /// <param name="commentId">The value of <c>w:id</c> of the comment.</param>
    public void MapParagraph(uint paragraph, int commentId)
    {
        if (_commentOfParagraph.Count < _maxEntries && _commentOfParagraph.TryAdd(paragraph, commentId))
        {
            _paragraphOfComment.TryAdd(commentId, paragraph);
        }
    }

    /// <summary>Finds the first comment of the thread that a reply belongs to, by the links from each reply to its parent.</summary>
    /// <param name="commentId">The value of <c>w:id</c> of the comment.</param>
    /// <param name="rootId">The id of the comment at the start of the chain.</param>
    /// <returns>
    /// <see langword="true"/> when the comment is a reply whose chain of parents ends at a comment of the part. A chain that loops or that is longer
    /// than 64 links has no root.
    /// </returns>
    public bool TryFindThreadRoot(int commentId, out int rootId)
    {
        rootId = commentId;
        int current = commentId;
        for (int step = 0; step <= MaxThreadSteps; step++)
        {
            if (!_paragraphOfComment.TryGetValue(current, out uint paragraph)
                || !_parentParagraph.TryGetValue(paragraph, out uint parentParagraph)
                || !_commentOfParagraph.TryGetValue(parentParagraph, out int parent))
            {
                rootId = current;
                return current != commentId;
            }

            current = parent;
        }

        return false;
    }

    /// <summary>Removes every record. A comments part that cannot be read counts as absent.</summary>
    public void Clear()
    {
        Records.RemoveKind(endnote: false);
        _commentOfParagraph.Clear();
        _paragraphOfComment.Clear();
    }

    /// <summary>Removes the threads. A threads part that cannot be read counts as absent, so the list is flat.</summary>
    public void ClearThreads() => _parentParagraph.Clear();

    /// <inheritdoc/>
    public void Dispose() => Records.Dispose();

    /// <summary>Parses a paragraph id, a hexadecimal number of at most eight digits.</summary>
    /// <param name="rawValue">The raw attribute value.</param>
    /// <param name="value">The id.</param>
    /// <returns><see langword="true"/> when the value is a valid id.</returns>
    public static bool TryParseParagraphId(ReadOnlySpan<byte> rawValue, out uint value)
    {
        ReadOnlySpan<byte> text = rawValue.Trim(" \t\r\n"u8);
        if (text.IsEmpty || text.Length > 8)
        {
            value = 0;
            return false;
        }

        Span<char> chars = stackalloc char[8];
        int length = Encoding.ASCII.GetChars(text, chars);
        return uint.TryParse(chars[..length], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
    }
}
