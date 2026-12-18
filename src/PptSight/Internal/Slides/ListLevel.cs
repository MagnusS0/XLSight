using System.Runtime.InteropServices;

namespace PptSight.Internal.Slides;

/// <summary>
/// The bullet properties of one level of a text style (<c>a:lvlNpPr</c>) or of one paragraph (<c>a:pPr</c>). Only the properties that the
/// Markdown output expresses are kept. The bullet element is a choice, so one record holds the whole bullet and a tier that sets it replaces
/// the bullet of every tier below.
/// </summary>
/// <param name="Kind">What the level says about the bullet.</param>
/// <param name="Format">The numerals of an automatic number.</param>
/// <param name="Delimiter">The characters around an automatic number.</param>
/// <param name="StartAt">The first number of an automatic number, 1 to 32767.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ListLevel(BulletKind Kind, NumberFormat Format, NumberDelimiter Delimiter, ushort StartAt)
{
    /// <summary>Gets the number of levels of a text style (<c>lvl1pPr</c> to <c>lvl9pPr</c>).</summary>
    public const int Count = 9;

    /// <summary>Gets a value indicating whether Markdown writes a list item for the level.</summary>
    public bool IsListItem => Kind is BulletKind.Bullet or BulletKind.Number;
}
