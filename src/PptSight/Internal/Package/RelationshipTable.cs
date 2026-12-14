using System.Text;
using System.Runtime.InteropServices;
using Sight.Common.Xml;

namespace PptSight.Internal.Package;

/// <summary>
/// A compact, read-only table of the relationships of one part, keyed by relationship id.
/// </summary>
/// <remarks>
/// <para>
/// The table keeps only relationships that the converter can use: every external relationship, and internal
/// relationships of the kinds in <see cref="RelationshipKind"/> other than <see cref="RelationshipKind.Other"/>.
/// </para>
/// <para>
/// Ids and targets share one byte array, and records hold offsets into it, so the table size grows
/// with the number of kept relationships and nothing else. Limits bound the record count and the
/// array size. Relationships after a limit are dropped and <see cref="IsIncomplete"/> is set. When
/// two relationships have the same id, the first one wins.
/// </para>
/// <para>The reader matches elements by local name and does not resolve namespaces.</para>
/// </remarks>
internal sealed class RelationshipTable
{
    private readonly byte[] _arena;
    private readonly Record[] _records;
    private readonly int[] _index;

    private RelationshipTable(byte[] arena, Record[] records, bool isIncomplete, bool droppedByLimit = false)
    {
        DroppedByLimit = droppedByLimit;
        _arena = arena;
        _records = records;
        IsIncomplete = isIncomplete;
        _index = IdIndex.Build(arena, records);
    }

    public static RelationshipTable Empty { get; } = new([], [], isIncomplete: false);

    /// <summary>Gets an empty table for a part that could not be read.</summary>
    public static RelationshipTable Unreadable { get; } = new([], [], isIncomplete: true);

    public int Count => _records.Length;

    /// <summary>
    /// Gets a value indicating whether relationships may be missing, because a limit dropped some,
    /// the part ended inside markup, or the part could not be read.
    /// </summary>
    public bool IsIncomplete { get; }

    /// <summary>Gets a value indicating whether a record or size limit dropped relationships. A table that is only damaged does not set it.</summary>
    public bool DroppedByLimit { get; }

    /// <summary>Reads the relationships from a <c>.rels</c> part.</summary>
    /// <param name="part">The relationships part. The method reads it to the end.</param>
    /// <param name="limits">The record and size limits.</param>
    /// <returns>The table.</returns>
    public static RelationshipTable Read(XmlPart part, PptxLimits limits)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(limits);

        var records = new List<Record>();
        byte[] arena = new byte[256];
        int arenaLength = 0;
        bool dropped = false;
        XmlLexer lexer = part.Lexer;

        while (part.Read())
        {
            if (!TryReadRelationship(lexer, out ReadOnlySpan<byte> rawId, out ReadOnlySpan<byte> rawTarget, out RelationshipKind kind, out bool isExternal))
            {
                continue;
            }

            // After the first drop every later relationship is dropped too, so the kept set is a
            // prefix of the part and does not depend on the size of the dropped entries.
            if (dropped
                || records.Count >= limits.MaxRelationships
                || (long)arenaLength + rawId.Length + rawTarget.Length > limits.MaxRelationshipArenaBytes)
            {
                dropped = true;
                continue;
            }

            if (arena.Length - arenaLength < rawId.Length + rawTarget.Length)
            {
                Array.Resize(ref arena, Math.Max(arena.Length * 2, arenaLength + rawId.Length + rawTarget.Length));
            }

            int idStart = arenaLength;
            arenaLength += Utf8XmlText.Decode(rawId, arena.AsSpan(arenaLength));
            int idLength = arenaLength - idStart;
            int targetStart = arenaLength;
            arenaLength += Utf8XmlText.Decode(rawTarget, arena.AsSpan(arenaLength));
            records.Add(new Record(idStart, idLength, targetStart, arenaLength - targetStart, kind, isExternal));
        }

        if (records.Count == 0 && !dropped && !lexer.IsTruncated)
        {
            return Empty;
        }

        return new RelationshipTable(arena.AsSpan(0, arenaLength).ToArray(), [.. records], dropped || lexer.IsTruncated, dropped);
    }

    /// <summary>Looks up a relationship by id. The comparison is case-sensitive, as OPC requires.</summary>
    /// <param name="id">The relationship id as UTF-8.</param>
    /// <param name="relationship">The relationship when found.</param>
    /// <returns><see langword="true"/> when the table has a relationship with this id.</returns>
    public bool TryGet(ReadOnlySpan<byte> id, out Relationship relationship)
    {
        if (IdIndex.TryFind(_arena, _records, _index, id, out int found))
        {
            ref readonly Record entry = ref _records[found];
            relationship = new Relationship(entry.Kind, entry.IsExternal, _arena.AsSpan(entry.TargetStart, entry.TargetLength));
            return true;
        }

        relationship = default;
        return false;
    }

    /// <summary>Gets the relationship at a position, in document order.</summary>
    /// <param name="record">The position, from 0 to <see cref="Count"/> - 1.</param>
    /// <returns>The relationship. Its target stays valid as long as the table.</returns>
    public Relationship At(int record)
    {
        ref readonly Record entry = ref _records[record];
        return new Relationship(entry.Kind, entry.IsExternal, _arena.AsSpan(entry.TargetStart, entry.TargetLength));
    }

    /// <summary>Finds the first relationship of a kind.</summary>
    /// <param name="kind">The kind to find.</param>
    /// <param name="internalOnly">Whether to skip external relationships.</param>
    /// <param name="relationship">The first matching relationship, in document order.</param>
    /// <returns><see langword="true"/> when one exists.</returns>
    public bool TryGetFirst(RelationshipKind kind, bool internalOnly, out Relationship relationship)
    {
        foreach (ref readonly Record record in _records.AsSpan())
        {
            if (record.Kind == kind && !(internalOnly && record.IsExternal))
            {
                relationship = new Relationship(record.Kind, record.IsExternal, _arena.AsSpan(record.TargetStart, record.TargetLength));
                return true;
            }
        }

        relationship = default;
        return false;
    }

    // Reads a Relationship start tag that the table keeps. Returns false for any other token, for a relationship without an id or target,
    // and for an internal relationship that the converter does not use.
    private static bool TryReadRelationship(XmlLexer lexer, out ReadOnlySpan<byte> id, out ReadOnlySpan<byte> target, out RelationshipKind kind, out bool isExternal)
    {
        kind = RelationshipKind.Other;
        isExternal = false;
        id = default;
        target = default;
        if (lexer.Kind != XmlTokenKind.StartElement
            || !lexer.LocalName.SequenceEqual("Relationship"u8)
            || !lexer.TryGetAttribute(default, "Id"u8, out id)
            || !lexer.TryGetAttribute(default, "Target"u8, out target)
            || id.IsEmpty
            || id.Length > ushort.MaxValue)
        {
            return false;
        }

        lexer.TryGetAttribute(default, "Type"u8, out ReadOnlySpan<byte> type);
        isExternal = lexer.TryGetAttribute(default, "TargetMode"u8, out ReadOnlySpan<byte> mode) && IsExternalMode(mode);
        kind = KindOf(type);
        return isExternal || kind != RelationshipKind.Other;
    }

    // The mode is read as the XML reader reads it: a character reference that spells "External" counts.
    private static bool IsExternalMode(ReadOnlySpan<byte> mode)
    {
        if (!Utf8XmlText.NeedsDecoding(mode))
        {
            return Ascii.EqualsIgnoreCase(mode, "External"u8);
        }

        Span<byte> decoded = mode.Length <= 128 ? stackalloc byte[128] : new byte[mode.Length];
        return Ascii.EqualsIgnoreCase(decoded[..Utf8XmlText.Decode(mode, decoded)], "External"u8);
    }

    // The kind comes from the last segment of the type URI, so Transitional and Strict types
    // (".../2006/relationships/slide" and "http://purl.oclc.org/.../relationships/slide") match alike.
    private static RelationshipKind KindOf(ReadOnlySpan<byte> type)
    {
        if (Utf8XmlText.NeedsDecoding(type))
        {
            Span<byte> decoded = type.Length <= 256 ? stackalloc byte[256] : new byte[type.Length];
            return KindOfType(decoded[..Utf8XmlText.Decode(type, decoded)]);
        }

        return KindOfType(type);
    }

    // The modern comments have the last segment of the legacy ones, and tell by the Office namespace of the type.
    private static RelationshipKind KindOfType(ReadOnlySpan<byte> type)
    {
        RelationshipKind kind = KindOfName(LastSegment(type));
        return kind == RelationshipKind.Comments && type.IndexOf("schemas.microsoft.com/office/"u8) >= 0 ? RelationshipKind.ModernComments : kind;
    }

    private static ReadOnlySpan<byte> LastSegment(ReadOnlySpan<byte> type) => type[(type.LastIndexOf((byte)'/') + 1)..];

    private static RelationshipKind KindOfName(ReadOnlySpan<byte> name) => name switch
    {
        _ when name.SequenceEqual("officeDocument"u8) => RelationshipKind.OfficeDocument,
        _ when name.SequenceEqual("slide"u8) => RelationshipKind.Slide,
        _ when name.SequenceEqual("slideLayout"u8) => RelationshipKind.SlideLayout,
        _ when name.SequenceEqual("slideMaster"u8) => RelationshipKind.SlideMaster,
        _ when name.SequenceEqual("image"u8) => RelationshipKind.Image,
        _ when name.SequenceEqual("video"u8) => RelationshipKind.Video,
        _ when name.SequenceEqual("audio"u8) => RelationshipKind.Audio,
        _ when name.SequenceEqual("media"u8) => RelationshipKind.Media,
        _ when name.SequenceEqual("notesSlide"u8) => RelationshipKind.NotesSlide,
        _ when name.SequenceEqual("notesMaster"u8) => RelationshipKind.NotesMaster,
        _ when name.SequenceEqual("chart"u8) => RelationshipKind.Chart,
        _ when name.SequenceEqual("chartEx"u8) => RelationshipKind.ChartEx,
        _ when name.SequenceEqual("diagramData"u8) => RelationshipKind.DiagramData,
        _ when name.SequenceEqual("comments"u8) => RelationshipKind.Comments,
        _ when name.SequenceEqual("commentAuthors"u8) => RelationshipKind.CommentAuthors,
        _ when name.SequenceEqual("authors"u8) => RelationshipKind.Authors,
        _ => RelationshipKind.Other,
    };

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Record(int IdStart, int IdLength, int TargetStart, int TargetLength, RelationshipKind Kind, bool IsExternal) : IIdRecord;
}
