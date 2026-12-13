namespace DocSight.Internal.Xml;

/// <summary>Packs an XML name into a 64-bit key so that names compare with one integer compare.</summary>
internal static class NameKey
{
    private const ulong FnvOffset = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    /// <summary>
    /// Returns the key of <paramref name="name"/>. A name of up to eight bytes is packed
    /// little-endian and is exact. A longer name is hashed with FNV-1a and has its top bit set, so
    /// two different long names can collide.
    /// </summary>
    /// <remarks>The empty name has key 0, which is also the key of the default-namespace prefix.</remarks>
    public static ulong Of(ReadOnlySpan<byte> name)
    {
        if (name.Length <= 8)
        {
            ulong packed = 0;
            for (int i = 0; i < name.Length; i++)
            {
                packed |= (ulong)name[i] << (8 * i);
            }

            return packed;
        }

        ulong hash = FnvOffset;
        foreach (byte b in name)
        {
            hash = (hash ^ b) * FnvPrime;
        }

        return hash | (1UL << 63);
    }
}
