// Ported from anydoc: https://github.com/firecrawl/anydoc/blob/0a6a4fd/src/shared/math/tex.rs (MIT)
namespace DocSight.Internal.Equations;

/// <summary>
/// The font variant of a Mathematical Alphanumeric Symbol. <see cref="Plain"/> is the italic default, which has no command.
/// <see cref="Roman"/> is the font that <c>m:sty p</c> selects, and no symbol folds to it.
/// </summary>
internal enum MathVariant : byte { None, Plain, Bold, BoldItalic, Script, Fraktur, DoubleStruck, SansSerif, Monospace, Roman }
