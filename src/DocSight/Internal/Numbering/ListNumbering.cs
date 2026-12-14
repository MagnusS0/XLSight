using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using DocSight.Internal.Styles;
using Sight.Common.Markdown;

namespace DocSight.Internal.Numbering;

/// <summary>
/// Resolves the numbering of paragraphs and keeps the counters (MD-LST-01 to MD-LST-04, MD-LST-11, MD-LST-13, MD-LST-14).
/// </summary>
/// <remarks>
/// <para>
/// Counters belong to the abstract definition that holds the levels, so all numbering instances of one definition
/// share them, and they run through the whole document in the order in which the converter resolves paragraphs
/// (MD-LST-02). The state is two flat arrays of nine slots for each definition. Memory does not depend on the number of paragraphs.
/// </para>
/// <para>
/// A level is <em>active</em> once a paragraph has used it. Using a level makes every deeper level inactive when its
/// <c>lvlRestart</c> asks for it. An inactive level starts again at its start value, and the first use of a level
/// that has a <c>startOverride</c> sets the counter to the override value.
/// </para>
/// </remarks>
internal sealed class ListNumbering
{
    /// <summary>
    /// The <see cref="ListItemMarker.NumId"/> of the bullets of a SmartArt diagram (MD-SPC-09). A list identifier of a
    /// document is never negative, so no list of the document has this value.
    /// </summary>
    public const int SmartArtNumId = -1;

    private const int MaxNativeNumber = 999_999_999;

    private static readonly int[] s_romanValues = [1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1];
    private static readonly string[] s_romanNumerals = ["m", "cm", "d", "cd", "c", "xc", "l", "xl", "x", "ix", "v", "iv", "i"];

    private readonly NumberingTable _table;
    private readonly StyleTable _styles;
    private readonly int[] _values;
    private readonly bool[] _active;
    private readonly bool[] _applied;
    private int[]? _savedValues;
    private bool[]? _savedActive;
    private bool[]? _savedApplied;

    /// <summary>Creates the numbering state of one conversion.</summary>
    /// <param name="table">The numbering definitions.</param>
    /// <param name="styles">The styles, for numbering that a paragraph style carries.</param>
    public ListNumbering(NumberingTable table, StyleTable styles)
    {
        _table = table;
        _styles = styles;
        _values = new int[table.AbstractCount * NumberingTable.LevelCount];
        _active = new bool[_values.Length];
        _applied = new bool[table.OverrideCount];
    }

    /// <summary>Keeps a copy of the counters, so that <see cref="Restore"/> can undo the steps of a story that must not change them.</summary>
    /// <remarks>A header or footer uses the counters as they stand, and leaves them as it found them (MD-DOC-10).</remarks>
    public void Save()
    {
        _savedValues ??= new int[_values.Length];
        _savedActive ??= new bool[_active.Length];
        _savedApplied ??= new bool[_applied.Length];
        _values.CopyTo(_savedValues, 0);
        _active.CopyTo(_savedActive, 0);
        _applied.CopyTo(_savedApplied, 0);
    }

    /// <summary>Sets the counters back to the copy that <see cref="Save"/> made.</summary>
    public void Restore()
    {
        Debug.Assert(_savedValues is not null && _savedActive is not null && _savedApplied is not null, "Restore follows Save.");
        _savedValues.CopyTo(_values, 0);
        _savedActive.CopyTo(_active, 0);
        _savedApplied.CopyTo(_applied, 0);
    }

    /// <summary>Resolves the numbering of a paragraph and steps the counters.</summary>
    /// <param name="directNumId">The <c>numId</c> of the paragraph's own <c>numPr</c>, or -1 when it has none.</param>
    /// <param name="directLevel">The <c>ilvl</c> of the paragraph's own <c>numPr</c>, or -1 when it has none.</param>
    /// <param name="paragraphStyle">The index of the style that applies to the paragraph (MD-BLK-13), or -1.</param>
    /// <param name="marker">The marker to fill, or <see langword="null"/> to create it. The caller keeps one marker for each paragraph that is still open, so the next call does not overwrite the marker of another paragraph.</param>
    /// <returns>
    /// The filled <paramref name="marker"/>, or <see langword="null"/> when the paragraph is not numbered: it has no
    /// <c>numPr</c>, its <c>numId</c> is 0 or names no list, or its level has the format <c>none</c>.
    /// </returns>
    public ListItemMarker? Resolve(int directNumId, int directLevel, int paragraphStyle, ref ListItemMarker? marker)
    {
        Debug.Assert(marker is not { NumId: SmartArtNumId }, "A SmartArt marker is not a numbering slot.");
        int numId = directNumId;
        if (numId < 0 && paragraphStyle >= 0)
        {
            numId = _styles[paragraphStyle].NumId;
        }

        if (numId <= 0 || !_table.TryFindNum(numId, out int numIndex))
        {
            return null;
        }

        int level = directLevel >= 0 ? Math.Min(directLevel, NumberingTable.LevelCount - 1) : Math.Max(LevelOfStyleChain(numIndex, paragraphStyle), 0);
        int source = _table.SourceOf(numIndex);
        int value = Step(numIndex, source, level);
        ref readonly LevelRecord definition = ref _table.Level(numIndex, level, out _);
        if (definition.Format == NumberFormat.None)
        {
            return null;
        }

        marker ??= new ListItemMarker();
        Fill(marker, in definition, numIndex, source, level, value, numId);
        return marker;
    }

    // A style that is based on a level's bound style inherits that level. The nearest bound style wins.
    private int LevelOfStyleChain(int numIndex, int style)
    {
        for (int depth = 0; style >= 0 && depth < StyleTable.MaxChainDepth; depth++)
        {
            int level = _table.LevelOfStyle(numIndex, style);
            if (level >= 0)
            {
                return level;
            }

            style = _styles[style].BasedOn;
        }

        return -1;
    }

    internal static int WriteOrdinal(NumberFormat format, int value, Span<byte> destination)
    {
        switch (format)
        {
            case NumberFormat.LowerRoman or NumberFormat.UpperRoman when value is > 0 and <= 3999:
                int length = 0;
                for (int i = 0; i < s_romanValues.Length; i++)
                {
                    while (value >= s_romanValues[i])
                    {
                        value -= s_romanValues[i];
                        foreach (char c in s_romanNumerals[i])
                        {
                            destination[length++] = (byte)(format == NumberFormat.UpperRoman ? c - 32 : c);
                        }
                    }
                }

                return length;
            case NumberFormat.LowerLetter or NumberFormat.UpperLetter when value > 0:
                // Bijective base 26: 26 is z and 27 is aa. An int needs at most seven letters.
                Span<byte> letters = stackalloc byte[8];
                int count = 0;
                for (int n = value; n > 0; n /= 26)
                {
                    n--;
                    letters[count++] = (byte)((format == NumberFormat.UpperLetter ? 'A' : 'a') + (n % 26));
                }

                letters[..count].CopyTo(destination);
                destination[..count].Reverse();
                return count;
            default:
                value.TryFormat(destination, out int written, default, CultureInfo.InvariantCulture);
                return written;
        }
    }

    private int Step(int numIndex, int source, int level)
    {
        int slot = (source * NumberingTable.LevelCount) + level;
        _ = _table.Level(numIndex, level, out int overrideIndex);
        int start = _table.StartOf(numIndex, level);
        if (overrideIndex >= 0 && _table.Override(overrideIndex).StartOverride != OverrideRecord.NoStart && !_applied[overrideIndex])
        {
            // The first paragraph of this num at this level starts the count again (MD-LST-02).
            _applied[overrideIndex] = true;
            _values[slot] = start;
            _active[slot] = true;
        }
        else if (!_active[slot])
        {
            _values[slot] = start;
            _active[slot] = true;
        }
        else if (_values[slot] < int.MaxValue)
        {
            _values[slot]++;
        }

        for (int deeper = level + 1; deeper < NumberingTable.LevelCount; deeper++)
        {
            int restart = _table.RestartOf(numIndex, deeper);
            if (restart == LevelRecord.NoRestart || (restart > 0 && level < restart))
            {
                _active[(source * NumberingTable.LevelCount) + deeper] = false;
            }
        }

        return _values[slot];
    }

    private void Fill(ListItemMarker marker, in LevelRecord definition, int numIndex, int source, int level, int value, int numId)
    {
        marker.NumId = numId;
        marker.Level = level;
        if (definition.Format == NumberFormat.Bullet)
        {
            marker.Kind = MarkerKind.Bullet;
            marker.Number = 0;
            marker.LabelLength = 0;
            return;
        }

        marker.Number = value;
        Span<byte> defaultLabel = stackalloc byte[32];
        int defaultLength = WriteOrdinal(definition.Format, value, defaultLabel);
        defaultLabel[defaultLength++] = (byte)'.';
        Span<byte> label = marker.LabelBuffer;
        int length = BuildComposite(in definition, numIndex, source, level, value, label);
        if (length == 0)
        {
            defaultLabel[..defaultLength].CopyTo(label);
            length = defaultLength;
        }

        marker.LabelLength = length;
        bool isDefault = label[..length].SequenceEqual(defaultLabel[..defaultLength]);
        marker.Kind = definition.Format == NumberFormat.Decimal && isDefault && value <= MaxNativeNumber ? MarkerKind.Number : MarkerKind.Literal;
    }

    // Expands lvlText, whose %1 to %9 stand for the numbers of the levels 1 to 9. The text has no control characters.
    // The result never passes the label buffer: the expansion stops at the first piece that does not fit.
    private int BuildComposite(in LevelRecord definition, int numIndex, int source, int level, int value, Span<byte> label)
    {
        ReadOnlySpan<byte> text = _table.TextOf(in definition);
        int length = 0;
        int position = 0;
        Span<byte> number = stackalloc byte[24];
        while (position < text.Length)
        {
            if (text[position] == (byte)'%' && position + 1 < text.Length && text[position + 1] is >= (byte)'1' and <= (byte)'9')
            {
                int referenced = text[position + 1] - '1';
                NumberFormat format = definition.IsLegal ? NumberFormat.Decimal : FormatOf(numIndex, referenced);
                int written = WriteOrdinal(format, ValueOf(numIndex, source, referenced, level, value), number);
                if (length + written > label.Length)
                {
                    break;
                }

                number[..written].CopyTo(label[length..]);
                length += written;
                position += 2;
                continue;
            }

            OperationStatus status = Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
            position += Math.Max(consumed, 1);
            if (status != OperationStatus.Done)
            {
                rune = Rune.ReplacementChar;
            }
            else if (Rune.IsControl(rune))
            {
                continue;
            }

            if (length + rune.Utf8SequenceLength > label.Length)
            {
                break;
            }

            length += rune.EncodeToUtf8(label[length..]);
        }

        return length;
    }

    private NumberFormat FormatOf(int numIndex, int level)
    {
        NumberFormat format = _table.Level(numIndex, level, out _).Format;
        return format is NumberFormat.Bullet or NumberFormat.None ? NumberFormat.Decimal : format;
    }

    // The value that a level shows in a composite marker: the live counter, or the start value of a level that has not begun.
    private int ValueOf(int numIndex, int source, int referenced, int level, int value)
    {
        if (referenced == level)
        {
            return value;
        }

        int slot = (source * NumberingTable.LevelCount) + referenced;
        return _active[slot] ? _values[slot] : _table.StartOf(numIndex, referenced);
    }
}
