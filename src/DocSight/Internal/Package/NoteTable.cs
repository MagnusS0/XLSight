using System.Buffers;

namespace DocSight.Internal.Package;

/// <summary>
/// The footnotes and endnotes of a document that have visible content, sorted by kind and id (D5). A blank note takes no record, so blank
/// notes cannot use up the cap, and the first non-blank definition of an id wins.
/// </summary>
/// <remarks>
/// <para>
/// The table starts with room for 128 records and doubles up to the cap, from the array pool. At the default cap of 16,384 notes it is 192 KiB.
/// An insert keeps the order. Notes usually come in order of id, so an insert is an append, and a hostile order costs a copy of at most
/// the table for each insert.
/// </para>
/// <para>The table is not thread safe. <see cref="Dispose"/> returns its array to the pool.</para>
/// </remarks>
internal sealed class NoteTable : IDisposable
{
    private const int InitialCapacity = 128;

    private readonly int _maxNotes;
    private NoteRecord[] _records;
    private int _count;
    private int _lastNumber;

    /// <summary>Creates an empty table.</summary>
    /// <param name="maxNotes">The most records the table holds (<see cref="DocxLimits.MaxNotes"/>).</param>
    public NoteTable(int maxNotes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxNotes);
        // The number of a note is a ushort (NoteRecord), so a table cannot hold more records than a number can name.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxNotes, ushort.MaxValue);
        _maxNotes = maxNotes;
        _records = [];
    }

    /// <summary>Gets the number of records.</summary>
    public int Count => _count;

    /// <summary>Gets a value indicating whether a note was left out because the table was full.</summary>
    public bool Capped { get; private set; }

    /// <summary>Gets a value indicating whether the table has no record.</summary>
    public bool IsEmpty => _count == 0;

    /// <summary>Gets the record at <paramref name="index"/>, from <see cref="TryFind"/> or from the range of <see cref="Count"/>.</summary>
    /// <param name="index">The index in the sorted table.</param>
    public ref NoteRecord this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return ref _records[index];
        }
    }

    /// <summary>Tests whether the table has a record of the given kind.</summary>
    /// <param name="endnote"><see langword="true"/> for an endnote.</param>
    public bool HasKind(bool endnote)
    {
        // Footnotes sort before endnotes, so the first and the last record tell.
        if (_count == 0)
        {
            return false;
        }

        return endnote ? _records[_count - 1].IsEndnote : !_records[0].IsEndnote;
    }

    /// <summary>Adds the record of a note with visible content.</summary>
    /// <param name="endnote"><see langword="true"/> for an endnote.</param>
    /// <param name="id">The value of <c>w:id</c>.</param>
    /// <param name="ordinal">The position of the note element in its part.</param>
    public NoteAddResult TryAdd(bool endnote, int id, uint ordinal)
    {
        int index = Search(endnote, id);
        if (index >= 0)
        {
            return NoteAddResult.Duplicate;
        }

        if (_count >= _maxNotes)
        {
            Capped = true;
            return NoteAddResult.Capped;
        }

        index = ~index;
        if (_count == _records.Length)
        {
            Grow();
        }

        if (index < _count)
        {
            Array.Copy(_records, index, _records, index + 1, _count - index);
        }

        _records[index] = new NoteRecord
        {
            Id = id,
            Ordinal = ordinal,
            Flags = endnote ? NoteFlags.Endnote : NoteFlags.None,
        };
        _count++;
        return NoteAddResult.Added;
    }

    /// <summary>Finds the record of a note.</summary>
    /// <param name="endnote"><see langword="true"/> for an endnote.</param>
    /// <param name="id">The value of <c>w:id</c>.</param>
    /// <param name="index">The index of the record, for the indexer.</param>
    /// <returns><see langword="true"/> when the note has a record.</returns>
    public bool TryFind(bool endnote, int id, out int index)
    {
        index = Search(endnote, id);
        if (index >= 0)
        {
            return true;
        }

        index = -1;
        return false;
    }

    /// <summary>Gives out the next number of the sequence that footnotes and endnotes share (MD-NOTE-01).</summary>
    public int IssueNumber() => ++_lastNumber;

    /// <summary>Marks the definition of a note as written.</summary>
    /// <param name="index">The index of the record.</param>
    public void MarkWritten(int index) => this[index].Flags |= NoteFlags.Written;

    /// <summary>Removes the records of one kind. A part that cannot be read counts as absent.</summary>
    /// <param name="endnote"><see langword="true"/> for the endnotes.</param>
    public void RemoveKind(bool endnote)
    {
        int kept = 0;
        for (int i = 0; i < _count; i++)
        {
            if (_records[i].IsEndnote != endnote)
            {
                _records[kept++] = _records[i];
            }
        }

        _count = kept;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        NoteRecord[] records = _records;
        _records = [];
        _count = 0;
        if (records.Length > 0)
        {
            ArrayPool<NoteRecord>.Shared.Return(records);
        }
    }

    // A binary search over (kind, id). A miss returns the complement of the insert position.
    private int Search(bool endnote, int id)
    {
        int low = 0;
        int high = _count - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) >> 1);
            ref readonly NoteRecord record = ref _records[middle];
            int order = record.IsEndnote == endnote ? record.Id.CompareTo(id) : (record.IsEndnote ? 1 : -1);
            if (order == 0)
            {
                return middle;
            }

            if (order < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return ~low;
    }

    private void Grow()
    {
        int size = Math.Min(Math.Max(InitialCapacity, _records.Length * 2), _maxNotes);
        NoteRecord[] larger = ArrayPool<NoteRecord>.Shared.Rent(size);
        Array.Copy(_records, larger, _count);
        if (_records.Length > 0)
        {
            ArrayPool<NoteRecord>.Shared.Return(_records);
        }

        _records = larger;
    }
}
