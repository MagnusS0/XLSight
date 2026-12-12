namespace DocSight.Internal.Xml;

/// <summary>
/// The prefix bindings that are in scope at the current element, kept as a stack. An element
/// records <see cref="Count"/> before it declares its namespaces and calls <see cref="Truncate"/>
/// with that value when it closes.
/// </summary>
/// <remarks>
/// A 32-entry direct-mapped cache answers repeated lookups of the same prefix. Any change to the
/// bindings clears the cache.
/// </remarks>
internal sealed class NamespaceScope
{
    /// <summary>The most bindings in scope at once. A document root declares about 30.</summary>
    public const int MaxBindings = 256;

    private const int InitialBindings = 32;
    private const int CacheSize = 32;
    private static readonly ulong s_xmlPrefix = NameKey.Of("xml"u8);

    // Both binding arrays start small and double up to MaxBindings entries.
    private ulong[] _bindingKeys = new ulong[InitialBindings];
    private NsClass[] _bindingClasses = new NsClass[InitialBindings];
    private readonly ulong[] _cacheKeys = new ulong[CacheSize];
    private readonly NsClass[] _cacheClasses = new NsClass[CacheSize];
    private uint _cacheValid;

    public int Count { get; private set; }

    /// <summary>Adds a binding. The empty prefix (key 0) is the default namespace.</summary>
    /// <returns><see langword="false"/> when <see cref="MaxBindings"/> bindings are in scope.</returns>
    public bool TryAdd(ulong prefixKey, NsClass cls)
    {
        if (Count == MaxBindings)
        {
            return false;
        }

        if (Count == _bindingKeys.Length)
        {
            int length = Math.Min(MaxBindings, _bindingKeys.Length * 2);
            Array.Resize(ref _bindingKeys, length);
            Array.Resize(ref _bindingClasses, length);
        }

        _bindingKeys[Count] = prefixKey;
        _bindingClasses[Count] = cls;
        Count++;
        _cacheValid = 0;
        return true;
    }

    /// <summary>Removes the bindings added after <see cref="Count"/> was <paramref name="count"/>.</summary>
    public void Truncate(int count)
    {
        if (count < Count)
        {
            Count = count;
            _cacheValid = 0;
        }
    }

    /// <summary>Finds the class that a prefix is bound to, scanning the newest binding first.</summary>
    /// <returns><see cref="NsClass.Unbound"/> when the prefix is not declared.</returns>
    public NsClass Resolve(ulong prefixKey)
    {
        if (prefixKey == s_xmlPrefix)
        {
            return NsClass.Xml;
        }

        int slot = (int)((prefixKey * 0x9E3779B97F4A7C15UL) >> 59);
        uint bit = 1u << slot;
        if ((_cacheValid & bit) != 0 && _cacheKeys[slot] == prefixKey)
        {
            return _cacheClasses[slot];
        }

        NsClass result = NsClass.Unbound;
        for (int i = Count - 1; i >= 0; i--)
        {
            if (_bindingKeys[i] == prefixKey)
            {
                result = _bindingClasses[i];
                break;
            }
        }

        _cacheKeys[slot] = prefixKey;
        _cacheClasses[slot] = result;
        _cacheValid |= bit;
        return result;
    }
}
