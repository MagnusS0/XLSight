using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Numbering;

/// <summary>
/// The numbering definitions of a document in flat tables: abstract definitions with nine levels each, numbering
/// instances (<c>w:num</c>) and their level overrides. The body pass queries the table by <c>numId</c> and never walks a chain.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Read"/> reads <c>word/numbering.xml</c> once and then links it. The link step resolves the <c>w:pStyle</c>
/// ids of the levels to style indexes, resolves each <c>numStyleLink</c> chain to the abstract definition that holds
/// the levels (MD-LST-14), and builds the lookup indexes. A chain with a cycle, or a link that names no style or no list,
/// ends at the definition where it starts and never throws.
/// </para>
/// <para>
/// Limits bound the number of definitions, instances and overrides, and the size of the text arena. A part that passes a
/// limit throws <see cref="DocSightException"/> with <see cref="DocSightErrorKind.LimitExceeded"/>: a table that
/// dropped definitions would number the list items that survive wrongly, which is worse than no output (MD-LIM-07).
/// When two definitions have the same id, the last one wins, as in anydoc.
/// </para>
/// </remarks>
internal sealed class NumberingTable
{
    /// <summary>The number of levels of a definition. A paragraph with a higher <c>ilvl</c> uses the last level.</summary>
    public const int LevelCount = 9;

    /// <summary>The most bytes of <c>w:lvlText</c> that the table keeps for a level. A longer text is cut at a character boundary.</summary>
    public const int MaxLevelTextBytes = 96;

    /// <summary>The longest style id that a level or a link can name, in decoded bytes. A longer id names no style.</summary>
    public const int MaxStyleIdBytes = StyleTable.MaxIdBytes;

    private const int MinIndexSize = 8;

    private readonly byte[] _arena;
    private readonly AbstractRecord[] _abstracts;
    private readonly LevelRecord[] _levels;
    private readonly NumRecord[] _nums;
    private readonly OverrideRecord[] _overrides;
    private readonly LevelRecord[] _replacements;
    private readonly int[] _abstractIds;
    private readonly int[] _numIds;
    private readonly int[] _abstractIndex;
    private readonly int[] _numIndex;

    internal NumberingTable(
        byte[] arena,
        AbstractRecord[] abstracts,
        LevelRecord[] levels,
        NumRecord[] nums,
        OverrideRecord[] overrides,
        LevelRecord[] replacements,
        bool isIncomplete,
        StyleTable styles)
    {
        _arena = arena;
        _abstracts = abstracts;
        _levels = levels;
        _nums = nums;
        _overrides = overrides;
        _replacements = replacements;
        IsIncomplete = isIncomplete;
        _abstractIds = [.. abstracts.Select(static a => a.Id)];
        _numIds = [.. nums.Select(static n => n.Id)];
        _abstractIndex = BuildIndex(_abstractIds);
        _numIndex = BuildIndex(_numIds);
        Link(styles);
    }

    /// <summary>Gets a table with no definitions.</summary>
    public static NumberingTable Empty { get; } = new([], [], [], [], [], [], isIncomplete: false, StyleTable.Empty);

    /// <summary>Gets an empty table for a part that could not be read.</summary>
    public static NumberingTable Unreadable { get; } = new([], [], [], [], [], [], isIncomplete: true, StyleTable.Empty);

    /// <summary>Gets the number of abstract definitions.</summary>
    public int AbstractCount => _abstracts.Length;

    /// <summary>Gets the number of numbering instances.</summary>
    public int NumCount => _nums.Length;

    /// <summary>Gets the number of level overrides.</summary>
    public int OverrideCount => _overrides.Length;

    /// <summary>Gets a value indicating whether definitions may be missing, because the part ended inside markup, a start tag was too large to read, or the part could not be read.</summary>
    public bool IsIncomplete { get; }

    /// <summary>Gets the number of definitions whose <c>numStyleLink</c> chain has a cycle.</summary>
    public int CyclicLinkCount { get; private set; }

    /// <summary>Reads the numbering part and links it.</summary>
    /// <param name="part">The numbering part. The method reads it to the end.</param>
    /// <param name="limits">The count and size limits.</param>
    /// <param name="styles">The styles of the document, for the style links.</param>
    /// <param name="reader">A reader to reuse for the part, or <see langword="null"/> to create one. A reader is about 14 KiB, so a conversion shares one.</param>
    /// <returns>The linked table.</returns>
    /// <exception cref="DocSightException">
    /// The part has an unsupported encoding or is damaged, its elements nest deeper than the reader allows, or it passes a limit.
    /// </exception>
    public static NumberingTable Read(XmlPart part, DocxLimits limits, StyleTable styles, OoxmlReader? reader = null)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(styles);
        return new NumberingTableBuilder(part, limits, styles, reader).Build();
    }

    /// <summary>Finds a numbering instance by its <c>numId</c>.</summary>
    /// <param name="numId">The id.</param>
    /// <param name="numIndex">The index of the instance, or -1.</param>
    /// <returns><see langword="true"/> when the instance exists and its abstract definition exists too.</returns>
    public bool TryFindNum(int numId, out int numIndex)
    {
        numIndex = -1;
        if (_nums.Length == 0 || !Lookup(_numIndex, _numIds, numId, out int found) || _nums[found].Abstract < 0)
        {
            return false;
        }

        numIndex = found;
        return true;
    }

    /// <summary>Gets the index of the definition that holds the levels of an instance, and that owns its counters.</summary>
    public int SourceOf(int numIndex) => _abstracts[_nums[numIndex].Abstract].Source;

    /// <summary>Gets the level that applies to an instance: its replacement level when it has one, otherwise the level of the definition.</summary>
    /// <param name="numIndex">The index from <see cref="TryFindNum"/>.</param>
    /// <param name="level">The level 0 to 8.</param>
    /// <param name="overrideIndex">The index of the override of this level, or -1. It tells the caller about <c>startOverride</c>.</param>
    public ref readonly LevelRecord Level(int numIndex, int level, out int overrideIndex)
    {
        ref readonly NumRecord num = ref _nums[numIndex];
        overrideIndex = -1;
        for (int i = 0; i < num.OverrideCount; i++)
        {
            if (_overrides[num.FirstOverride + i].Level == level)
            {
                overrideIndex = num.FirstOverride + i;
                int replacement = _overrides[overrideIndex].Replacement;
                if (replacement >= 0)
                {
                    return ref _replacements[replacement];
                }

                break;
            }
        }

        return ref _levels[(_abstracts[num.Abstract].Source * LevelCount) + level];
    }

    /// <summary>Gets an override.</summary>
    public ref readonly OverrideRecord Override(int index) => ref _overrides[index];

    /// <summary>Gets the <c>w:lvlText</c> of a level.</summary>
    public ReadOnlySpan<byte> TextOf(in LevelRecord level) => _arena.AsSpan(level.TextStart, level.TextLength);

    /// <summary>Finds the level of an instance that <c>w:pStyle</c> binds to a paragraph style (MD-LST-13).</summary>
    /// <param name="numIndex">The index from <see cref="TryFindNum"/>.</param>
    /// <param name="style">The index of the paragraph style, or -1.</param>
    /// <returns>The level 0 to 8, or -1 when no level names the style.</returns>
    public int LevelOfStyle(int numIndex, int style)
    {
        if (style < 0)
        {
            return -1;
        }

        for (int level = 0; level < LevelCount; level++)
        {
            if (Level(numIndex, level, out _).PStyle == style)
            {
                return level;
            }
        }

        return -1;
    }

    private static int[] BuildIndex(int[] ids)
    {
        int size = MinIndexSize;
        while (size < ids.Length * 2)
        {
            size *= 2;
        }

        int[] index = new int[size];
        int mask = size - 1;
        for (int i = 0; i < ids.Length; i++)
        {
            int slot = Hash(ids[i]) & mask;
            while (index[slot] != 0 && ids[index[slot] - 1] != ids[i])
            {
                slot = (slot + 1) & mask;
            }

            // The last definition with an id wins.
            index[slot] = i + 1;
        }

        return index;
    }

    private static bool Lookup(int[] index, int[] ids, int id, out int found)
    {
        int mask = index.Length - 1;
        for (int slot = Hash(id) & mask; ; slot = (slot + 1) & mask)
        {
            int entry = index[slot];
            if (entry == 0)
            {
                found = -1;
                return false;
            }

            if (ids[entry - 1] == id)
            {
                found = entry - 1;
                return true;
            }
        }
    }

    private static int Hash(int id) => (int)((uint)id * 2654435761u >> 8);

    private void Link(StyleTable styles)
    {
        for (int i = 0; i < _nums.Length; i++)
        {
            ref NumRecord num = ref _nums[i];
            num.Abstract = num.AbstractId >= 0 && Lookup(_abstractIndex, _abstractIds, num.AbstractId, out int abstractIndex) ? abstractIndex : -1;
        }

        for (int i = 0; i < _levels.Length; i++)
        {
            ResolveStyle(ref _levels[i], styles);
        }

        for (int i = 0; i < _replacements.Length; i++)
        {
            ResolveStyle(ref _replacements[i], styles);
        }

        ResolveSources(styles);
    }

    private void ResolveStyle(ref LevelRecord level, StyleTable styles)
    {
        level.PStyle = level.PStyleLength > 0 && styles.TryFind(_arena.AsSpan(level.PStyleStart, level.PStyleLength), out int style) ? style : -1;
    }

    // Each numStyleLink names a numbering style. The style's numPr names a w:num, and that num names the definition
    // that holds the levels. When the style has no numPr, the definition whose styleLink names the style holds them.
    // anydoc takes only the first way, so the table also keeps the definition that it would use, for the deviation sidecar.
    private void ResolveSources(StyleTable styles)
    {
        int[] next = new int[_abstracts.Length];
        int[] strictNext = new int[_abstracts.Length];
        for (int i = 0; i < _abstracts.Length; i++)
        {
            next[i] = -1;
            strictNext[i] = -1;
            if (_abstracts[i].NumStyleLinkLength > 0)
            {
                strictNext[i] = LinkedByNumber(i, styles);
                next[i] = strictNext[i] >= 0 ? strictNext[i] : LinkedByStyleLink(i);
            }
        }

        // A stamp marks the definitions that the current walk has visited, so that a cycle ends the walk.
        int[] visited = new int[_abstracts.Length];
        for (int start = 0; start < _abstracts.Length; start++)
        {
            _abstracts[start].Source = Follow(next, visited, start, start + 1, countCycle: true);
            _abstracts[start].AnydocSource = Follow(strictNext, visited, start, _abstracts.Length + start + 1, countCycle: false);
        }
    }

    private int Follow(int[] next, int[] visited, int start, int stamp, bool countCycle)
    {
        int current = start;
        visited[start] = stamp;
        while (next[current] >= 0)
        {
            int following = next[current];
            if (visited[following] == stamp)
            {
                if (countCycle)
                {
                    CyclicLinkCount++;
                }

                return start;
            }

            visited[following] = stamp;
            current = following;
        }

        return current;
    }

    private int LinkedByNumber(int index, StyleTable styles)
    {
        ReadOnlySpan<byte> styleId = _arena.AsSpan(_abstracts[index].NumStyleLinkStart, _abstracts[index].NumStyleLinkLength);
        return styles.TryFind(styleId, out int style) && styles[style].NumId > 0 && TryFindNum(styles[style].NumId, out int numIndex)
            ? _nums[numIndex].Abstract
            : -1;
    }

    private int LinkedByStyleLink(int index)
    {
        ReadOnlySpan<byte> styleId = _arena.AsSpan(_abstracts[index].NumStyleLinkStart, _abstracts[index].NumStyleLinkLength);
        for (int i = 0; i < _abstracts.Length; i++)
        {
            if (_abstracts[i].StyleLinkLength > 0 && _arena.AsSpan(_abstracts[i].StyleLinkStart, _abstracts[i].StyleLinkLength).SequenceEqual(styleId))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Gets the start value of a level of an instance: the <c>startOverride</c> of its override, otherwise the start of the level of the
    /// definition. A replacement level does not change it (MD-LST-14).
    /// </summary>
    /// <param name="numIndex">The index from <see cref="TryFindNum"/>.</param>
    /// <param name="level">The level 0 to 8.</param>
    public int StartOf(int numIndex, int level)
    {
        _ = Level(numIndex, level, out int overrideIndex);
        return overrideIndex >= 0 && _overrides[overrideIndex].StartOverride != OverrideRecord.NoStart
            ? _overrides[overrideIndex].StartOverride
            : _levels[(_abstracts[_nums[numIndex].Abstract].Source * LevelCount) + level].Start;
    }

    /// <summary>Gets the <c>lvlRestart</c> of a level of an instance, from the definition. A replacement level does not change it (MD-LST-14).</summary>
    /// <param name="numIndex">The index from <see cref="TryFindNum"/>.</param>
    /// <param name="level">The level 0 to 8.</param>
    public int RestartOf(int numIndex, int level) =>
        _levels[(_abstracts[_nums[numIndex].Abstract].Source * LevelCount) + level].Restart;

    /// <summary>Gets the index of the definition that anydoc would take the levels from: the same as <see cref="SourceOf"/> without the <c>styleLink</c> fallback and without cycle handling. The deviation sidecar uses it.</summary>
    /// <param name="numIndex">The index from <see cref="TryFindNum"/>.</param>
    public int AnydocSourceOf(int numIndex) => _abstracts[_nums[numIndex].Abstract].AnydocSource;

    /// <summary>Gets the level of an instance as anydoc reads it: a replacement level with its own start, and the levels of <see cref="AnydocSourceOf"/>.</summary>
    /// <param name="numIndex">The index from <see cref="TryFindNum"/>.</param>
    /// <param name="level">The level 0 to 8.</param>
    /// <param name="start">The start value, with <c>startOverride</c> applied last as anydoc does.</param>
    public ref readonly LevelRecord AnydocLevel(int numIndex, int level, out int start)
    {
        ref readonly LevelRecord own = ref Level(numIndex, level, out int overrideIndex);
        ref readonly LevelRecord result = ref own;
        bool replaced = overrideIndex >= 0 && _overrides[overrideIndex].Replacement >= 0;
        if (!replaced)
        {
            result = ref _levels[(AnydocSourceOf(numIndex) * LevelCount) + level];
        }

        start = overrideIndex >= 0 && _overrides[overrideIndex].StartOverride != OverrideRecord.NoStart ? _overrides[overrideIndex].StartOverride : result.Start;
        return ref result;
    }
}
