using System.Buffers;

namespace DocSight.Internal;

/// <summary>Grows and releases arrays that come from <see cref="ArrayPool{T}.Shared"/>.</summary>
internal static class PooledArray
{
    /// <summary>
    /// Replaces <paramref name="array"/> with a pooled array of at least <paramref name="capacity"/> items that starts with
    /// the first <paramref name="count"/> items of the old one, and returns the old one to the pool.
    /// </summary>
    public static void Grow<T>(ref T[] array, int capacity, int count)
    {
        T[] larger = ArrayPool<T>.Shared.Rent(capacity);
        array.AsSpan(0, count).CopyTo(larger);
        Release(ref array);
        array = larger;
    }

    /// <summary>Returns <paramref name="array"/> to the pool unless it is empty, and leaves an empty array in its place.</summary>
    public static void Release<T>(ref T[] array)
    {
        T[] old = array;
        array = [];
        if (old.Length > 0)
        {
            ArrayPool<T>.Shared.Return(old);
        }
    }
}
