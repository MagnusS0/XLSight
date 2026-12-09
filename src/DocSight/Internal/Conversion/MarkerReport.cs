using DocSight.Internal.Diagnostics;

namespace DocSight.Internal.Conversion;

/// <summary>What the deviation report needs to compare the marker of a paragraph with the marker that anydoc writes (MD-LST-02, MD-LST-14).</summary>
internal readonly record struct MarkerReport(bool IsHeading, bool OurOrdered, bool OurLiteral, string OurLabel, AnydocNumbering.Marker? Anydoc);
