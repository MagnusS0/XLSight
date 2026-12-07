using System.Text;
using DocSight.Internal.Numbering;
using DocSight.Internal.Styles;

namespace DocSight.Internal.Diagnostics;

/// <summary>
/// Counts list numbers the way anydoc does, next to the real counters, so that the deviation sidecar can name the markers whose
/// text differs (MD-LST-02, MD-LST-14). anydoc keeps one set of counters for each <c>w:num</c>, steps them only for levels with a
/// number format, honors <c>start</c> in a replacement level, and follows <c>numStyleLink</c> only through the numbering style.
/// </summary>
/// <remarks>
/// The class is a port of <c>numbering.rs</c> and <c>resolve_numbering</c> in anydoc (https://github.com/firecrawl/anydoc, MIT).
/// Only the diagnostics path uses it, so it allocates freely.
/// </remarks>
internal sealed class AnydocNumbering
{
    private readonly NumberingTable _table;
    private readonly StyleTable _styles;
    private readonly Dictionary<int, Counters> _counters = [];

    /// <summary>Creates the shadow counters of one conversion.</summary>
    public AnydocNumbering(NumberingTable table, StyleTable styles)
    {
        _table = table;
        _styles = styles;
    }

    /// <summary>The marker that anydoc writes for a numbered paragraph.</summary>
    /// <param name="Label">The number text that anydoc writes for an ordered level, such as <c>3.</c> or <c>1.2</c>, or an empty string for a bullet.</param>
    /// <param name="IsLiteral">Whether the label is text of the item: anydoc writes a bullet that carries it, and not a native number.</param>
    /// <param name="Rule">The contract rule that explains a difference to DocSight: the counters of [MD-LST-02], or the levels of [MD-LST-14].</param>
    public readonly record struct Marker(string Label, bool IsLiteral, string Rule);

    /// <summary>Resolves a paragraph like anydoc and steps its counters.</summary>
    /// <param name="directNumId">The <c>numId</c> of the paragraph's own <c>numPr</c>, or -1.</param>
    /// <param name="directLevel">The <c>ilvl</c> of the paragraph's own <c>numPr</c>, or -1.</param>
    /// <param name="paragraphStyle">The index of the style that applies to the paragraph, or -1.</param>
    /// <returns>The marker, or <see langword="null"/> when anydoc does not number the paragraph.</returns>
    public Marker? Resolve(int directNumId, int directLevel, int paragraphStyle)
    {
        int numId = directNumId;
        if (numId < 0 && paragraphStyle >= 0)
        {
            numId = _styles[paragraphStyle].NumId;
        }

        if (numId <= 0 || !_table.TryFindNum(numId, out int numIndex))
        {
            return null;
        }

        int level = directLevel >= 0 ? directLevel : Math.Max(LevelOfStyle(numIndex, paragraphStyle), 0);
        level = Math.Min(level, NumberingTable.LevelCount - 1);
        ref readonly LevelRecord definition = ref _table.AnydocLevel(numIndex, level, out int anydocStart);
        if (definition.Format == NumberFormat.None)
        {
            return null;
        }

        bool differentLevels = _table.AnydocSourceOf(numIndex) != _table.SourceOf(numIndex) || anydocStart != _table.StartOf(numIndex, level);
        string rule = differentLevels ? "MD-LST-14" : "MD-LST-02";
        if (definition.Format == NumberFormat.Bullet)
        {
            return new Marker(string.Empty, IsLiteral: false, rule);
        }

        Counters counters = _counters.TryGetValue(numId, out Counters? existing) ? existing : _counters[numId] = new Counters();
        int value = Next(counters, numIndex, level);
        string defaultLabel = Ordinal(definition.Format, value) + ".";
        string label = Composite(in definition, counters, numIndex, value) ?? defaultLabel;
        return new Marker(label, definition.Format != NumberFormat.Decimal || !string.Equals(label, defaultLabel, StringComparison.Ordinal), rule);
    }

    private static string Ordinal(NumberFormat format, int value)
    {
        Span<byte> text = stackalloc byte[32];
        int length = ListNumbering.WriteOrdinal(format, value, text);
        return Encoding.UTF8.GetString(text[..length]);
    }

    // The level that a paragraph style binds to, from the levels as anydoc reads them.
    private int LevelOfStyle(int numIndex, int style)
    {
        for (int level = 0; style >= 0 && level < NumberingTable.LevelCount; level++)
        {
            if (_table.AnydocLevel(numIndex, level, out _).PStyle == style)
            {
                return level;
            }
        }

        return -1;
    }

    private int Next(Counters counters, int numIndex, int level)
    {
        _ = _table.AnydocLevel(numIndex, level, out int start);
        if (!counters.Active[level])
        {
            counters.Value[level] = start;
            counters.Active[level] = true;
        }
        else if (counters.Value[level] < int.MaxValue)
        {
            counters.Value[level]++;
        }

        for (int deeper = level + 1; deeper < NumberingTable.LevelCount; deeper++)
        {
            int restart = _table.AnydocLevel(numIndex, deeper, out _).Restart;
            if (restart == LevelRecord.NoRestart || (restart > 0 && level < restart))
            {
                counters.Active[deeper] = false;
            }
        }

        return counters.Value[level];
    }

    // Returns the composite label, or null when the level has no number text.
    private string? Composite(in LevelRecord definition, Counters counters, int numIndex, int value)
    {
        ReadOnlySpan<byte> text = _table.TextOf(in definition);
        if (text.IsEmpty)
        {
            return null;
        }

        var label = new StringBuilder();
        for (int position = 0; position < text.Length;)
        {
            if (text[position] == (byte)'%' && position + 1 < text.Length && text[position + 1] is >= (byte)'1' and <= (byte)'9')
            {
                int referenced = text[position + 1] - '1';
                ref readonly LevelRecord other = ref _table.AnydocLevel(numIndex, referenced, out int start);
                NumberFormat format = definition.IsLegal || other.Format is NumberFormat.Bullet or NumberFormat.None ? NumberFormat.Decimal : other.Format;
                int shown = counters.Active[referenced] ? counters.Value[referenced] : start;
                label.Append(Ordinal(format, shown));
                position += 2;
                continue;
            }

            Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
            position += Math.Max(consumed, 1);
            if (!Rune.IsControl(rune))
            {
                label.Append(rune.ToString());
            }
        }

        return label.Length == 0 ? null : label.ToString();
    }

    private sealed class Counters
    {
        public int[] Value { get; } = new int[NumberingTable.LevelCount];

        public bool[] Active { get; } = new bool[NumberingTable.LevelCount];
    }
}
