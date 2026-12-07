using System.Buffers;

namespace DocSight.Internal.Markdown;

/// <summary>
/// The bookmark names of one conversion that an internal link has named (linked) or that the reader has passed without an anchor (passed).
/// A bookmark whose name is linked gets an anchor, and a link to a passed name is plain text (MD-LNK-04).
/// </summary>
/// <remarks>
/// The table is open addressing over 64-bit hashes of the name bytes, with one flag byte for each slot. It starts with 256 slots and doubles up to
/// twice the capacity rounded up to a power of two (16,384 slots for the default of 8,192 names), so it is never more than half full. The flag array
/// comes from the pool. The hash arrays are ordinary arrays: no other code rents <see cref="ulong"/> arrays, so a pool would only keep the outgrown
/// ones, a chain of 2 to 64 KiB for each conversion on each thread, for the process to hold. A full table records no new name: <see cref="Dropped"/> counts the calls that it refused. A link to a name that the table
/// does not hold gets no anchor later, and a bookmark whose name the table does not hold gets no anchor, so later links to it stay links.
/// The hash is not cryptographic and the table does not compare names: two names with one hash are one name, which can write one anchor
/// that nothing targets or turn one link into text. An attacker gains nothing by it.
/// </remarks>
internal sealed class LinkTargetTable : IDisposable
{
    /// <summary>The default of the most names that the table holds.</summary>
    public const int DefaultMaxNames = 8192;

    private const int InitialSlots = 256;
    private const byte Linked = 1;
    private const byte Passed = 2;

    private readonly int _maxNames;
    private ulong[] _hashes = [];
    private byte[] _flags = [];
    private int _slots;
    private int _count;

    /// <summary>Creates a table.</summary>
    /// <param name="maxNames">The most names that the table holds. At least 1.</param>
    public LinkTargetTable(int maxNames = DefaultMaxNames)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxNames, 1);
        _maxNames = maxNames;
    }

    /// <summary>Gets the number of names in the table.</summary>
    public int Count => _count;

    /// <summary>Gets the number of slots that the table uses now. It is 0 until the first name.</summary>
    public int Slots => _slots;

    /// <summary>Gets the number of calls that the table refused because it was full. A name that is refused twice counts twice.</summary>
    public int Dropped { get; private set; }

    /// <summary>Records that a link that shows text has named the name.</summary>
    /// <returns><see langword="false"/> when the name is new and the table is full.</returns>
    public bool MarkLinked(ReadOnlySpan<byte> name) => Mark(name, Linked);

    /// <summary>Records that the reader has passed a bookmark with this name without writing an anchor.</summary>
    /// <returns><see langword="false"/> when the name is new and the table is full.</returns>
    public bool MarkPassed(ReadOnlySpan<byte> name) => Mark(name, Passed);

    /// <summary>Tests whether a link has named the name.</summary>
    public bool IsLinked(ReadOnlySpan<byte> name) => Has(name, Linked);

    /// <summary>Tests whether the reader has passed a bookmark with this name without writing an anchor.</summary>
    public bool IsPassed(ReadOnlySpan<byte> name) => Has(name, Passed);

    /// <summary>Returns the arrays to the pool.</summary>
    public void Dispose()
    {
        if (_slots > 0)
        {
            ArrayPool<byte>.Shared.Return(_flags);
        }

        _hashes = [];
        _flags = [];
        _slots = 0;
        _count = 0;
    }

    private bool Mark(ReadOnlySpan<byte> name, byte flag)
    {
        if (name.IsEmpty)
        {
            return true;
        }

        ulong hash = Hash(name);
        if (_slots > 0)
        {
            int found = Find(hash);
            if (_flags[found] != 0)
            {
                _flags[found] |= flag;
                return true;
            }
        }

        if (_count == _maxNames)
        {
            Dropped++;
            return false;
        }

        if (_slots == 0)
        {
            Allocate(InitialSlots);
        }
        else if ((_count + 1) * 2 > _slots)
        {
            Grow();
        }

        int slot = Find(hash);
        _hashes[slot] = hash;
        _flags[slot] = flag;
        _count++;
        return true;
    }

    private bool Has(ReadOnlySpan<byte> name, byte flag) =>
        _slots > 0 && !name.IsEmpty && (_flags[Find(Hash(name))] & flag) != 0;

    // The slot of the hash, or the empty slot where it belongs. The table is at most half full, so the probe ends.
    private int Find(ulong hash)
    {
        int mask = _slots - 1;
        int slot = (int)(hash >> 20) & mask;
        while (_flags[slot] != 0 && _hashes[slot] != hash)
        {
            slot = (slot + 1) & mask;
        }

        return slot;
    }

    private void Allocate(int slots)
    {
        _hashes = new ulong[slots];
        _flags = ArrayPool<byte>.Shared.Rent(slots);
        _flags.AsSpan(0, slots).Clear();
        _slots = slots;
    }

    private void Grow()
    {
        ulong[] oldHashes = _hashes;
        byte[] oldFlags = _flags;
        int oldSlots = _slots;
        Allocate(oldSlots * 2);
        for (int i = 0; i < oldSlots; i++)
        {
            if (oldFlags[i] != 0)
            {
                int slot = Find(oldHashes[i]);
                _hashes[slot] = oldHashes[i];
                _flags[slot] = oldFlags[i];
            }
        }

        ArrayPool<byte>.Shared.Return(oldFlags);
    }

    // FNV-1a over the bytes, then the finalizer of MurmurHash3, so that the bits that Find uses depend on every byte.
    private static ulong Hash(ReadOnlySpan<byte> name)
    {
        ulong hash = 14695981039346656037UL;
        foreach (byte b in name)
        {
            hash = (hash ^ b) * 1099511628211UL;
        }

        hash ^= hash >> 33;
        hash *= 0xff51afd7ed558ccdUL;
        hash ^= hash >> 33;
        hash *= 0xc4ceb9fe1a85ec53UL;
        hash ^= hash >> 33;
        return hash;
    }
}
