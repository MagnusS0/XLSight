using System.Runtime.InteropServices;
using DocSight.Internal.Package;
using DocSight.Internal.Xml;
using Sight.Common.Xml;

namespace DocSight.Internal.Styles;

/// <summary>
/// The styles of a document: a flat table that the body pass queries by style id without walking
/// <c>basedOn</c> chains.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Read"/> reads <c>word/styles.xml</c> once and then links the styles. The link step
/// walks the <c>basedOn</c> chain of each style one time and stores the folded result in the
/// style's <see cref="StyleRecord"/>: the toggle parity, the heading level, the quote or code class
/// and the numbering binding. A chain that contains a cycle, or that is longer than
/// <see cref="MaxChainDepth"/> styles, ends where the cycle or the limit starts. Such a chain
/// never throws and sets <see cref="StyleRecord.IsChainCut"/>.
/// </para>
/// <para>
/// Limits bound the number of styles and the size of the id arena. After a limit, the table drops all later
/// styles, so the kept styles are a prefix of the part, and <see cref="IsIncomplete"/> is set. When
/// two styles have the same id, the first one wins.
/// </para>
/// <para>
/// A style that is missing from the table behaves as if the document did not define it. Callers pass
/// <c>-1</c> for "no style".
/// </para>
/// </remarks>
internal sealed class StyleTable
{
    /// <summary>The most styles that one <c>basedOn</c> chain contributes. A longer chain is cut.</summary>
    public const int MaxChainDepth = 64;

    /// <summary>The longest style id, in decoded bytes. A style with a longer id is ignored.</summary>
    public const int MaxIdBytes = 255;

    // A raw id with entity references is decoded on the stack, so its raw form has a bound.
    private const int MaxRawIdBytes = 1024;
    private const int MinIndexSize = 8;

    private readonly byte[] _arena;
    private readonly StyleRecord[] _records;
    private readonly int[] _index;

    internal StyleTable(byte[] arena, StyleRecord[] records, RunToggles docDefaults, bool isIncomplete, int droppedCount = 0)
    {
        _arena = arena;
        _records = records;
        DocDefaultToggles = docDefaults;
        IsIncomplete = isIncomplete;
        DroppedCount = droppedCount;
        DefaultParagraphStyle = -1;
        DefaultCharacterStyle = -1;
        _index = BuildIndex(arena, records);
        Link();
    }

    /// <summary>Gets a table with no styles.</summary>
    public static StyleTable Empty { get; } = new([], [], RunToggles.None, isIncomplete: false);

    /// <summary>Gets an empty table for a part that could not be read.</summary>
    public static StyleTable Unreadable { get; } = new([], [], RunToggles.None, isIncomplete: true);

    /// <summary>Gets the number of styles in the table.</summary>
    public int Count => _records.Length;

    /// <summary>
    /// Gets a value indicating whether styles or style properties may be missing, because a limit dropped
    /// some, the part ended inside markup, a start tag was too large to read, or the part could not be read.
    /// </summary>
    public bool IsIncomplete { get; }

    /// <summary>Gets the number of styles that a limit on the number of styles or on the size of their ids dropped (MD-LIM-01).</summary>
    public int DroppedCount { get; }

    /// <summary>Gets the number of styles whose <c>basedOn</c> chain contains a cycle.</summary>
    public int CyclicStyleCount { get; private set; }

    /// <summary>Gets the number of styles whose <c>basedOn</c> chain is longer than <see cref="MaxChainDepth"/> and has no cycle.</summary>
    public int OverlongChainCount { get; private set; }

    /// <summary>Gets the number of styles that resolve to a heading.</summary>
    public int HeadingStyleCount { get; private set; }

    /// <summary>
    /// Gets the toggles that <c>docDefaults</c> (<c>w:rPrDefault</c>) sets to true. They are the base
    /// that style parity flips (MD-INL-01).
    /// </summary>
    public RunToggles DocDefaultToggles { get; }

    /// <summary>
    /// Gets the index of the default paragraph style, which is the first paragraph style with
    /// <c>w:default</c> set, or -1 (MD-BLK-13).
    /// </summary>
    public int DefaultParagraphStyle { get; private set; }

    /// <summary>Gets a value indicating whether any style is a code style, so that a paragraph can be code (MD-BLK-12).</summary>
    public bool HasCodeStyle
    {
        get
        {
            for (int i = 0; i < _records.Length; i++)
            {
                if (_records[i].Class == StyleClass.Code)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Gets the index of the default character style, or -1.</summary>
    public int DefaultCharacterStyle { get; private set; }

    /// <summary>Gets the style at <paramref name="index"/>.</summary>
    /// <param name="index">An index that <see cref="TryFind"/> returned.</param>
    public ref readonly StyleRecord this[int index] => ref _records[index];

    /// <summary>Reads the styles part and links the styles.</summary>
    /// <param name="part">The styles part. The method reads it to the end.</param>
    /// <param name="limits">The style and size limits.</param>
    /// <param name="reader">A reader to reuse for the part, or <see langword="null"/> to create one. A reader is about 14 KiB, so a conversion shares one.</param>
    /// <returns>The linked table.</returns>
    /// <exception cref="DocSightException">The part has an unsupported encoding or is damaged, or its elements nest deeper than the reader allows.</exception>
    public static StyleTable Read(XmlPart part, DocxLimits limits, OoxmlReader? reader = null)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(limits);
        return new StyleTableBuilder(part, limits, reader).Build();
    }

    /// <summary>Finds a style by the value of a <c>w:pStyle</c>, <c>w:rStyle</c> or <c>w:basedOn</c> attribute.</summary>
    /// <param name="rawId">The raw attribute value as UTF-8. Entity references are decoded here. The comparison is case-sensitive.</param>
    /// <param name="index">The index of the style, or -1.</param>
    /// <returns><see langword="true"/> when the table has a style with this id.</returns>
    public bool TryFind(ReadOnlySpan<byte> rawId, out int index)
    {
        index = -1;
        if (_records.Length == 0 || rawId.IsEmpty)
        {
            return false;
        }

        if (!Utf8XmlText.NeedsDecoding(rawId))
        {
            return Lookup(_arena, _records, _index, rawId, out index);
        }

        if (rawId.Length > MaxRawIdBytes)
        {
            return false;
        }

        Span<byte> decoded = stackalloc byte[MaxRawIdBytes];
        int length = Utf8XmlText.Decode(rawId, decoded);
        return Lookup(_arena, _records, _index, decoded[..length], out index);
    }

    /// <summary>Gets the index of the style that applies to a paragraph: the given style, or the default paragraph style when there is none.</summary>
    /// <param name="paragraphStyle">The index of the <c>w:pStyle</c> style, or -1 when the paragraph has none or the style is unknown.</param>
    /// <returns>The index, or -1 when the document has no default paragraph style either.</returns>
    public int EffectiveParagraphStyle(int paragraphStyle) =>
        (uint)paragraphStyle < (uint)_records.Length ? paragraphStyle : DefaultParagraphStyle;

    /// <summary>
    /// Gets what the style name of a paragraph says about quote and code, through the <c>basedOn</c> chain (MD-BLK-11, MD-BLK-12). A paragraph with
    /// no style uses the default paragraph style (MD-BLK-13). The caller decides whether a heading or a list item takes precedence.
    /// </summary>
    /// <param name="paragraphStyle">The index of the <c>w:pStyle</c> style, or -1.</param>
    /// <returns><see cref="StyleClass.Quote"/>, <see cref="StyleClass.Code"/> or <see cref="StyleClass.None"/>.</returns>
    public StyleClass BlockClass(int paragraphStyle)
    {
        int style = EffectiveParagraphStyle(paragraphStyle);
        return style >= 0 && _records[style].Class is StyleClass.Quote or StyleClass.Code ? _records[style].Class : StyleClass.None;
    }

    /// <summary>
    /// Gets the heading level of a paragraph, 0 for body text (MD-BLK-01, MD-BLK-13).
    /// </summary>
    /// <param name="paragraphStyle">The index of the <c>w:pStyle</c> style, or -1.</param>
    /// <param name="directHeadingLevel">
    /// The level from a direct <c>w:outlineLvl</c> as <see cref="OoxmlValues.TryParseOutlineAsHeadingLevel"/>
    /// gives it (0 to 9), or -1 when the paragraph has none.
    /// </param>
    /// <returns>
    /// The style's level, unless the paragraph has a direct level and the style does not take its level from a
    /// name. A paragraph in <c>heading N</c> or <c>Title</c> ignores a direct level. A paragraph in a built-in
    /// table of contents entry style (<c>toc 1</c> to <c>toc 9</c>) is body text, whatever level it inherits or sets.
    /// </returns>
    public int HeadingLevel(int paragraphStyle, int directHeadingLevel)
    {
        int style = EffectiveParagraphStyle(paragraphStyle);
        if (style >= 0 && _records[style].IsTocEntry)
        {
            return 0;
        }

        if (style >= 0 && _records[style].HeadingFromName)
        {
            return _records[style].HeadingLevel;
        }

        if (directHeadingLevel >= 0)
        {
            return directHeadingLevel;
        }

        return style >= 0 ? _records[style].HeadingLevel : 0;
    }

    /// <summary>
    /// Gets the toggles of a paragraph before any character style or direct formatting: <c>docDefaults</c>
    /// XOR the parity of the paragraph style chain. A paragraph with no style uses the default paragraph style (MD-BLK-13).
    /// </summary>
    /// <param name="paragraphStyle">The index of the <c>w:pStyle</c> style, or -1.</param>
    public RunToggles ParagraphBase(int paragraphStyle)
    {
        int style = EffectiveParagraphStyle(paragraphStyle);
        return style >= 0 ? DocDefaultToggles ^ _records[style].Parity : DocDefaultToggles;
    }

    /// <summary>Resolves the toggle properties of a run. The method does not allocate.</summary>
    /// <param name="paragraphStyle">The index of the paragraph's <c>w:pStyle</c> style, or -1.</param>
    /// <param name="characterStyle">The index of the run's <c>w:rStyle</c> style, or -1.</param>
    /// <param name="direct">The toggles that the run sets in its own <c>w:rPr</c>.</param>
    /// <returns>The effective toggles.</returns>
    public ResolvedRunProperties ResolveRun(int paragraphStyle, int characterStyle, in DirectRunProperties direct) =>
        ResolveRun(ParagraphBase(paragraphStyle), characterStyle, in direct);

    /// <summary>
    /// Resolves the toggle properties of a run when the caller already has the paragraph base from
    /// <see cref="ParagraphBase"/>. The effective value is the paragraph base XOR the parity of the
    /// character style chain, with each directly specified toggle replaced by its direct value (MD-INL-01).
    /// A run with no character style uses the default character style.
    /// </summary>
    /// <param name="paragraphBase">The value that <see cref="ParagraphBase"/> returned for the paragraph.</param>
    /// <param name="characterStyle">The index of the run's <c>w:rStyle</c> style, or -1.</param>
    /// <param name="direct">The toggles that the run sets in its own <c>w:rPr</c>.</param>
    /// <returns>The effective toggles.</returns>
    public ResolvedRunProperties ResolveRun(RunToggles paragraphBase, int characterStyle, in DirectRunProperties direct)
    {
        int style = (uint)characterStyle < (uint)_records.Length ? characterStyle : DefaultCharacterStyle;
        RunToggles inherited = style >= 0 ? paragraphBase ^ _records[style].Parity : paragraphBase;
        RunToggles effective = (inherited & ~direct.Mask) | (direct.Values & direct.Mask);
        return new ResolvedRunProperties(effective, paragraphBase);
    }

    private static bool Lookup(byte[] arena, StyleRecord[] records, int[] index, ReadOnlySpan<byte> id, out int found)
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

            ref readonly StyleRecord record = ref records[entry - 1];
            if (arena.AsSpan(record.IdStart, record.IdLength).SequenceEqual(id))
            {
                found = entry - 1;
                return true;
            }
        }
    }

    // FNV-1a. A document has at most a few thousand style ids, so a simple hash is enough.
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
    // zero means empty. A duplicate id is not indexed, so the first style wins.
    private static int[] BuildIndex(byte[] arena, StyleRecord[] records)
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
                ref readonly StyleRecord other = ref records[index[slot] - 1];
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

    // Resolves every basedOn reference to an index, then folds each style's chain into its record.
    // The body pass does one lookup per style and never walks a chain.
    private void Link()
    {
        for (int i = 0; i < _records.Length; i++)
        {
            ref StyleRecord record = ref _records[i];
            record.BasedOn = record.BasedOnLength > 0
                && Lookup(_arena, _records, _index, _arena.AsSpan(record.BasedOnStart, record.BasedOnLength), out int parent)
                    ? parent
                    : -1;
            if (record.IsDefault)
            {
                if (record.Kind == StyleKind.Paragraph && DefaultParagraphStyle < 0)
                {
                    DefaultParagraphStyle = i;
                }
                else if (record.Kind == StyleKind.Character && DefaultCharacterStyle < 0)
                {
                    DefaultCharacterStyle = i;
                }
            }
        }

        // A stamp marks the styles that the current walk has visited, so that a cycle ends the walk.
        int[] visited = new int[_records.Length];
        for (int i = 0; i < _records.Length; i++)
        {
            FoldChain(i, visited);
        }
    }

    // Folds the chain of style `start` child-first. A walk stops at a cycle or at MaxChainDepth styles.
    private void FoldChain(int start, int[] visited)
    {
        var fold = new ChainFold();
        bool cut = false;
        int hops = 0;
        for (int node = start; node >= 0;)
        {
            if (visited[node] == start + 1)
            {
                CyclicStyleCount++;
                cut = true;
                break;
            }

            if (hops == MaxChainDepth)
            {
                OverlongChainCount++;
                cut = true;
                break;
            }

            visited[node] = start + 1;
            hops++;
            fold.Add(in _records[node]);
            node = _records[node].BasedOn;
        }

        ref StyleRecord result = ref _records[start];
        result.Parity = fold.Parity;
        result.IsChainCut = cut;
        result.NumId = fold.NumId;
        result.Ilvl = fold.Ilvl;
        if (result.OwnNameClass == StyleClass.TocEntry)
        {
            // A table of contents entry style inherits an outline level from styles such as `Heading 11` in files that
            // LibreOffice writes. The entry is still not a heading (MD-BLK-01).
            result.IsTocEntry = true;
            result.AnydocHeadingLevel = fold.AnydocLevel;
            result.HeadingLevel = 0;
            result.HeadingFromName = false;
            result.Class = StyleClass.TocEntry;
            return;
        }

        result.HeadingLevel = (byte)fold.Level;
        result.HeadingFromName = fold.FromName;
        result.Class = fold.Level > 0 ? (fold.IsTitle ? StyleClass.Title : StyleClass.Heading) : fold.Block;
        if (fold.Level > 0)
        {
            HeadingStyleCount++;
        }
    }

    // The values that one walk up a basedOn chain collects. For each property the first style that
    // specifies it wins, except toggles, which combine by XOR. anydoc does the same walks (heading_level,
    // block_style, style_num_pr and run_toggles in src/formats/docx/styles.rs,
    // https://github.com/firecrawl/anydoc), but it fails on a cycle and DocSight cuts the chain.
    [StructLayout(LayoutKind.Auto)]
    private struct ChainFold
    {
        private bool _headingKnown;
        private bool _anydocKnown;

        public ChainFold()
        {
            NumId = StyleRecord.NoNumId;
            Ilvl = StyleRecord.NoIlvl;
        }

        public RunToggles Parity { get; private set; }

        public int Level { get; private set; }

        public byte AnydocLevel { get; private set; }

        public bool FromName { get; private set; }

        public bool IsTitle { get; private set; }

        public StyleClass Block { get; private set; }

        public int NumId { get; private set; }

        public sbyte Ilvl { get; private set; }

        public void Add(in StyleRecord style)
        {
            Parity ^= style.OwnToggles;
            if (!_anydocKnown)
            {
                if (style.OwnAnydocNameLevel > 0)
                {
                    AnydocLevel = style.OwnAnydocNameLevel;
                    _anydocKnown = true;
                }
                else if (style.OwnOutline != 0)
                {
                    AnydocLevel = style.OwnOutline > 0 ? (byte)style.OwnOutline : (byte)0;
                    _anydocKnown = true;
                }
            }

            if (!_headingKnown)
            {
                if (style.OwnNameClass is StyleClass.Heading or StyleClass.Title)
                {
                    Level = style.OwnNameLevel;
                    FromName = true;
                    IsTitle = style.OwnNameClass == StyleClass.Title;
                    _headingKnown = true;
                }
                else if (style.OwnOutline != 0)
                {
                    // An outline level of 9 or more is body text and stops the search.
                    Level = style.OwnOutline > 0 ? style.OwnOutline : 0;
                    _headingKnown = true;
                }
            }

            if (Block == StyleClass.None && style.OwnNameClass is StyleClass.Quote or StyleClass.Code)
            {
                Block = style.OwnNameClass;
            }

            if (NumId == StyleRecord.NoNumId)
            {
                NumId = style.OwnNumId;
            }

            if (Ilvl == StyleRecord.NoIlvl)
            {
                Ilvl = style.OwnIlvl;
            }
        }
    }
}
