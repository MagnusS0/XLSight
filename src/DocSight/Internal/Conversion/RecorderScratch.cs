using System.Text;
using DocSight.Internal.Diagnostics;

namespace DocSight.Internal.Conversion;

/// <summary>
/// The text that the deviation recorder collects while one paragraph is read. A paragraph of a story that starts inside another
/// paragraph needs a set of its own, because it clears these values at its start and the paragraph around the story must
/// keep its values until it ends. <see cref="BodyReader"/> holds one set for each story depth.
/// </summary>
internal sealed class RecorderScratch
{
    /// <summary>Gets the text that DocSight inserts in the paragraph.</summary>
    public TextInsertions Insertions { get; } = new();

    /// <summary>Gets the glyph of a check box control that DocSight replaces.</summary>
    public StringBuilder CheckboxGlyph { get; } = new();

    /// <summary>Gets the first words of a list item or a numbered heading, which tie its marker to the item in the deviation report.</summary>
    public StringBuilder Snippet { get; } = new();
}
