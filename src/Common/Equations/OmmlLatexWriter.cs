// Derived from anydoc (MIT): https://github.com/firecrawl/anydoc/blob/0a6a4fd/src/shared/math/omml.rs and tex.rs. See THIRD-PARTY-NOTICES.txt in the package.
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Sight.Common.Text;
using static Sight.Common.Equations.LatexSymbols;
using static Sight.Common.Text.Utf8WhiteSpace;

namespace Sight.Common.Equations;

/// <summary>
/// Converts one <c>m:oMath</c> to LaTeX from its element events, in a bounded arena (MD-MTH-03, MD-MTH-06). There is no tree. An argument of a
/// structure (<c>m:num</c>, <c>m:e</c>, ...) is converted in place at the end of the arena and kept as a segment, and the end tag of the structure
/// composes its segments with the calls of anydoc's <c>omml.rs</c>. <c>m:d</c>, <c>m:m</c> and <c>m:eqArr</c> write their children in place.
/// A child that anydoc does not visit is skipped. Text is converted at the end tag of its run, because the lexer can split text inside a code point.
/// </summary>
/// <remarks>
/// The arena is one pooled array. It is rented at the first <see cref="Begin"/> and does not grow, so an equation allocates nothing.
/// A call that sets <see cref="Overflowed"/> has not stored the text of that call, and the caller takes that text itself.
/// A value is the <c>val</c> attribute in the namespace of the element, or empty. Only property elements read it.
/// </remarks>
internal sealed class OmmlLatexWriter : IDisposable
{
    public const int ArenaBytes = 16 * 1024;

    /// <summary>The longest LaTeX of one equation in bytes.</summary>
    public const int MaxLatexBytes = 8 * 1024;

    public const int MaxDepth = 64;

    // A property is stored as 0 (absent) or as 1 plus its code. A character property stores 1 plus the code point, and 1 means no character.
    private const int Off = 1, Top = 2, Lin = 3, Skw = 4, NoBar = 5, UndOvr = 6, SubSup = 7;

    // The arguments of a structure, as bits.
    private const int E = 1, Sub = 2, Sup = 4, Num = 8, Den = 16, Deg = 32, FName = 64, Lim = 128;

    private static readonly SearchValues<byte> s_letters = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ"u8);

    private byte[] _arena = [];
    private Frames _frames;
    private int _depth;
    private int _len;
    private int _mark;
    private int _fragmentEnd;
    private bool _afterMacro;
    private bool _overflowed;

    // The runs that ended, and the hidden ones include each deleted revision subtree. A structure whose runs are all hidden still composes LaTeX such
    // as \frac{}{}, so the equation writes nothing then.
    private int _visibleRuns;
    private int _hiddenRuns;

    // After an overflow the writer converts nothing more, but it keeps the visibility state of the elements, so the caller can drop the same
    // text that the conversion drops: text in a skipped subtree and text of a run that has a vanish property (MD-DOC-05, MD-MTH-06).
    // A depth is the number of open elements, as for the frames. A value of 0 means that no such element is open.
    private int _fallbackDepth;
    private int _fallbackSkipAt;
    private int _fallbackRunAt;
    private int _fallbackPropertiesAt;
    private int _fallbackTextAt;
    private bool _fallbackRunHidden;
    private bool _fallbackVanishSeen;

    /// <summary>Gets a value indicating whether a limit was passed. The caller then takes the fragments and the rest of the equation as plain text.</summary>
    public bool Overflowed => _overflowed;

    /// <summary>Gets a value indicating whether the conversion drops every run of the equation, because each is hidden or deleted (MD-MTH-05).</summary>
    public bool AllRunsDropped => AllRunsHidden;

    /// <summary>
    /// Gets a value indicating whether the text of the open <c>m:t</c> is shown after an overflow. It is not shown in a skipped subtree, in
    /// a property element, or in a run that has a vanish property.
    /// </summary>
    public bool FallbackTextShown => _overflowed && _fallbackSkipAt == 0 && _fallbackTextAt != 0 && !(_fallbackRunAt != 0 && _fallbackRunHidden);

    /// <summary>Starts an equation. The root element of the equation is not reported: report only its children.</summary>
    public void Begin()
    {
        if (_arena.Length == 0) { _arena = ArrayPool<byte>.Shared.Rent(ArenaBytes); }

        _frames[0] = default;
        _depth = _len = 0;
        _afterMacro = _overflowed = false;
        _visibleRuns = _hiddenRuns = 0;
        _fallbackDepth = _fallbackSkipAt = _fallbackRunAt = _fallbackPropertiesAt = _fallbackTextAt = 0;
        _fallbackRunHidden = _fallbackVanishSeen = false;
    }

    public void StartElement(MathNamespace ns, ReadOnlySpan<byte> localName, ReadOnlySpan<byte> value)
    {
        if (_overflowed)
        {
            TrackFallbackStart(ns, localName, value);
            return;
        }

        _mark = _len;
        if (_depth == MaxDepth)
        {
            Overflow();
            BeginFallback();
            TrackFallbackStart(ns, localName, value);
            return;
        }

        ref Frame parent = ref _frames[_depth];
        var child = new Frame { Kind = OmmlKind.Skipped, Mode = parent.Mode };
        ClassifyChild(ref parent, ref child, ns, localName, value);
        if (child.Kind == OmmlKind.Skipped && IsDeletedRevision(localName)) { _hiddenRuns++; }

        if (_overflowed)
        {
            BeginFallback();
            TrackFallbackStart(ns, localName, value);
            return;
        }

        child.Start = _len;
        child.AfterMacroAtStart = _afterMacro;
        _frames[++_depth] = child;
        if (child.Kind is OmmlKind.Argument or OmmlKind.EqArray) { _afterMacro = false; }
        else if (child.Kind == OmmlKind.Matrix) { PushStr("\\begin{matrix}"u8); }
    }

    // The kind of a child element, from the kind of its parent. An element that anydoc does not visit stays skipped.
    private void ClassifyChild(ref Frame parent, ref Frame child, MathNamespace ns, ReadOnlySpan<byte> localName, ReadOnlySpan<byte> value)
    {
        switch (parent.Kind)
        {
            case OmmlKind.Walk or OmmlKind.Argument:
                if (IsDeletedRevision(localName))
                {
                    child.Kind = OmmlKind.Skipped;
                }
                else if (ns != MathNamespace.Math)
                {
                    child.Kind = Chars(localName, stackalloc char[16]) is "rPr" or "pPr" ? OmmlKind.Skipped : OmmlKind.Walk;
                }
                else
                {
                    (child.Kind, child.Args) = Element(localName);
                }

                break;
            case OmmlKind.Run:
                if (ns == MathNamespace.Math && localName.SequenceEqual("t"u8))
                {
                    child.Kind = OmmlKind.RunText;
                }
                else if (localName.SequenceEqual("rPr"u8) && (ns == MathNamespace.HostProperties || (ns == MathNamespace.Math && !parent.PrSeen)))
                {
                    parent.PrSeen |= ns == MathNamespace.Math;
                    child.Kind = OmmlKind.Properties;
                }

                break;
            case OmmlKind.Properties:
                int prop = PropOf(localName);
                if (prop >= 0 && _frames[_depth - 1].Props[prop] == 0) { _frames[_depth - 1].Props[prop] = Encode(prop, value); }

                break;
            case >= OmmlKind.MatrixRow:
                Classify(ref parent, ref child, ns, localName);
                break;
        }
    }

    /// <summary>Reports text of the open element. Text outside <c>m:t</c> is ignored.</summary>
    public void Text(ReadOnlySpan<byte> utf8)
    {
        if (_overflowed || _frames[_depth].Kind is not (OmmlKind.Text or OmmlKind.RunText)) { return; }

        _mark = _len;
        if (_len + utf8.Length > ArenaBytes)
        {
            Overflow();
            BeginFallback();
            return;
        }

        utf8.CopyTo(_arena.AsSpan(_len));
        _len += utf8.Length;
    }

    /// <summary>Reports the end of the open child element.</summary>
    public void EndElement()
    {
        if (_overflowed)
        {
            TrackFallbackEnd();
            return;
        }

        if (_depth == 0) { return; }

        _mark = _len;
        ref Frame f = ref _frames[_depth];
        int from = _len;
        switch (f.Kind)
        {
            case OmmlKind.Argument:
                _frames[_depth - 1].Segs[f.Slot] = new Seg(f.Start, _len - f.Start, _afterMacro, true);
                break;
            case OmmlKind.Run:
                if (On(f.Props[Prop.Vanish]))
                {
                    _hiddenRuns++;
                }
                else
                {
                    _visibleRuns++;
                    ConvertRun(_arena.AsSpan(f.Start, from - f.Start), f.Mode, f.Props);
                }

                MoveDown(f.Start, from);
                break;
            case OmmlKind.Text:
                PushMathText(_arena.AsSpan(f.Start, from - f.Start));
                MoveDown(f.Start, from);
                break;
            case OmmlKind.Delimited:
                if (f.Count == 0) { Delimit(ref f, first: true); }

                PushStr("\\right"u8);
                PushStr(LatexSymbols.Delimiter(ChrDelimiter(f.Props[Prop.EndChr], ')')));
                break;
            case OmmlKind.Matrix:
                PushStr(" \\end{matrix}"u8);
                break;
            case OmmlKind.EqArray:
                EndEqArray(ref f);
                break;
            case >= OmmlKind.Fraction:
                Compose(ref f);
                MoveDown(f.Start, from);
                break;
        }

        _depth--;
        if (_overflowed) { BeginFallback(); }
    }

    /// <summary>
    /// Ends the equation: trims the LaTeX, drops a trailing backslash that no character follows (it would escape the closing $ of the span), and collapses runs of spaces. The span is valid
    /// until the next <see cref="Begin"/>. It is empty, and <see cref="Overflowed"/> is set, when the LaTeX is longer than <see cref="MaxLatexBytes"/>.
    /// </summary>
    public ReadOnlySpan<byte> Finish()
    {
        if (_overflowed) { return default; }

        if (AllRunsHidden) { return default; }

        Span<byte> all = _arena.AsSpan(0, _len);
        ReadOnlySpan<byte> trimmed = all.Trim((byte)' ');
        while ((trimmed.Length - trimmed.TrimEnd((byte)'\\').Length) % 2 == 1) { trimmed = trimmed[..^1].TrimEnd((byte)' '); }

        int length = 0;
        bool previousSpace = true;
        foreach (byte b in trimmed)
        {
            if (b != ' ' || !previousSpace) { all[length++] = b; }

            previousSpace = b == ' ';
        }

        if (length > MaxLatexBytes)
        {
            _overflowed = true;
            _fragmentEnd = length;
            return default;
        }

        return all[..length];
    }

    /// <summary>
    /// After an overflow: gets the bytes that were converted before the call that overflowed, in document order. The arena is empty afterwards.
    /// The span is valid until the next <see cref="Begin"/>.
    /// </summary>
    public ReadOnlySpan<byte> TakeFragments()
    {
        // A run that is still open and not hidden counts as visible.
        bool openVisible = _fallbackRunAt != 0 ? !_fallbackRunHidden : _fallbackTextAt != 0;
        ReadOnlySpan<byte> fragments = _overflowed && (!AllRunsHidden || openVisible) ? _arena.AsSpan(0, _fragmentEnd) : default;
        _len = 0;
        return fragments;
    }

    public void Dispose()
    {
        PooledArray.Release(ref _arena);
    }

    // A tracked deletion is written as w:del or w:moveFrom. The writer also hides the same names in the math namespace, so the two namespaces give one result (MD-MTH-05).
    private static bool IsDeletedRevision(ReadOnlySpan<byte> localName) => localName.SequenceEqual("del"u8) || localName.SequenceEqual("moveFrom"u8);

    private bool AllRunsHidden => _hiddenRuns > 0 && _visibleRuns == 0;

    private static bool Is(int stored, int code) => stored == code + 1;
    private static bool On(int stored) => stored > 0 && stored != Off + 1;
    private static int ChrOrDefault(int stored, int fallback) => stored > 1 ? stored - 1 : fallback;
    private static int ChrDelimiter(int stored, int fallback) => stored == 0 ? fallback : stored - 1;

    private static int ArgBit(ReadOnlySpan<byte> name) => Chars(name, stackalloc char[16]) switch
    {
        "e" => E, "sub" => Sub, "sup" => Sup, "num" => Num, "den" => Den, "deg" => Deg, "fName" => FName, "lim" => Lim, _ => 0,
    };

    // The kind of an element of the namespace m, and the arguments that the structure takes. An unknown element is walked, and a property element is skipped.
    private static (OmmlKind Kind, int Args) Element(ReadOnlySpan<byte> name) => Chars(name, stackalloc char[16]) switch
    {
        "r" => (OmmlKind.Run, 0), "t" => (OmmlKind.Text, 0), "f" => (OmmlKind.Fraction, Num | Den), "sSup" => (OmmlKind.Superscript, E | Sup),
        "sSub" => (OmmlKind.Subscript, E | Sub), "sSubSup" => (OmmlKind.SubSup, E | Sub | Sup), "sPre" => (OmmlKind.PreScript, E | Sub | Sup),
        "rad" => (OmmlKind.Radical, E | Deg), "d" => (OmmlKind.Delimited, 0), "nary" => (OmmlKind.Nary, E | Sub | Sup), "func" => (OmmlKind.Function, E | FName),
        "acc" => (OmmlKind.Accent, E), "bar" => (OmmlKind.Bar, E), "borderBox" => (OmmlKind.BorderBox, E), "box" or "phant" => (OmmlKind.Phantom, E),
        "groupChr" => (OmmlKind.GroupChar, E), "limLow" => (OmmlKind.LimLow, E | Lim), "limUpp" => (OmmlKind.LimUpp, E | Lim), "m" => (OmmlKind.Matrix, 0),
        "eqArr" => (OmmlKind.EqArray, 0), _ => (name.EndsWith("Pr"u8) ? OmmlKind.Skipped : OmmlKind.Walk, 0),
    };

    private static int PropOf(ReadOnlySpan<byte> name) => Chars(name, stackalloc char[16]) switch
    {
        "chr" => Prop.Chr, "begChr" => Prop.BegChr, "endChr" => Prop.EndChr, "sepChr" => Prop.SepChr, "pos" => Prop.Pos, "type" => Prop.Type,
        "limLoc" => Prop.LimLoc, "degHide" => Prop.DegHide, "subHide" => Prop.SubHide, "supHide" => Prop.SupHide, "show" => Prop.Show,
        "nor" => Prop.Nor, "scr" => Prop.Scr, "sty" => Prop.Sty, "vanish" => Prop.Vanish, _ => -1,
    };

    // The stored value of a property: the code point of a character property, a font for m:scr and m:sty, and a code for the other values.
    private static int Encode(int prop, ReadOnlySpan<byte> value)
    {
        ReadOnlySpan<char> v = Chars(value, stackalloc char[16]);
        _ = Rune.DecodeFromUtf8(value, out Rune first, out _);
        return 1 + prop switch
        {
            <= Prop.SepChr => value.IsEmpty ? 0 : first.Value,
            Prop.Scr => (int)(v switch
            {
                "script" or "1" => MathVariant.Script,
                "fraktur" or "2" => MathVariant.Fraktur,
                "double-struck" or "3" => MathVariant.DoubleStruck,
                "sans-serif" or "4" => MathVariant.SansSerif,
                "monospace" or "5" => MathVariant.Monospace,
                _ => MathVariant.None,
            }),
            Prop.Sty => (int)(v switch { "p" or "0" => MathVariant.Roman, "b" or "1" => MathVariant.Bold, "bi" or "3" => MathVariant.BoldItalic, _ => MathVariant.None }),
            _ => v switch { "0" or "off" or "false" => Off, "top" => Top, "lin" => Lin, "skw" => Skw, "noBar" => NoBar, "undOvr" => UndOvr, "subSup" => SubSup, _ => 0 },
        };
    }

    // A script base stays as it is when it is one character or one control word.
    private static bool IsAtom(ReadOnlySpan<byte> s)
    {
        _ = Rune.DecodeFromUtf8(s, out _, out int used);
        return !s.IsEmpty && (used == s.Length || (s[0] == '\\' && AllAsciiLetters(s[1..])));
    }

    private static bool AllAsciiLetters(ReadOnlySpan<byte> s) => !s.IsEmpty && !s.ContainsAnyExcept(s_letters);

    private static bool EndsWithControlWord(ReadOnlySpan<byte> s)
    {
        int n = s.Length;
        while (n > 0 && char.IsAsciiLetter((char)s[n - 1])) { n--; }

        return n > 0 && n < s.Length && s[n - 1] == '\\';
    }

    private void Overflow()
    {
        _overflowed = true;
        _fragmentEnd = _mark;
    }

    // Copies the visibility state of the open elements to the fallback state.
    private void BeginFallback()
    {
        _fallbackDepth = _depth;
        _fallbackSkipAt = _fallbackRunAt = _fallbackPropertiesAt = _fallbackTextAt = 0;
        _fallbackRunHidden = _fallbackVanishSeen = false;
        int rawStart = -1;
        for (int i = 1; i <= _depth; i++)
        {
            ref Frame f = ref _frames[i];
            switch (f.Kind)
            {
                case OmmlKind.Skipped when _fallbackSkipAt == 0:
                    _fallbackSkipAt = i;
                    break;
                case OmmlKind.Properties:
                    _fallbackPropertiesAt = i;
                    break;
                case OmmlKind.Run:
                    _fallbackRunAt = i;
                    _fallbackVanishSeen = f.Props[Prop.Vanish] != 0;
                    _fallbackRunHidden = On(f.Props[Prop.Vanish]);
                    rawStart = f.Start;
                    break;
                case OmmlKind.Text:
                    rawStart = f.Start;
                    _fallbackTextAt = i;
                    break;
                case OmmlKind.RunText:
                    _fallbackTextAt = i;
                    break;
            }
        }

        // The raw text of an open run is not LaTeX yet. It is part of the fragments, unless the run is hidden.
        if (_fallbackRunHidden && rawStart >= 0) { _fragmentEnd = Math.Min(_fragmentEnd, rawStart); }
    }

    // The elements that the conversion would classify as skipped, a property element, a run or a text are tracked by their depth. Everything else is walked.
    // The fallback has no frames for the elements after the overflow, so it cannot repeat the argument rules of ClassifyArgument: it writes the visible text of
    // an argument that the structure does not take, and of a second copy of an argument, which the conversion drops (MD-MTH-06).
    private void TrackFallbackStart(MathNamespace ns, ReadOnlySpan<byte> localName, ReadOnlySpan<byte> value)
    {
        int depth = ++_fallbackDepth;
        if (_fallbackSkipAt != 0) { return; }

        if (_fallbackPropertiesAt != 0)
        {
            if (!_fallbackVanishSeen && localName.SequenceEqual("vanish"u8) && _fallbackRunAt != 0)
            {
                _fallbackVanishSeen = true;
                _fallbackRunHidden = On(Encode(Prop.Vanish, value));
            }

            return;
        }

        bool isM = ns == MathNamespace.Math;
        if (_fallbackRunAt == 0 && IsDeletedRevision(localName))
        {
            _fallbackSkipAt = depth;
            _hiddenRuns++;
            return;
        }

        if (_fallbackRunAt != 0)
        {
            // The children of a run: m:t, the property element, and nothing else.
            if (isM && localName.SequenceEqual("t"u8)) { _fallbackTextAt = depth; }
            else if (localName.SequenceEqual("rPr"u8)) { _fallbackPropertiesAt = depth; }
            else { _fallbackSkipAt = depth; }

            return;
        }

        if (!isM)
        {
            if (Chars(localName, stackalloc char[16]) is "rPr" or "pPr") { _fallbackSkipAt = depth; }
        }
        else if (localName.SequenceEqual("r"u8))
        {
            _fallbackRunAt = depth;
            _fallbackRunHidden = _fallbackVanishSeen = false;
        }
        else if (localName.SequenceEqual("t"u8))
        {
            _fallbackTextAt = depth;
        }
        else if (localName.EndsWith("Pr"u8))
        {
            _fallbackSkipAt = depth;
        }
    }

    private void TrackFallbackEnd()
    {
        int depth = _fallbackDepth--;
        if (_fallbackSkipAt == depth) { _fallbackSkipAt = 0; }
        if (_fallbackPropertiesAt == depth) { _fallbackPropertiesAt = 0; }
        if (_fallbackTextAt == depth) { _fallbackTextAt = 0; }
        if (_fallbackRunAt == depth)
        {
            _fallbackRunAt = 0;
            _fallbackRunHidden = false;
        }
    }

    // The children of a list or of a structure: only the property element and the arguments that anydoc visits.
    private void Classify(ref Frame parent, ref Frame child, MathNamespace ns, ReadOnlySpan<byte> name)
    {
        bool isM = ns == MathNamespace.Math;
        bool isE = isM && name.SequenceEqual("e"u8);
        switch (parent.Kind)
        {
            case OmmlKind.Matrix when isM && name.SequenceEqual("mr"u8):
                PushStr(parent.Count++ > 0 ? " \\\\"u8 : default);
                child.Kind = OmmlKind.MatrixRow;
                return;
            case OmmlKind.MatrixRow when isE:
                PushStr(parent.Count++ > 0 ? " & "u8 : " "u8);
                break;
            case OmmlKind.EqArray when isE:
                PushStr(parent.Count++ > 0 ? " \\\\ "u8 : " "u8);
                break;
            case OmmlKind.Delimited when isE:
                Delimit(ref parent, parent.Count++ == 0);
                break;
            default:
                ClassifyArgument(ref parent, ref child, ns, name);
                return;
        }

        child.Kind = OmmlKind.Walk;
        child.Mode = parent.Kind == OmmlKind.EqArray ? MathMode.Array : MathMode.Math;
    }

    // Only the first property element counts, and only the one named for the structure (m:fPr for m:f). Of an argument name only the first counts.
    private static void ClassifyArgument(ref Frame parent, ref Frame child, MathNamespace ns, ReadOnlySpan<byte> name)
    {
        if (ns != MathNamespace.Math)
        {
            return;
        }

        if (!parent.PrSeen && name.Length > 2 && name.EndsWith("Pr"u8) && Element(name[..^2]).Kind == parent.Kind)
        {
            parent.PrSeen = true;
            child.Kind = OmmlKind.Properties;
            return;
        }

        int bit = ArgBit(name);
        int slot = bit switch { E => 0, Sup or Den => 2, _ => 1 };
        if ((parent.Args & bit) == 0 || parent.Segs[slot].Present)
        {
            return;
        }

        child.Kind = OmmlKind.Argument;
        child.Slot = (byte)slot;
        child.Mode = (parent.Kind, bit) switch
        {
            (OmmlKind.LimLow or OmmlKind.LimUpp, E) => parent.Mode,
            (OmmlKind.Phantom, _) => Is(parent.Props[Prop.Show], Off) ? MathMode.Math : parent.Mode,
            (OmmlKind.Function, FName) => MathMode.FunctionName,
            _ => MathMode.Math,
        };
    }

    // anydoc's push_str, push_macro and push_char. Every control word starts with a backslash, so push_macro never needs the separator.
    private void PushStr(ReadOnlySpan<byte> s)
    {
        if (s.IsEmpty || _overflowed) { return; }

        bool separate = _afterMacro && char.IsAsciiLetter((char)s[0]);
        if (_len + s.Length + (separate ? 1 : 0) > ArenaBytes)
        {
            Overflow();
            return;
        }

        if (separate) { _arena[_len++] = (byte)' '; }

        s.CopyTo(_arena.AsSpan(_len));
        _len += s.Length;
        _afterMacro = EndsWithControlWord(s);
    }

    private void PushChar(int cp)
    {
        Span<byte> buffer = stackalloc byte[4];
        PushStr(buffer[..new Rune(cp).EncodeToUtf8(buffer)]);
    }

    // anydoc's push_tex: the segment, and the macro state that it ended in.
    private void PushSeg(Seg s)
    {
        if (s.Length == 0) { return; }

        PushStr(_arena.AsSpan(s.Start, s.Length));
        _afterMacro = s.AfterMacro;
    }

    // Moves what was written after `from` down to `start`, which drops the arguments or the raw text that it was made from.
    private void MoveDown(int start, int from)
    {
        if (_overflowed) { return; }

        _arena.AsSpan(from, _len - from).CopyTo(_arena.AsSpan(start));
        _len = start + _len - from;
    }

    private void Delimit(ref Frame d, bool first)
    {
        if (first)
        {
            PushStr("\\left"u8);
            PushStr(LatexSymbols.Delimiter(ChrDelimiter(d.Props[Prop.BegChr], '(')));
        }
        else if (ChrDelimiter(d.Props[Prop.SepChr], '|') is int separator and not 0)
        {
            PushStr("\\middle"u8);
            PushStr(LatexSymbols.Delimiter(separator));
        }
        else
        {
            PushChar(',');
        }
    }

    // The rows were written before the environment is known, so the prefix goes in at the start.
    private void EndEqArray(ref Frame f)
    {
        int rows = _len - f.Start;
        bool aligned = _arena.AsSpan(f.Start, rows).Contains((byte)'&');
        ReadOnlySpan<byte> begin = aligned ? "\\begin{aligned}"u8 : "\\begin{gathered}"u8;
        if (_len + begin.Length > ArenaBytes)
        {
            Overflow();
            return;
        }

        _arena.AsSpan(f.Start, rows).CopyTo(_arena.AsSpan(f.Start + begin.Length));
        begin.CopyTo(_arena.AsSpan(f.Start));
        _len += begin.Length;
        PushStr(aligned ? " \\end{aligned}"u8 : " \\end{gathered}"u8);
    }

    // The composition of omml.rs. The template holds literal text and the segments of the structure: @n is {segment n}, #n is a script base, and &n is the bare segment.
    // A segment that was never written is empty.
    private void Compose(ref Frame f)
    {
        _afterMacro = f.AfterMacroAtStart;
        ReadOnlySpan<int> p = f.Props;
        ReadOnlySpan<byte> template = f.Kind switch
        {
            OmmlKind.Fraction => (p[Prop.Type] - 1) switch { Lin => "@1/@2"u8, Skw => "{}^@1/_@2"u8, NoBar => "{&1\\atop&2}"u8, _ => "\\frac@1@2"u8 },
            OmmlKind.Superscript => "#0^@2"u8,
            OmmlKind.Subscript => "#0_@1"u8,
            OmmlKind.SubSup => "#0_@1^@2"u8,
            OmmlKind.PreScript => "{}_@1^@2@0"u8,
            OmmlKind.Radical => On(p[Prop.DegHide]) || f.Segs[1].Length == 0 ? "\\sqrt@0"u8 : "\\sqrt[&1]@0"u8,
            OmmlKind.Nary => ComposeNary(p, f.Segs[1].Length > 0, f.Segs[2].Length > 0),
            OmmlKind.Function => "&1@0"u8,
            OmmlKind.Accent => ComposeAccent(p),
            OmmlKind.Bar => Is(p[Prop.Pos], Top) ? "\\overline@0"u8 : "\\underline@0"u8,
            OmmlKind.BorderBox => "\\boxed@0"u8,
            OmmlKind.Phantom => Is(p[Prop.Show], Off) ? "\\phantom@0"u8 : "@0"u8,
            OmmlKind.GroupChar => ComposeGroupChar(p),
            _ when f.Mode == MathMode.FunctionName => f.Kind == OmmlKind.LimUpp ? "&0^@1"u8 : "&0_@1"u8,
            _ => f.Kind == OmmlKind.LimUpp ? "\\overset@1@0"u8 : "\\underset@1@0"u8,
        };
        while (!template.IsEmpty)
        {
            int at = template.IndexOfAny((byte)'@', (byte)'#', (byte)'&');
            PushStr(at < 0 ? template : template[..at]);
            if (at < 0) { break; }

            Seg s = f.Segs[template[at + 1] - '0'];
            if (template[at] == '&' || (template[at] == '#' && IsAtom(_arena.AsSpan(s.Start, s.Length))))
            {
                PushSeg(s);
            }
            else
            {
                PushChar('{');
                PushSeg(s);
                PushChar('}');
            }

            template = template[(at + 2)..];
        }
    }

    private ReadOnlySpan<byte> ComposeAccent(ReadOnlySpan<int> p)
    {
        ReadOnlySpan<byte> accent = LatexSymbols.Accent(ChrOrDefault(p[Prop.Chr], 0x302));
        PushStr(accent.IsEmpty ? "\\hat"u8 : accent);
        return "@0"u8;
    }

    // The operator, the limit placement and the hidden limits. A limit that is hidden or empty is left out of the template.
    private ReadOnlySpan<byte> ComposeNary(ReadOnlySpan<int> p, bool hasSub, bool hasSup)
    {
        int chr = ChrOrDefault(p[Prop.Chr], '∫');
        ReadOnlySpan<byte> op = LatexSymbols.Symbol(chr);
        if (!op.IsEmpty && op[0] == '\\')
        {
            PushStr(op);
        }
        else
        {
            PushStr("\\operatorname*{"u8);
            PushMathChar(chr);
            PushChar('}');
        }

        bool integral = chr is '∫' or '∬' or '∭' or '⨌' or '∮' or '∯' or '∰';
        PushStr((p[Prop.LimLoc] - 1, integral) switch { (UndOvr, true) => "\\limits"u8, (SubSup, false) => "\\nolimits"u8, _ => default });
        return (hasSub && !On(p[Prop.SubHide]), hasSup && !On(p[Prop.SupHide])) switch
        {
            (true, true) => "_@1^@2@0"u8,
            (true, false) => "_@1@0"u8,
            (false, true) => "^@2@0"u8,
            _ => "@0"u8,
        };
    }

    private ReadOnlySpan<byte> ComposeGroupChar(ReadOnlySpan<int> p)
    {
        int chr = ChrOrDefault(p[Prop.Chr], 0x23DF);
        ReadOnlySpan<byte> accent = LatexSymbols.Accent(chr);
        if (accent.IsEmpty)
        {
            PushStr(Is(p[Prop.Pos], Top) ? "\\overset{"u8 : "\\underset{"u8);
            PushMathChar(chr);
            PushChar('}');
        }
        else
        {
            PushStr(accent);
        }

        return "@0"u8;
    }

    // omml.rs:run. `text` is the raw text of the run, and the result is written after it.
    private void ConvertRun(ReadOnlySpan<byte> text, MathMode mode, ReadOnlySpan<int> p)
    {
        if (text.IsEmpty) { return; }

        if (On(p[Prop.Nor]))
        {
            PushStr("\\text{"u8);
            for (ReadOnlySpan<byte> rest = text; !rest.IsEmpty;)
            {
                _ = Rune.DecodeFromUtf8(rest, out Rune r, out int used);
                rest = rest[used..];
                PushLiteral(r.Value, inText: true);
            }

            PushChar('}');
        }
        else if (mode == MathMode.FunctionName && TrimWhiteSpace(text) is { IsEmpty: false } name && AllAsciiLetters(name))
        {
            bool known = LatexSymbols.IsKnownFunction(name);
            PushStr(known ? "\\"u8 : "\\operatorname{"u8);
            PushStr(name);
            if (known) { _afterMacro = true; } else { PushChar('}'); }
        }
        else
        {
            var font = (MathVariant)(p[Prop.Scr] > 1 ? p[Prop.Scr] - 1 : Math.Max(p[Prop.Sty] - 1, 0));
            if (font != MathVariant.None)
            {
                PushStr(LatexSymbols.Command(font));
                PushChar('{');
            }

            while (true)
            {
                int amp = mode == MathMode.Array ? text.IndexOf((byte)'&') : -1;
                PushMathText(amp < 0 ? text : text[..amp]);
                if (amp < 0) { break; }

                PushStr(" & "u8);
                text = text[(amp + 1)..];
            }

            if (font != MathVariant.None) { PushChar('}'); }
        }
    }

    // tex.rs:push_math_text. Styled alphanumerics of one variant share one command, which is written when the first of them arrives.
    private void PushMathText(ReadOnlySpan<byte> text)
    {
        MathVariant open = MathVariant.None;
        while (!text.IsEmpty)
        {
            _ = Rune.DecodeFromUtf8(text, out Rune r, out int used);
            text = text[used..];
            int cp = r.Value;
            MathVariant variant = LatexSymbols.Fold(cp, out int baseCp);
            cp = variant == MathVariant.None ? cp : baseCp;
            if (variant != open && open != MathVariant.None)
            {
                PushChar('}');
                open = MathVariant.None;
            }

            if (variant > MathVariant.Plain && variant != open)
            {
                open = variant;
                PushStr(LatexSymbols.Command(variant));
                PushChar('{');
            }

            PushMathChar(cp);
        }

        if (open != MathVariant.None) { PushChar('}'); }
    }

    private void PushMathChar(int cp)
    {
        if (LatexSymbols.Symbol(cp) is { IsEmpty: false } mapped) { PushStr(mapped); }
        else if (!LatexSymbols.IsInvisible(cp)) { PushLiteral(cp, inText: false); }
    }

    // A character that has no table entry. In math mode ^ is \hat{}, because \char`^ would hold a backtick.
    private void PushLiteral(int cp, bool inText)
    {
        switch (cp)
        {
            case '{' or '}' or '$' or '%' or '&' or '#' or '_':
                PushChar('\\');
                PushChar(cp);
                break;
            case '\\':
                PushStr(inText ? "\\textbackslash{}"u8 : "\\backslash"u8);
                break;
            case '^':
                PushStr(inText ? "\\textasciicircum{}"u8 : "\\hat{}"u8);
                break;
            case '~':
                PushStr(inText ? "\\textasciitilde{}"u8 : "\\sim"u8);
                break;
            case 0xA0:
                PushStr(inText ? "~"u8 : "\\ "u8);
                break;
            default:
                var r = new Rune(cp);
                if (Rune.IsWhiteSpace(r)) { PushChar(' '); }
                else if (!Rune.IsControl(r)) { PushChar(cp); }

                break;
        }
    }

    // The indexes of the property values that anydoc reads for a structure or a run.
    private static class Prop
    {
        public const int Chr = 0, BegChr = 1, EndChr = 2, SepChr = 3, Pos = 4, Type = 5, LimLoc = 6, DegHide = 7, SubHide = 8, SupHide = 9;
        public const int Show = 10, Nor = 11, Scr = 12, Sty = 13, Vanish = 14, Count = 15;
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Seg(int Start, int Length, bool AfterMacro, bool Present);

    [InlineArray(Prop.Count)]
    private struct Props
    {
        private int _value;
    }

    [InlineArray(3)]
    private struct Segs
    {
        private Seg _seg;
    }

    // One open element. Start is the arena offset where its output starts, Count the visited children of a list, and Slot the segment of its parent.
    [StructLayout(LayoutKind.Auto)]
    private struct Frame
    {
        public OmmlKind Kind;
        public MathMode Mode;
        public byte Slot;
        public int Args;
        public bool AfterMacroAtStart;
        public bool PrSeen;
        public int Start;
        public int Count;
        public Segs Segs;
        public Props Props;
    }

    [InlineArray(MaxDepth + 1)]
    private struct Frames
    {
        private Frame _frame;
    }
}
