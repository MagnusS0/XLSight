// Derived from anydoc (MIT): https://github.com/firecrawl/anydoc/blob/0a6a4fd/src/shared/math/tex.rs. See THIRD-PARTY-NOTICES.txt in the package.
using System.Buffers;
using System.Text;

namespace DocSight.Internal.Equations;

/// <summary>
/// The Unicode to LaTeX tables of anydoc's <c>tex.rs</c>, as switch expressions over the code point. The strings are UTF-8 literals,
/// so a lookup allocates nothing. An empty span means that the table has no entry.
/// </summary>
internal static class LatexSymbols
{
    private const string Letterlike = "ℎℬℰℱℋℐℒℳℛℯℊℴℭℌℑℜℨℂℍℕℙℚℝℤ";
    private const string LetterlikeBase = "hBEFHILMRegoCHIRZCHNPQRZ";
    private const string GreekUpper = "ΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡϴΣΤΥΦΧΨΩ";
    private const string GreekLower = "αβγδεζηθικλμνξοπρςστυφχψω";
    private const string GreekExtra = "∂ϵϑϰϕϱϖ";

    private static ReadOnlySpan<MathVariant> Latin => [MathVariant.Bold, MathVariant.Plain, MathVariant.BoldItalic, MathVariant.Script, MathVariant.Script, MathVariant.Fraktur, MathVariant.DoubleStruck, MathVariant.Fraktur, MathVariant.SansSerif, MathVariant.SansSerif, MathVariant.SansSerif, MathVariant.SansSerif, MathVariant.Monospace];

    private static ReadOnlySpan<MathVariant> Greek => [MathVariant.Bold, MathVariant.Plain, MathVariant.BoldItalic, MathVariant.SansSerif, MathVariant.SansSerif];

    private static ReadOnlySpan<MathVariant> Digits => [MathVariant.Bold, MathVariant.DoubleStruck, MathVariant.SansSerif, MathVariant.SansSerif, MathVariant.Monospace];

    /// <summary>Gets LaTeX for a Unicode math character: a control word or a literal replacement. A character with no visible form (<see cref="IsInvisible"/>) has no entry.</summary>
    public static ReadOnlySpan<byte> Symbol(int cp) => cp switch
    {
        // Greek
        'α' => "\\alpha"u8, 'β' => "\\beta"u8, 'γ' => "\\gamma"u8, 'δ' => "\\delta"u8, 'ε' => "\\varepsilon"u8, 'ϵ' => "\\epsilon"u8,
        'ζ' => "\\zeta"u8, 'η' => "\\eta"u8, 'θ' => "\\theta"u8, 'ϑ' => "\\vartheta"u8, 'ι' => "\\iota"u8, 'κ' => "\\kappa"u8, 'ϰ' => "\\varkappa"u8,
        'λ' => "\\lambda"u8, 'μ' => "\\mu"u8, 'ν' => "\\nu"u8, 'ξ' => "\\xi"u8, 'ο' => "o"u8, 'π' => "\\pi"u8, 'ϖ' => "\\varpi"u8, 'ρ' => "\\rho"u8,
        'ϱ' => "\\varrho"u8, 'σ' => "\\sigma"u8, 'ς' => "\\varsigma"u8, 'τ' => "\\tau"u8, 'υ' => "\\upsilon"u8, 'φ' => "\\varphi"u8, 'ϕ' => "\\phi"u8,
        'χ' => "\\chi"u8, 'ψ' => "\\psi"u8, 'ω' => "\\omega"u8, 'Α' => "A"u8, 'Β' => "B"u8, 'Γ' => "\\Gamma"u8, 'Δ' => "\\Delta"u8, 'Ε' => "E"u8,
        'Ζ' => "Z"u8, 'Η' => "H"u8, 'Θ' or 'ϴ' => "\\Theta"u8, 'Ι' => "I"u8, 'Κ' => "K"u8, 'Λ' => "\\Lambda"u8, 'Μ' => "M"u8, 'Ν' => "N"u8,
        'Ξ' => "\\Xi"u8, 'Ο' => "O"u8, 'Π' => "\\Pi"u8, 'Ρ' => "P"u8, 'Σ' => "\\Sigma"u8, 'Τ' => "T"u8, 'Υ' => "\\Upsilon"u8, 'Φ' => "\\Phi"u8,
        'Χ' => "X"u8, 'Ψ' => "\\Psi"u8, 'Ω' => "\\Omega"u8,
        // Big operators
        '∑' => "\\sum"u8, '∏' => "\\prod"u8, '∐' => "\\coprod"u8, '∫' => "\\int"u8, '∬' => "\\iint"u8, '∭' => "\\iiint"u8, '⨌' => "\\iiiint"u8,
        '∮' => "\\oint"u8, '∯' => "\\oiint"u8, '∰' => "\\oiiint"u8, '⋃' => "\\bigcup"u8, '⋂' => "\\bigcap"u8, '⋁' => "\\bigvee"u8,
        '⋀' => "\\bigwedge"u8, '⨁' => "\\bigoplus"u8, '⨂' => "\\bigotimes"u8, '⨀' => "\\bigodot"u8, '⨄' => "\\biguplus"u8, '⨆' => "\\bigsqcup"u8,
        // Binary operators
        '×' => "\\times"u8, '÷' => "\\div"u8, '±' => "\\pm"u8, '∓' => "\\mp"u8, '⋅' or '·' or '∙' => "\\cdot"u8, '∗' => "\\ast"u8, '∘' => "\\circ"u8,
        '∖' => "\\setminus"u8, '⊕' => "\\oplus"u8, '⊖' => "\\ominus"u8, '⊗' => "\\otimes"u8, '⊘' => "\\oslash"u8, '⊙' => "\\odot"u8, '∪' => "\\cup"u8,
        '∩' => "\\cap"u8, '⊎' => "\\uplus"u8, '⊓' => "\\sqcap"u8, '⊔' => "\\sqcup"u8, '∧' => "\\wedge"u8, '∨' => "\\vee"u8, '†' => "\\dagger"u8,
        '‡' => "\\ddagger"u8, '⋆' => "\\star"u8,
        // Relations
        '≤' or '⩽' => "\\le"u8, '≥' or '⩾' => "\\ge"u8, '≠' => "\\ne"u8, '≈' => "\\approx"u8, '≡' => "\\equiv"u8, '≢' => "\\not\\equiv"u8,
        '≅' => "\\cong"u8, '≃' => "\\simeq"u8, '∼' => "\\sim"u8, '≁' => "\\nsim"u8, '∝' => "\\propto"u8, '≪' => "\\ll"u8, '≫' => "\\gg"u8,
        '≺' => "\\prec"u8, '≻' => "\\succ"u8, '⪯' or '≼' => "\\preceq"u8, '⪰' or '≽' => "\\succeq"u8, '⊂' => "\\subset"u8, '⊃' => "\\supset"u8,
        '⊆' => "\\subseteq"u8, '⊇' => "\\supseteq"u8, '⊄' => "\\not\\subset"u8, '⊈' => "\\nsubseteq"u8, '⊊' => "\\subsetneq"u8,
        '⊋' => "\\supsetneq"u8, '⊏' => "\\sqsubset"u8, '⊐' => "\\sqsupset"u8, '⊑' => "\\sqsubseteq"u8, '⊒' => "\\sqsupseteq"u8, '∈' => "\\in"u8,
        '∉' => "\\notin"u8, '∋' => "\\ni"u8, '∌' => "\\not\\ni"u8, '≐' => "\\doteq"u8, '≜' => "\\triangleq"u8, '≝' => "\\overset{\\mathrm{def}}{=}"u8,
        '≔' => "\\coloneqq"u8, '⊥' => "\\perp"u8, '∥' => "\\parallel"u8, '∦' => "\\nparallel"u8, '⊢' => "\\vdash"u8, '⊣' => "\\dashv"u8,
        '⊨' => "\\models"u8, '⊤' => "\\top"u8, '≍' => "\\asymp"u8, '≀' => "\\wr"u8, '⋈' => "\\bowtie"u8, '∣' => "\\mid"u8, '∤' => "\\nmid"u8,
        // Arrows
        '→' => "\\to"u8, '←' => "\\leftarrow"u8, '↔' => "\\leftrightarrow"u8, '⇒' => "\\Rightarrow"u8, '⇐' => "\\Leftarrow"u8,
        '⇔' => "\\Leftrightarrow"u8, '↑' => "\\uparrow"u8, '↓' => "\\downarrow"u8, '↕' => "\\updownarrow"u8, '⇑' => "\\Uparrow"u8,
        '⇓' => "\\Downarrow"u8, '⇕' => "\\Updownarrow"u8, '↦' => "\\mapsto"u8, '⟶' => "\\longrightarrow"u8, '⟵' => "\\longleftarrow"u8,
        '⟷' => "\\longleftrightarrow"u8, '⟹' => "\\Longrightarrow"u8, '⟸' => "\\Longleftarrow"u8, '⟺' => "\\Longleftrightarrow"u8,
        '⟼' => "\\longmapsto"u8, '↗' => "\\nearrow"u8, '↘' => "\\searrow"u8, '↙' => "\\swarrow"u8, '↖' => "\\nwarrow"u8, '↩' => "\\hookleftarrow"u8,
        '↪' => "\\hookrightarrow"u8, '⇀' => "\\rightharpoonup"u8, '↼' => "\\leftharpoonup"u8, '⇌' => "\\rightleftharpoons"u8,
        '↶' => "\\curvearrowleft"u8, '↷' => "\\curvearrowright"u8,
        // Logic and sets
        '∀' => "\\forall"u8, '∃' => "\\exists"u8, '∄' => "\\nexists"u8, '¬' => "\\neg"u8, '∅' or '⌀' => "\\emptyset"u8, '∞' => "\\infty"u8,
        '∂' => "\\partial"u8, '∇' => "\\nabla"u8, '∴' => "\\therefore"u8, '∵' => "\\because"u8, 'ℵ' => "\\aleph"u8, 'ℶ' => "\\beth"u8,
        'ℏ' => "\\hbar"u8, 'ℓ' => "\\ell"u8, '℘' => "\\wp"u8, '℧' => "\\mho"u8, '√' => "\\surd"u8, '∠' => "\\angle"u8, '∡' => "\\measuredangle"u8,
        '△' => "\\triangle"u8, '□' or '◻' => "\\square"u8, '◊' => "\\lozenge"u8, '°' => "^{\\circ}"u8, '′' => "'"u8, '″' => "''"u8, '‴' => "'''"u8,
        '⁗' => "''''"u8, '…' => "\\ldots"u8, '⋯' => "\\cdots"u8, '⋮' => "\\vdots"u8, '⋱' => "\\ddots"u8, '⋰' => "\\iddots"u8,
        // Delimiters
        '⟨' or '〈' => "\\langle"u8, '⟩' or '〉' => "\\rangle"u8, '⌈' => "\\lceil"u8, '⌉' => "\\rceil"u8, '⌊' => "\\lfloor"u8, '⌋' => "\\rfloor"u8,
        '‖' => "\\Vert"u8,
        // Spacing and invisible characters
        '−' or '‐' or '‑' or '‒' or '–' => "-"u8, '\u2009' or '\u200A' or '\u2006' => "\\,"u8, '\u2005' or '\u2004' => "\\:"u8,
        '\u2003' or '\u2002' => "\\;"u8,
        _ => default,
    };

    /// <summary>Gets whether the character is one that <c>tex.rs</c> maps to the empty string.</summary>
    public static bool IsInvisible(int cp) => cp is 0x2061 or 0x2062 or 0x2063 or 0x2064 or 0x200B or 0xFEFF;

    /// <summary>Gets LaTeX for a character in a <c>\left</c> or <c>\right</c> position. A character that cannot stretch gives a dot.</summary>
    public static ReadOnlySpan<byte> Delimiter(int cp) => cp switch
    {
        '(' or '⟮' => "("u8, ')' or '⟯' => ")"u8, '[' => "["u8, ']' => "]"u8, '{' => "\\{"u8, '}' => "\\}"u8, '|' or '∣' => "|"u8,
        '‖' or '∥' => "\\Vert"u8, '⟨' or '〈' => "\\langle"u8, '⟩' or '〉' => "\\rangle"u8, '⌈' => "\\lceil"u8, '⌉' => "\\rceil"u8, '⌊' => "\\lfloor"u8,
        '⌋' => "\\rfloor"u8, '/' => "/"u8, '\\' => "\\backslash"u8, '↑' => "\\uparrow"u8, '↓' => "\\downarrow"u8, '↕' => "\\updownarrow"u8,
        '⇑' => "\\Uparrow"u8, '⇓' => "\\Downarrow"u8, '⇕' => "\\Updownarrow"u8,
        _ => "."u8,
    };

    /// <summary>Gets the accent command for a combining mark or its spacing equivalent, or an empty span.</summary>
    public static ReadOnlySpan<byte> Accent(int cp) => cp switch
    {
        '\u0300' or '`' => "\\grave"u8, '\u0301' or '´' => "\\acute"u8, '\u0302' or '^' or 'ˆ' => "\\hat"u8, '\u0303' or '~' or '˜' => "\\tilde"u8,
        '\u0304' or '¯' or 'ˉ' => "\\bar"u8, '\u0305' or '‾' or '⎴' => "\\overline"u8, '\u0306' or '˘' => "\\breve"u8, '\u0307' or '˙' => "\\dot"u8,
        '\u0308' or '¨' => "\\ddot"u8, '\u030A' or '˚' => "\\mathring"u8, '\u030C' or 'ˇ' => "\\check"u8, '\u0332' or '_' or '⎵' => "\\underline"u8,
        '\u20D6' or '←' => "\\overleftarrow"u8, '\u20D7' or '→' => "\\vec"u8, '\u20E1' or '↔' => "\\overleftrightarrow"u8, '\u20DB' => "\\dddot"u8,
        '\u20DC' => "\\ddddot"u8, '\u20EE' => "\\underleftarrow"u8, '\u20EF' => "\\underrightarrow"u8, '⏞' or '︷' => "\\overbrace"u8,
        '⏟' or '︸' => "\\underbrace"u8,
        _ => default,
    };

    /// <summary>Gets whether LaTeX predefines the function name (<c>\sin</c>).</summary>
    public static bool IsKnownFunction(ReadOnlySpan<byte> name) => Chars(name, stackalloc char[8]) is
        "arccos" or "arcsin" or "arctan" or "arg" or "cos" or "cosh" or "cot" or "coth" or "csc" or "deg" or "det" or "dim" or "exp" or
        "gcd" or "hom" or "inf" or "ker" or "lg" or "lim" or "liminf" or "limsup" or "ln" or "log" or "max" or "min" or "Pr" or "sec" or
        "sin" or "sinh" or "sup" or "tan" or "tanh"
        ;

    /// <summary>Gets an ASCII name as chars, which a switch can match against string constants. A name that is not ASCII or does not fit gives an empty span.</summary>
    internal static ReadOnlySpan<char> Chars(ReadOnlySpan<byte> name, Span<char> buffer) =>
        name.Length <= buffer.Length && Ascii.ToUtf16(name, buffer, out int written) == OperationStatus.Done ? buffer[..written] : default;

    /// <summary>
    /// Folds a Mathematical Alphanumeric Symbol, or a letterlike symbol in the same role, to its base character and font variant. Italic is the
    /// default math style, so it folds to <see cref="MathVariant.Plain"/>.
    /// </summary>
    /// <returns>The variant, or <see cref="MathVariant.None"/> when <paramref name="cp"/> is not such a symbol.</returns>
    public static MathVariant Fold(int cp, out int baseCp)
    {
        baseCp = 0;
        if (cp < 0x1D400)
        {
            int index = cp < 0x10000 ? Letterlike.IndexOf((char)cp, StringComparison.Ordinal) : -1;
            if (index < 0)
            {
                return MathVariant.None;
            }

            baseCp = LetterlikeBase[index];
            return index == 0 ? MathVariant.Plain : index < 12 ? MathVariant.Script : index < 17 ? MathVariant.Fraktur : MathVariant.DoubleStruck;
        }

        int offset = cp - 0x1D400;
        if (offset < 13 * 52)
        {
            (int style, int i) = Math.DivRem(offset, 52);
            baseCp = i < 26 ? 'A' + i : 'a' + i - 26;
            return Latin[style];
        }

        int greek = cp - 0x1D6A8;
        if (greek < 0)
        {
            return MathVariant.None;
        }

        if (greek < 5 * 58)
        {
            (int style, int i) = Math.DivRem(greek, 58);
            baseCp = i switch { <= 24 => GreekUpper[i], 25 => '∇', <= 50 => GreekLower[i - 26], _ => GreekExtra[i - 51] };
            return Greek[style];
        }

        int digit = cp - 0x1D7CE;
        if (digit is < 0 or >= 50)
        {
            return MathVariant.None;
        }

        baseCp = '0' + (digit % 10);
        return Digits[digit / 10];
    }

    /// <summary>Gets the font command of a variant, or an empty span for <see cref="MathVariant.Plain"/> and <see cref="MathVariant.None"/>.</summary>
    public static ReadOnlySpan<byte> Command(MathVariant variant) => variant switch
    {
        MathVariant.Bold => "\\mathbf"u8,
        MathVariant.BoldItalic => "\\boldsymbol"u8,
        MathVariant.Script => "\\mathcal"u8,
        MathVariant.Fraktur => "\\mathfrak"u8,
        MathVariant.DoubleStruck => "\\mathbb"u8,
        MathVariant.SansSerif => "\\mathsf"u8,
        MathVariant.Monospace => "\\mathtt"u8,
        MathVariant.Roman => "\\mathrm"u8,
        _ => default,
    };
}
