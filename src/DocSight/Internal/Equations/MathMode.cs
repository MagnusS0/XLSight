// Derived from anydoc (MIT): https://github.com/firecrawl/anydoc/blob/0a6a4fd/src/shared/math/omml.rs. See THIRD-PARTY-NOTICES.txt in the package.
namespace DocSight.Internal.Equations;

/// <summary>How the text of a run is read: as math text, as a function name (in <c>m:fName</c>), or with <c>&amp;</c> as an alignment point (in a row of <c>m:eqArr</c>).</summary>
internal enum MathMode : byte { Math, FunctionName, Array }
