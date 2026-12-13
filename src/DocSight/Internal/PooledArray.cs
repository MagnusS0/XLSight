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

    /// <summary>
    /// Grows <paramref name="array"/> when it has fewer than <paramref name="needed"/> items: to twice its length or
    /// <paramref name="needed"/>, whichever is larger, but at most <paramref name="max"/>. The first <paramref name="count"/> items are kept.
    /// </summary>
    public static void EnsureCapacity<T>(ref T[] array, int needed, int count, int max = int.MaxValue)
    {
        if (needed > array.Length)
        {
            Grow(ref array, Math.Min(max, Math.Max(array.Length * 2, needed)), count);
        }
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
