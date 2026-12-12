// Derived from anydoc (MIT): https://github.com/firecrawl/anydoc/blob/0a6a4fd/src/shared/math/omml.rs. See THIRD-PARTY-NOTICES.txt in the package.
namespace DocSight.Internal.Equations;

/// <summary>What an open element of an equation is. The kind decides how its children and its end tag are handled. The kinds from <see cref="Fraction"/> on compose their arguments at the end tag.</summary>
internal enum OmmlKind : byte
{
    Walk,       // the equation root, an unknown element, or an argument that is written in place
    Skipped,    // an element that anydoc never visits, with everything below it
    Properties, // a property element: its children set properties of the element that owns it
    Argument,   // an argument that is converted at the end of the arena and composed at the end tag of its structure
    Run,        // m:r: collects the text of its m:t children and converts it at its end tag
    RunText,    // m:t in a run: the text is collected raw
    Text,       // m:t outside a run: the text is converted at its end tag
    MatrixRow,  // m:mr
    Delimited,  // m:d
    Matrix,     // m:m
    EqArray,    // m:eqArr
    Fraction,
    Superscript,
    Subscript,
    SubSup,
    PreScript,
    Radical,
    Nary,
    Function,
    Accent,
    Bar,
    BorderBox,
    Phantom,
    GroupChar,
    LimLow,
    LimUpp,
}
