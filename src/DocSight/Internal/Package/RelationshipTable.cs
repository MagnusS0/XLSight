using System.Runtime.InteropServices;
using System.Text;
using Sight.Common.Xml;

namespace DocSight.Internal.Package;

/// <summary>
/// A compact, read-only table of the relationships of one part, keyed by relationship id.
/// </summary>
/// <remarks>
/// <para>
/// The table keeps only relationships that the converter can use: every external relationship,
/// and internal relationships of the kinds in <see cref="RelationshipKind"/> other than
/// <see cref="RelationshipKind.Other"/>, <see cref="RelationshipKind.Hyperlink"/> and <see cref="RelationshipKind.Image"/>. It drops
/// internal images, embedded objects, themes, settings, headers and footers.
/// </para>
/// <para>
/// Ids and targets share one byte array, and records hold offsets into it, so the table size grows
/// with the number of kept relationships and nothing else. Limits bound the record count and the
/// array size. Relationships after a limit are dropped and <see cref="IsIncomplete"/> is set. When
/// two relationships have the same id, the first one wins.
/// </para>
/// <para>
/// The reader matches elements by local name and does not resolve namespaces.
/// </para>
/// </remarks>
internal sealed class RelationshipTable
{
    private const int MinIndexSize = 8;

    private readonly byte[] _arena;
    private readonly Record[] _records;
    private readonly int[] _index;

    private RelationshipTable(byte[] arena, Record[] records, bool isIncomplete, int droppedCount = 0)
    {
        _arena = arena;
        _records = records;
        IsIncomplete = isIncomplete;
        DroppedCount = droppedCount;
        _index = BuildIndex(arena, records);
    }

    /// <summary>Gets a table with no relationships.</summary>
    public static RelationshipTable Empty { get; } = new([], [], isIncomplete: false);

    /// <summary>Gets an empty table for a part that could not be read.</summary>
    public static RelationshipTable Unreadable { get; } = new([], [], isIncomplete: true);

    /// <summary>Gets the number of relationships in the table.</summary>
    public int Count => _records.Length;

    /// <summary>
    /// Gets a value indicating whether relationships may be missing, because a limit dropped some,
    /// the part ended inside markup, or the part could not be read.
    /// </summary>
    public bool IsIncomplete { get; }

    /// <summary>Gets the number of relationships that a limit on their number or on the size of their ids and targets dropped (MD-LIM-01).</summary>
    public int DroppedCount { get; }

    /// <summary>Reads the relationships from a <c>.rels</c> part.</summary>
    /// <param name="part">The relationships part. The method reads it to the end.</param>
    /// <param name="limits">The record and size limits.</param>
    /// <returns>The table.</returns>
    public static RelationshipTable Read(XmlPart part, DocxLimits limits)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(limits);

        var records = new List<Record>();
        byte[] arena = new byte[256];
        int arenaLength = 0;
        bool dropped = false;
        int droppedCount = 0;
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
                droppedCount++;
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

        return new RelationshipTable(arena.AsSpan(0, arenaLength).ToArray(), [.. records], dropped || lexer.IsTruncated, droppedCount);
    }

    /// <summary>Looks up a relationship by id. The comparison is case-sensitive, as OPC requires.</summary>
    /// <param name="id">The relationship id as UTF-8.</param>
    /// <param name="relationship">The relationship when found.</param>
    /// <returns><see langword="true"/> when the table has a relationship with this id.</returns>
    public bool TryGet(ReadOnlySpan<byte> id, out Relationship relationship)
    {
        if (TryFind(id, out int record))
        {
            relationship = At(record);
            return true;
        }

        relationship = default;
        return false;
    }

    /// <summary>Looks up a relationship by id and returns its position in the table, which <see cref="At"/> turns into the relationship again.</summary>
    /// <param name="id">The relationship id as UTF-8.</param>
    /// <param name="record">The position of the relationship, from 0 to <see cref="Count"/> - 1, when found.</param>
    /// <returns><see langword="true"/> when the table has a relationship with this id.</returns>
    public bool TryFind(ReadOnlySpan<byte> id, out int record)
    {
        if (_records.Length > 0)
        {
            int mask = _index.Length - 1;
            for (int slot = (int)(Hash(id) & (uint)mask); ; slot = (slot + 1) & mask)
            {
                int entry = _index[slot];
                if (entry == 0)
                {
                    break;
                }

                ref readonly Record candidate = ref _records[entry - 1];
                if (_arena.AsSpan(candidate.IdStart, candidate.IdLength).SequenceEqual(id))
                {
                    record = entry - 1;
                    return true;
                }
            }
        }

        record = -1;
        return false;
    }

    /// <summary>Gets the relationship at a position that <see cref="TryFind"/> returned.</summary>
    /// <param name="record">The position.</param>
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

    // Reads the attributes of a Relationship start tag. Returns false for any other token, for a
    // relationship without an id or target, and for an internal relationship that the converter does not use.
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
        isExternal = lexer.TryGetAttribute(default, "TargetMode"u8, out ReadOnlySpan<byte> mode)
            && Ascii.EqualsIgnoreCase(mode, "External"u8);
        kind = KindOf(type);
        return isExternal || IsKeptInternal(kind);
    }

    private static bool IsKeptInternal(RelationshipKind kind) =>
        kind is not (RelationshipKind.Other or RelationshipKind.Hyperlink or RelationshipKind.Image);

    // The kind comes from the last segment of the type URI, so Transitional and Strict types
    // (".../2006/relationships/styles" and "http://purl.oclc.org/.../relationships/styles") match alike.
    private static RelationshipKind KindOf(ReadOnlySpan<byte> type)
    {
        ReadOnlySpan<byte> name = type[(type.LastIndexOf((byte)'/') + 1)..];
        return name switch
        {
            _ when name.SequenceEqual("officeDocument"u8) => RelationshipKind.OfficeDocument,
            _ when name.SequenceEqual("hyperlink"u8) => RelationshipKind.Hyperlink,
            _ when name.SequenceEqual("image"u8) => RelationshipKind.Image,
            _ when name.SequenceEqual("chart"u8) => RelationshipKind.Chart,
            _ when name.SequenceEqual("diagramData"u8) => RelationshipKind.DiagramData,
            _ when name.SequenceEqual("footnotes"u8) => RelationshipKind.Footnotes,
            _ when name.SequenceEqual("endnotes"u8) => RelationshipKind.Endnotes,
            _ when name.SequenceEqual("styles"u8) => RelationshipKind.Styles,
            _ when name.SequenceEqual("numbering"u8) => RelationshipKind.Numbering,
            _ => RelationshipKind.Other,
        };
    }

    // FNV-1a. The table holds at most a few thousand ids, so a simple hash is enough.
    private static uint Hash(ReadOnlySpan<byte> id)
    {
        uint hash = 2166136261;
        foreach (byte b in id)
        {
            hash = (hash ^ b) * 16777619;
        }

        return hash;
    }

    // Open addressing with at most half the slots used. A slot holds a record index plus one, and
    // zero means empty. A duplicate id is not indexed, so the first record wins.
    private static int[] BuildIndex(byte[] arena, Record[] records)
    {
        int size = MinIndexSize;
        while (size < records.Length * 2)
        {
            size *= 2;
        }

        int[] index = new int[size];
        int mask = size - 1;
        for (int i = 0; i < records.Length; i++)
        {
            ReadOnlySpan<byte> id = arena.AsSpan(records[i].IdStart, records[i].IdLength);
            int slot = (int)(Hash(id) & (uint)mask);
            bool duplicate = false;
            while (index[slot] != 0)
            {
                Record other = records[index[slot] - 1];
                if (arena.AsSpan(other.IdStart, other.IdLength).SequenceEqual(id))
                {
                    duplicate = true;
                    break;
                }

                slot = (slot + 1) & mask;
            }

            if (!duplicate)
            {
                index[slot] = i + 1;
            }
        }

        return index;
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Record(int IdStart, int IdLength, int TargetStart, int TargetLength, RelationshipKind Kind, bool IsExternal);
}
