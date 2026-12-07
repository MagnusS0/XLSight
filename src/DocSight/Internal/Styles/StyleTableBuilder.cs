using System.Buffers.Text;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Internal.Xml;
using Sight.Common.Xml;

namespace DocSight.Internal.Styles;

/// <summary>
/// Reads a styles part with <see cref="OoxmlReader"/> and collects the records for a
/// <see cref="StyleTable"/>. The builder visits only the elements it needs and hides the children of every other element.
/// </summary>
/// <remarks>
/// Visited paths: <c>styles/docDefaults/rPrDefault/rPr/{toggles}</c> and
/// <c>styles/style/{name, basedOn, pPr/{outlineLvl, numPr/{numId, ilvl}}, rPr/{toggles}}</c>.
/// <c>latentStyles</c>, table style overrides and every <c>*Change</c> element are never entered.
/// </remarks>
internal sealed class StyleTableBuilder
{
    // The deepest visited path is styles/style/pPr/numPr/numId: five levels.
    private const int SectionSlots = 8;
    private const int MaxNameBytes = 128;

    private readonly OoxmlReader _reader;
    private readonly DocxLimits _limits;
    private readonly Section[] _sections = new Section[SectionSlots];
    private readonly List<StyleRecord> _records = [];

    private byte[] _arena = new byte[1024];
    private int _arenaLength;
    private RunToggles _docDefaults;
    private bool _dropped;
    private int _droppedCount;
    private bool _incomplete;

    private StyleRecord _current;
    private bool _currentActive;
    private int _currentArenaStart;
    private bool _nameSeen;
    private int _togglesSeen;

    public StyleTableBuilder(XmlPart part, DocxLimits limits, OoxmlReader? reader)
    {
        _limits = limits;
        _reader = OoxmlReader.Bind(reader, part);
    }

    private enum Section : byte
    {
        None,
        Styles,
        DocDefaults,
        RunDefaults,
        RunDefaultsProperties,
        Style,
        ParagraphProperties,
        NumberingProperties,
        RunProperties,
    }

    public StyleTable Build()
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

        bool incomplete = _incomplete || _reader.IsTruncated || _reader.OversizedStartTagCount > 0;
        if (_records.Count == 0 && _docDefaults == RunToggles.None && !incomplete)
        {
            return StyleTable.Empty;
        }

        return new StyleTable(_arena.AsSpan(0, _arenaLength).ToArray(), [.. _records], _docDefaults, incomplete, _droppedCount);
    }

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
        if (depth < SectionSlots && _sections[depth] == Section.Style && _currentActive)
        {
            FinishStyle();
        }
    }

    // Returns the section that the element opens, or Section.None for an element that is a leaf or is not read.
    // A leaf is handled here, so the caller hides its children.
    private Section Enter(int depth, Section parent, ReadOnlySpan<byte> name)
    {
        switch (parent)
        {
            case Section.None when depth == 0:
                return name.SequenceEqual("styles"u8) ? Section.Styles : Section.None;
            case Section.Styles:
                if (name.SequenceEqual("docDefaults"u8))
                {
                    return Section.DocDefaults;
                }

                return name.SequenceEqual("style"u8) && BeginStyle() ? Section.Style : Section.None;
            case Section.DocDefaults:
                return name.SequenceEqual("rPrDefault"u8) ? Section.RunDefaults : Section.None;
            case Section.RunDefaults:
                if (name.SequenceEqual("rPr"u8))
                {
                    _togglesSeen = 0;
                    return Section.RunDefaultsProperties;
                }

                return Section.None;
            case Section.RunDefaultsProperties:
                ReadDocDefaultToggle(name);
                return Section.None;
            case Section.Style:
                return EnterStyleChild(name);
            case Section.ParagraphProperties:
                if (name.SequenceEqual("outlineLvl"u8))
                {
                    ReadOutlineLevel();
                    return Section.None;
                }

                return name.SequenceEqual("numPr"u8) ? Section.NumberingProperties : Section.None;
            case Section.NumberingProperties:
                ReadNumberingChild(name);
                return Section.None;
            case Section.RunProperties:
                ReadStyleToggle(name);
                return Section.None;
            default:
                return Section.None;
        }
    }

    private Section EnterStyleChild(ReadOnlySpan<byte> name)
    {
        if (!_currentActive)
        {
            return Section.None;
        }

        if (name.SequenceEqual("name"u8))
        {
            ReadStyleName();
        }
        else if (name.SequenceEqual("basedOn"u8))
        {
            ReadBasedOn();
        }
        else if (name.SequenceEqual("pPr"u8))
        {
            return Section.ParagraphProperties;
        }
        else if (name.SequenceEqual("rPr"u8))
        {
            _togglesSeen = 0;
            return Section.RunProperties;
        }

        return Section.None;
    }

    // Starts a style when it has an id and the limits allow it. Returns false when the style is skipped.
    private bool BeginStyle()
    {
        _currentActive = false;
        if (!_reader.TryGetWordAttribute("styleId"u8, out ReadOnlySpan<byte> rawId) || rawId.IsEmpty)
        {
            return false;
        }

        if (_dropped)
        {
            _droppedCount++;
            return false;
        }

        if (_records.Count >= _limits.MaxStyles)
        {
            Drop();
            return false;
        }

        EnsureArena(rawId.Length);
        int start = _arenaLength;
        int length = Utf8XmlText.Decode(rawId, _arena.AsSpan(start));
        if (length > StyleTable.MaxIdBytes)
        {
            // Nothing can refer to this style by a longer id than the table accepts, so it is left out.
            _incomplete = true;
            return false;
        }

        if ((long)start + length > _limits.MaxStyleArenaBytes)
        {
            Drop();
            return false;
        }

        _arenaLength = start + length;
        _currentArenaStart = start;
        _current = new StyleRecord
        {
            IdStart = start,
            IdLength = (byte)length,
            BasedOn = -1,
            OwnNumId = StyleRecord.NoNumId,
            OwnIlvl = StyleRecord.NoIlvl,
            NumId = StyleRecord.NoNumId,
            Ilvl = StyleRecord.NoIlvl,
            Kind = ReadKind(),
            IsDefault = _reader.TryGetWordAttribute("default"u8, out ReadOnlySpan<byte> isDefault)
                && (isDefault.SequenceEqual("1"u8) || isDefault.SequenceEqual("true"u8) || isDefault.SequenceEqual("on"u8)),
        };
        _nameSeen = false;
        _currentActive = true;
        return true;
    }

    private StyleKind ReadKind()
    {
        if (!_reader.TryGetWordAttribute("type"u8, out ReadOnlySpan<byte> type))
        {
            return StyleKind.Paragraph;
        }

        return type switch
        {
            _ when type.SequenceEqual("paragraph"u8) => StyleKind.Paragraph,
            _ when type.SequenceEqual("character"u8) => StyleKind.Character,
            _ when type.SequenceEqual("table"u8) => StyleKind.Table,
            _ when type.SequenceEqual("numbering"u8) => StyleKind.Numbering,
            _ => StyleKind.Other,
        };
    }

    private void FinishStyle()
    {
        _currentActive = false;
        _records.Add(_current);
    }

    // After the first drop every later style is dropped too, so the kept styles are a prefix of the
    // part and do not depend on the size of the dropped ones.
    private void Drop()
    {
        _dropped = true;
        _incomplete = true;
        _droppedCount++;
    }

    private void EnsureArena(int extra)
    {
        if (_arena.Length - _arenaLength < extra)
        {
            Array.Resize(ref _arena, Math.Max(_arena.Length * 2, _arenaLength + extra));
        }
    }

    private void ReadStyleName()
    {
        if (_nameSeen || !_reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> raw))
        {
            return;
        }

        _nameSeen = true;
        StyleNames.Classify(raw, out _current.OwnNameClass, out _current.OwnNameLevel, out _current.OwnAnydocNameLevel);
    }

    private void ReadBasedOn()
    {
        if (_current.BasedOnLength > 0 || !_reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> raw) || raw.IsEmpty)
        {
            return;
        }

        EnsureArena(raw.Length);
        int start = _arenaLength;
        int length = Utf8XmlText.Decode(raw, _arena.AsSpan(start));
        if (length > StyleTable.MaxIdBytes)
        {
            // The parent cannot exist in the table, so the reference is dangling.
            _incomplete = true;
            return;
        }

        if ((long)start + length > _limits.MaxStyleArenaBytes)
        {
            // Give back the id of the style, which cannot be kept without its reference.
            _arenaLength = _currentArenaStart;
            _currentActive = false;
            Drop();
            return;
        }

        _arenaLength = start + length;
        _current.BasedOnStart = start;
        _current.BasedOnLength = (byte)length;
    }

    private void ReadOutlineLevel()
    {
        if (_current.OwnOutline == 0
            && _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> raw)
            && OoxmlValues.TryParseNonNegative(raw, out int value))
        {
            _current.OwnOutline = value < 9 ? (sbyte)(value + 1) : StyleRecord.OutlineBodyText;
        }
    }

    private void ReadNumberingChild(ReadOnlySpan<byte> name)
    {
        if (!_reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> raw) || !OoxmlValues.TryParseNonNegative(raw, out int value))
        {
            return;
        }

        if (name.SequenceEqual("numId"u8) && _current.OwnNumId == StyleRecord.NoNumId)
        {
            _current.OwnNumId = value;
        }
        else if (name.SequenceEqual("ilvl"u8) && _current.OwnIlvl == StyleRecord.NoIlvl && value <= 8)
        {
            _current.OwnIlvl = (sbyte)value;
        }
    }

    private void ReadDocDefaultToggle(ReadOnlySpan<byte> name)
    {
        if (TryReadToggle(name, out RunToggles toggle))
        {
            _docDefaults |= toggle;
        }
    }

    private void ReadStyleToggle(ReadOnlySpan<byte> name)
    {
        if (_currentActive && TryReadToggle(name, out RunToggles toggle))
        {
            _current.OwnToggles |= toggle;
        }
    }

    // Reads a toggle element that is true. The first element of each name counts, as in anydoc.
    // w:strike and w:dstrike are separate elements that share the Strike bit.
    private bool TryReadToggle(ReadOnlySpan<byte> name, out RunToggles toggle)
    {
        int slot;
        (slot, toggle) = name switch
        {
            _ when name.SequenceEqual("b"u8) => (0, RunToggles.Bold),
            _ when name.SequenceEqual("i"u8) => (1, RunToggles.Italic),
            _ when name.SequenceEqual("strike"u8) => (2, RunToggles.Strike),
            _ when name.SequenceEqual("dstrike"u8) => (3, RunToggles.Strike),
            _ when name.SequenceEqual("caps"u8) => (4, RunToggles.Caps),
            _ when name.SequenceEqual("vanish"u8) => (5, RunToggles.Vanish),
            _ => (-1, RunToggles.None),
        };
        if (slot < 0 || (_togglesSeen & (1 << slot)) != 0)
        {
            return false;
        }

        _togglesSeen |= 1 << slot;
        _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> raw);
        return OoxmlValues.IsOn(raw);
    }

    /// <summary>Classifies style names by the rules of MD-BLK-01, MD-BLK-05, MD-BLK-11 and MD-BLK-12.</summary>
    internal static class StyleNames
    {
        /// <summary>
        /// Finds what a style name designates. The match is ASCII case-insensitive on the trimmed name.
        /// </summary>
        /// <remarks>
        /// The name lists come from anydoc: <c>heading N</c> and <c>title</c> from <c>heading_level</c> in
        /// <c>src/formats/docx/styles.rs</c>, and the quote and code names from <c>from_style_name</c> in
        /// <c>src/shared/blockstyle.rs</c> (https://github.com/firecrawl/anydoc). anydoc accepts any
        /// number after <c>heading</c>. DocSight accepts 1 to 9, the range of Word's built-in headings.
        /// </remarks>
        /// <param name="rawName">The raw <c>w:val</c> of <c>w:name</c>.</param>
        /// <param name="styleClass">What the name designates.</param>
        /// <param name="level">The heading level 1 to 9 for a heading or title name, otherwise 0.</param>
        /// <param name="anydocLevel">
        /// The level that anydoc reads from the name: <paramref name="level"/>, or the number of a
        /// <c>heading N</c> name that has more than one digit (anydoc accepts any number up to 255). Zero when the name has none.
        /// </param>
        public static void Classify(ReadOnlySpan<byte> rawName, out StyleClass styleClass, out byte level, out byte anydocLevel)
        {
            if (!Utf8XmlText.NeedsDecoding(rawName))
            {
                ClassifyDecoded(rawName, out styleClass, out level, out anydocLevel);
                return;
            }

            if (rawName.Length > MaxNameBytes * 6)
            {
                styleClass = StyleClass.None;
                level = 0;
                anydocLevel = 0;
                return;
            }

            Span<byte> decoded = stackalloc byte[MaxNameBytes * 6];
            ClassifyDecoded(decoded[..Utf8XmlText.Decode(rawName, decoded)], out styleClass, out level, out anydocLevel);
        }

        private static void ClassifyDecoded(ReadOnlySpan<byte> decodedName, out StyleClass styleClass, out byte level, out byte anydocLevel)
        {
            styleClass = StyleClass.None;
            level = 0;
            anydocLevel = 0;
            ReadOnlySpan<byte> name = decodedName;
            name = name.Trim(" \t\r\n"u8);
            if (Ascii.EqualsIgnoreCase(name, "title"u8))
            {
                styleClass = StyleClass.Title;
                level = 1;
                anydocLevel = 1;
            }
            else if (Ascii.EqualsIgnoreCase(name, "quote"u8) || Ascii.EqualsIgnoreCase(name, "intense quote"u8)
                || Ascii.EqualsIgnoreCase(name, "block text"u8) || Ascii.EqualsIgnoreCase(name, "quotations"u8))
            {
                styleClass = StyleClass.Quote;
            }
            else if (Ascii.EqualsIgnoreCase(name, "source code"u8) || Ascii.EqualsIgnoreCase(name, "preformatted text"u8)
                || Ascii.EqualsIgnoreCase(name, "html preformatted"u8))
            {
                styleClass = StyleClass.Code;
            }
            else if (name.Length > 8 && Ascii.EqualsIgnoreCase(name[..8], "heading "u8))
            {
                ReadOnlySpan<byte> number = name[8..].Trim(" \t\r\n"u8);
                if (number.Length == 1 && number[0] is >= (byte)'1' and <= (byte)'9')
                {
                    styleClass = StyleClass.Heading;
                    level = (byte)(number[0] - '0');
                    anydocLevel = level;
                }
                else if (Utf8Parser.TryParse(number, out byte anydocNumber, out int consumed) && consumed == number.Length)
                {
                    anydocLevel = anydocNumber;
                }
            }
            else if (name.Length == 5 && Ascii.EqualsIgnoreCase(name[..4], "toc "u8) && name[4] is >= (byte)'1' and <= (byte)'9')
            {
                styleClass = StyleClass.TocEntry;
            }
        }
    }
}
