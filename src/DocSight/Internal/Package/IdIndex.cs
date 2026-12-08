namespace DocSight.Internal.Package;

/// <summary>
/// An open-addressing index over the ids of a record array. A slot holds a record index plus one,
/// and zero means empty. At most half the slots are used. A duplicate id is not indexed, so the first record wins.
/// </summary>
internal static class IdIndex
{
    private const int MinSize = 8;

    /// <summary>Builds the index of <paramref name="records"/>.</summary>
    /// <typeparam name="TRecord">The record type.</typeparam>
    /// <param name="arena">The bytes that hold the ids.</param>
    /// <param name="records">The records.</param>
    /// <returns>The slots.</returns>
    public static int[] Build<TRecord>(byte[] arena, TRecord[] records)
        where TRecord : struct, IIdRecord
    {
        int size = MinSize;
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
                ref readonly TRecord other = ref records[index[slot] - 1];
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

    /// <summary>Finds the record with an id.</summary>
    /// <typeparam name="TRecord">The record type.</typeparam>
    /// <param name="arena">The bytes that hold the ids.</param>
    /// <param name="records">The records that <paramref name="index"/> was built from.</param>
    /// <param name="index">The slots from <see cref="Build{TRecord}"/>.</param>
    /// <param name="id">The id to find.</param>
    /// <param name="found">The record position, or -1.</param>
    /// <returns><see langword="true"/> when a record has this id.</returns>
    public static bool TryFind<TRecord>(byte[] arena, TRecord[] records, int[] index, ReadOnlySpan<byte> id, out int found)
        where TRecord : struct, IIdRecord
    {
        int mask = index.Length - 1;
        for (int slot = (int)(Hash(id) & (uint)mask); ; slot = (slot + 1) & mask)
        {
            int entry = index[slot];
            if (entry == 0)
            {
                found = -1;
                return false;
            }

            ref readonly TRecord record = ref records[entry - 1];
            if (arena.AsSpan(record.IdStart, record.IdLength).SequenceEqual(id))
            {
                found = entry - 1;
                return true;
            }
        }
    }

    // FNV-1a. The tables hold at most a few thousand ids, so a simple hash is enough.
    private static uint Hash(ReadOnlySpan<byte> id)
    {
        uint hash = 2166136261;
        foreach (byte b in id)
        {
            hash = (hash ^ b) * 16777619;
        }

        return hash;
    }
}
