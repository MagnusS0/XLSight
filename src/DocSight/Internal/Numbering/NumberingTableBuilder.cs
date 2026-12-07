using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using Sight.Common.Xml;

namespace DocSight.Internal.Numbering;

/// <summary>
/// Reads a numbering part with <see cref="OoxmlReader"/> and collects the records for a <see cref="NumberingTable"/>.
/// The builder visits only the elements it needs and hides the children of every other element.
/// </summary>
/// <remarks>
/// Visited paths: <c>numbering/abstractNum/{styleLink, numStyleLink, lvl/{start, numFmt, lvlRestart, pStyle, isLgl, lvlText}}</c>
/// and <c>numbering/num/{abstractNumId, lvlOverride/{startOverride, lvl/{...}}}</c>. The first element of each name
/// in a level counts. A <c>w:lvl</c> with the same <c>ilvl</c> as an earlier one replaces it.
/// </remarks>
internal sealed class NumberingTableBuilder
{
    // The deepest visited path is numbering/num/lvlOverride/lvl/numFmt: five levels.
    private const int SectionSlots = 8;
    private const int StartSeen = 1;
    private const int FormatSeen = 2;
    private const int RestartSeen = 4;
    private const int LegalSeen = 8;
    private const int StyleSeen = 16;
    private const int TextSeen = 32;

    private readonly OoxmlReader _reader;
    private readonly DocxLimits _limits;
    private readonly StyleTable _styles;
    private readonly Section[] _sections = new Section[SectionSlots];

    private AbstractRecord[] _abstracts = new AbstractRecord[8];
    private int _abstractCount;
    private LevelRecord[] _levels = new LevelRecord[8 * NumberingTable.LevelCount];
    private NumRecord[] _nums = new NumRecord[8];
    private int _numCount;
    private OverrideRecord[] _overrides = new OverrideRecord[8];
    private int _overrideCount;
    private LevelRecord[] _replacements = new LevelRecord[8];
    private int _replacementCount;

    private byte[] _arena = new byte[512];
    private int _arenaLength;

    private bool _abstractActive;
    private bool _numActive;
    private int _overrideIndex = -1;
    private LevelRecord _level;
    private int _levelIndex = -1;
    private int _seenMask;

    public NumberingTableBuilder(XmlPart part, DocxLimits limits, StyleTable styles, OoxmlReader? reader)
    {
        _reader = OoxmlReader.Bind(reader, part);
        _limits = limits;
        _styles = styles;
    }

    private enum Section : byte
    {
        None,
        Numbering,
        Abstract,
        AbstractLevel,
        Num,
        Override,
        OverrideLevel,
    }

    public NumberingTable Build()
    {
        while (_reader.Read())
        {
            if (_reader.Kind == OoxmlEventKind.Start)
            {
                OnStart();
            }
            else if (_reader.Kind == OoxmlEventKind.End)
            {
                OnEnd();
            }
        }

        bool incomplete = _reader.IsTruncated || _reader.OversizedStartTagCount > 0;
        if (_abstractCount == 0 && _numCount == 0 && !incomplete)
        {
            return NumberingTable.Empty;
        }

        return new NumberingTable(
            _arena.AsSpan(0, _arenaLength).ToArray(),
            _abstracts.AsSpan(0, _abstractCount).ToArray(),
            _levels.AsSpan(0, _abstractCount * NumberingTable.LevelCount).ToArray(),
            _nums.AsSpan(0, _numCount).ToArray(),
            _overrides.AsSpan(0, _overrideCount).ToArray(),
            _replacements.AsSpan(0, _replacementCount).ToArray(),
            incomplete,
            _styles);
    }

    private static bool TryParseStart(ReadOnlySpan<byte> raw, out int value)
    {
        value = 1;
        bool negative = !raw.IsEmpty && raw[0] == (byte)'-';
        ReadOnlySpan<byte> digits = negative ? raw[1..] : raw;
        if (digits.IsEmpty)
        {
            return false;
        }

        long number = 0;
        foreach (byte b in digits)
        {
            if (b is < (byte)'0' or > (byte)'9')
            {
                return false;
            }

            number = Math.Min((number * 10) + (b - '0'), int.MaxValue);
        }

        value = negative ? 0 : (int)number;
        return true;
    }

    private static NumberFormat ParseFormat(ReadOnlySpan<byte> raw) => raw switch
    {
        _ when raw.SequenceEqual("none"u8) => NumberFormat.None,
        _ when raw.SequenceEqual("bullet"u8) => NumberFormat.Bullet,
        _ when raw.SequenceEqual("lowerLetter"u8) => NumberFormat.LowerLetter,
        _ when raw.SequenceEqual("upperLetter"u8) => NumberFormat.UpperLetter,
        _ when raw.SequenceEqual("lowerRoman"u8) => NumberFormat.LowerRoman,
        _ when raw.SequenceEqual("upperRoman"u8) => NumberFormat.UpperRoman,
        _ => NumberFormat.Decimal,
    };

    private static DocSightException LimitError(string what, int limit) =>
        new(DocSightErrorKind.LimitExceeded, $"The numbering part has more than {limit} {what}.");

    private void OnStart()
    {
        int depth = _reader.Depth;
        if (depth >= SectionSlots)
        {
            _reader.SkipChildren();
            return;
        }

        Section parent = depth == 0 ? Section.None : _sections[depth - 1];
        Section section = _reader.Namespace == NsClass.W ? Enter(depth, parent, _reader.LocalName) : Section.None;
        _sections[depth] = section;
        if (section == Section.None)
        {
            _reader.SkipChildren();
        }
    }

    private void OnEnd()
    {
        int depth = _reader.Depth;
        if (depth >= SectionSlots)
        {
            return;
        }

        switch (_sections[depth])
        {
            case Section.Abstract:
                _abstractActive = false;
                break;
            case Section.Num:
                _numActive = false;
                break;
            case Section.Override:
                _overrideIndex = -1;
                break;
            case Section.AbstractLevel:
                FinishAbstractLevel();
                break;
            case Section.OverrideLevel:
                FinishReplacementLevel();
                break;
        }
    }

    // Returns the section that the element opens, or Section.None for a leaf or an element that is not read.
    // A leaf is handled here, so the caller hides its children.
    private Section Enter(int depth, Section parent, ReadOnlySpan<byte> name)
    {
        switch (parent)
        {
            case Section.None when depth == 0:
                return name.SequenceEqual("numbering"u8) ? Section.Numbering : Section.None;
            case Section.Numbering:
                if (name.SequenceEqual("abstractNum"u8))
                {
                    return BeginAbstract() ? Section.Abstract : Section.None;
                }

                return name.SequenceEqual("num"u8) && BeginNum() ? Section.Num : Section.None;
            case Section.Abstract:
                if (name.SequenceEqual("lvl"u8))
                {
                    return BeginAbstractLevel() ? Section.AbstractLevel : Section.None;
                }

                ReadAbstractLink(name);
                return Section.None;
            case Section.Num:
                if (name.SequenceEqual("lvlOverride"u8))
                {
                    return BeginOverride() ? Section.Override : Section.None;
                }

                ReadAbstractNumId(name);
                return Section.None;
            case Section.Override:
                if (name.SequenceEqual("lvl"u8))
                {
                    BeginReplacementLevel();
                    return Section.OverrideLevel;
                }

                ReadStartOverride(name);
                return Section.None;
            case Section.AbstractLevel or Section.OverrideLevel:
                ReadLevelChild(name);
                return Section.None;
            default:
                return Section.None;
        }
    }

    private bool BeginAbstract()
    {
        _abstractActive = false;
        if (!_reader.TryGetWordAttribute("abstractNumId"u8, out ReadOnlySpan<byte> raw) || !OoxmlValues.TryParseNonNegative(raw, out int id))
        {
            return false;
        }

        if (_abstractCount >= _limits.MaxAbstractNums)
        {
            throw LimitError("abstract numbering definitions", _limits.MaxAbstractNums);
        }

        if (_abstractCount == _abstracts.Length)
        {
            Array.Resize(ref _abstracts, _abstracts.Length * 2);
            Array.Resize(ref _levels, _levels.Length * 2);
        }

        _abstracts[_abstractCount] = new AbstractRecord { Id = id };
        _levels.AsSpan(_abstractCount * NumberingTable.LevelCount, NumberingTable.LevelCount).Fill(LevelRecord.Default);
        _abstractCount++;
        _abstractActive = true;
        _seenMask = 0;
        return true;
    }

    private void ReadAbstractLink(ReadOnlySpan<byte> name)
    {
        bool numStyleLink = name.SequenceEqual("numStyleLink"u8);
        if (!_abstractActive || !(numStyleLink || name.SequenceEqual("styleLink"u8)) || !_reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> raw))
        {
            return;
        }

        ref AbstractRecord current = ref _abstracts[_abstractCount - 1];
        if ((numStyleLink ? current.NumStyleLinkLength : current.StyleLinkLength) > 0 || !TryStore(raw, NumberingTable.MaxStyleIdBytes, rejectLonger: true, out int start, out int length))
        {
            return;
        }

        if (numStyleLink)
        {
            current.NumStyleLinkStart = start;
            current.NumStyleLinkLength = (byte)length;
        }
        else
        {
            current.StyleLinkStart = start;
            current.StyleLinkLength = (byte)length;
        }
    }

    private bool BeginAbstractLevel()
    {
        _levelIndex = -1;
        int ilvl = 0;
        if (_reader.TryGetWordAttribute("ilvl"u8, out ReadOnlySpan<byte> raw) && !OoxmlValues.TryParseNonNegative(raw, out ilvl))
        {
            ilvl = 0;
        }

        if (ilvl >= NumberingTable.LevelCount)
        {
            return false;
        }

        _levelIndex = ((_abstractCount - 1) * NumberingTable.LevelCount) + ilvl;
        BeginLevelFields();
        return true;
    }

    private void FinishAbstractLevel()
    {
        if (_levelIndex >= 0)
        {
            _levels[_levelIndex] = _level;
            _levelIndex = -1;
        }
    }

    private bool BeginNum()
    {
        _numActive = false;
        if (!_reader.TryGetWordAttribute("numId"u8, out ReadOnlySpan<byte> raw) || !OoxmlValues.TryParseNonNegative(raw, out int id))
        {
            return false;
        }

        if (_numCount >= _limits.MaxNums)
        {
            throw LimitError("numbering instances", _limits.MaxNums);
        }

        if (_numCount == _nums.Length)
        {
            Array.Resize(ref _nums, _nums.Length * 2);
        }

        _nums[_numCount++] = new NumRecord { Id = id, AbstractId = -1, FirstOverride = _overrideCount };
        _numActive = true;
        return true;
    }

    private void ReadAbstractNumId(ReadOnlySpan<byte> name)
    {
        ref NumRecord current = ref _nums[_numCount - 1];
        if (_numActive && current.AbstractId < 0 && name.SequenceEqual("abstractNumId"u8)
            && _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> raw) && OoxmlValues.TryParseNonNegative(raw, out int id))
        {
            current.AbstractId = id;
        }
    }

    // One override for each level: a second override of the same level adds to the first.
    private bool BeginOverride()
    {
        _overrideIndex = -1;
        if (!_numActive
            || !_reader.TryGetWordAttribute("ilvl"u8, out ReadOnlySpan<byte> raw)
            || !OoxmlValues.TryParseNonNegative(raw, out int ilvl)
            || ilvl >= NumberingTable.LevelCount)
        {
            return false;
        }

        ref NumRecord num = ref _nums[_numCount - 1];
        for (int i = 0; i < num.OverrideCount; i++)
        {
            if (_overrides[num.FirstOverride + i].Level == ilvl)
            {
                _overrideIndex = num.FirstOverride + i;
                return true;
            }
        }

        if (_overrideCount >= _limits.MaxLevelOverrides)
        {
            throw LimitError("level overrides", _limits.MaxLevelOverrides);
        }

        if (_overrideCount == _overrides.Length)
        {
            Array.Resize(ref _overrides, _overrides.Length * 2);
        }

        _overrides[_overrideCount] = new OverrideRecord { Level = (byte)ilvl, StartOverride = OverrideRecord.NoStart, Replacement = -1 };
        _overrideIndex = _overrideCount++;
        num.OverrideCount++;
        return true;
    }

    private void ReadStartOverride(ReadOnlySpan<byte> name)
    {
        if (_overrideIndex >= 0 && name.SequenceEqual("startOverride"u8)
            && _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> raw) && TryParseStart(raw, out int start))
        {
            _overrides[_overrideIndex].StartOverride = start;
        }
    }

    private void BeginReplacementLevel() => BeginLevelFields();

    private void FinishReplacementLevel()
    {
        if (_overrideIndex < 0)
        {
            return;
        }

        int replacement = _overrides[_overrideIndex].Replacement;
        if (replacement < 0)
        {
            if (_replacementCount >= _limits.MaxLevelOverrides)
            {
                throw LimitError("replacement levels", _limits.MaxLevelOverrides);
            }

            if (_replacementCount == _replacements.Length)
            {
                Array.Resize(ref _replacements, _replacements.Length * 2);
            }

            replacement = _replacementCount++;
            _overrides[_overrideIndex].Replacement = replacement;
        }

        _replacements[replacement] = _level;
    }

    private void BeginLevelFields()
    {
        _level = LevelRecord.Default;
        _seenMask = 0;
    }

    // The first element of each name in a level counts, as in anydoc.
    private void ReadLevelChild(ReadOnlySpan<byte> name)
    {
        bool hasValue = _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> raw);
        if (!hasValue && !name.SequenceEqual("isLgl"u8))
        {
            return;
        }

        if (name.SequenceEqual("start"u8))
        {
            if (MarkSeen(StartSeen) && TryParseStart(raw, out int start))
            {
                _level.Start = start;
            }
        }
        else if (name.SequenceEqual("numFmt"u8))
        {
            if (MarkSeen(FormatSeen))
            {
                _level.Format = ParseFormat(raw);
            }
        }
        else if (name.SequenceEqual("lvlRestart"u8))
        {
            if (MarkSeen(RestartSeen) && OoxmlValues.TryParseNonNegative(raw, out int restart))
            {
                _level.Restart = (sbyte)Math.Min(restart, 9);
            }
        }
        else if (name.SequenceEqual("isLgl"u8))
        {
            if (MarkSeen(LegalSeen))
            {
                _level.IsLegal = OoxmlValues.IsOn(raw);
            }
        }
        else if (name.SequenceEqual("pStyle"u8) || name.SequenceEqual("lvlText"u8))
        {
            ReadLevelString(name[0] == (byte)'p', raw);
        }
    }

    private void ReadLevelString(bool isStyle, ReadOnlySpan<byte> raw)
    {
        if (!MarkSeen(isStyle ? StyleSeen : TextSeen))
        {
            return;
        }

        int cap = isStyle ? NumberingTable.MaxStyleIdBytes : NumberingTable.MaxLevelTextBytes;
        if (!TryStore(raw, cap, rejectLonger: isStyle, out int start, out int length))
        {
            return;
        }

        if (isStyle)
        {
            _level.PStyleStart = start;
            _level.PStyleLength = (byte)length;
        }
        else
        {
            _level.TextStart = start;
            _level.TextLength = (byte)length;
        }
    }

    private bool MarkSeen(int bit)
    {
        if ((_seenMask & bit) != 0)
        {
            return false;
        }

        _seenMask |= bit;
        return true;
    }

    // Decodes an attribute value into the arena. A value longer than the cap is cut at a character boundary, or rejected.
    private bool TryStore(ReadOnlySpan<byte> raw, int cap, bool rejectLonger, out int start, out int length)
    {
        start = _arenaLength;
        length = 0;
        if (raw.IsEmpty)
        {
            return false;
        }

        // Only the first part of a value that gets cut matters, so a huge value is never decoded in full.
        ReadOnlySpan<byte> source = raw.Length > (cap * 6) + 8 ? raw[..((cap * 6) + 8)] : raw;
        if (_arena.Length - _arenaLength < source.Length)
        {
            Array.Resize(ref _arena, Math.Max(_arena.Length * 2, _arenaLength + source.Length));
        }

        int decoded = Utf8XmlText.Decode(source, _arena.AsSpan(start));
        if (decoded > cap)
        {
            if (rejectLonger)
            {
                return false;
            }

            decoded = cap;
            while (decoded > 0 && (_arena[start + decoded] & 0xC0) == 0x80)
            {
                decoded--;
            }
        }

        if ((long)start + decoded > _limits.MaxNumberingArenaBytes)
        {
            throw LimitError("bytes of level text and style ids", _limits.MaxNumberingArenaBytes);
        }

        _arenaLength = start + decoded;
        length = decoded;
        return decoded > 0;
    }
}
