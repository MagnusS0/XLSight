using System.Runtime.InteropServices;

namespace PptSight.Internal.Slides;

/// <summary>
/// The placeholders of one layout, reduced to what a slide placeholder needs to find its type: the index and the type of each.
/// The table is a pure function of the layout part.
/// </summary>
internal sealed class LayoutPlaceholders
{
    /// <summary>Gets the table of a layout that PptSight could not read or found no placeholder in.</summary>
    public static LayoutPlaceholders Empty { get; } = new([]);

    private readonly Entry[] _entries;

    public LayoutPlaceholders(Entry[] entries)
    {
        _entries = entries;
    }

    /// <summary>Gets the number of placeholders in the table.</summary>
    public int Count => _entries.Length;

    /// <summary>
    /// Finds the type of a slide placeholder that has no <c>type</c> attribute: it takes the type of the layout placeholder with
    /// the same index. A placeholder whose index is the sentinel value or cannot be read, one that no layout placeholder matches, and a layout placeholder
    /// without a type give <see cref="PlaceholderType.Obj"/>, the schema default.
    /// </summary>
    /// <param name="header">The header of the slide placeholder.</param>
    /// <returns>The resolved type.</returns>
    public PlaceholderType ResolveTypeless(in ShapeHeader header)
    {
        if (!header.HasIndex)
        {
            return PlaceholderType.Obj;
        }

        foreach (Entry entry in _entries)
        {
            if (entry.HasIndex && entry.Index == header.Index)
            {
                return entry.Type;
            }
        }

        return PlaceholderType.Obj;
    }

    /// <summary>One placeholder of a layout.</summary>
    /// <param name="HasIndex">Whether the placeholder has an index that can match.</param>
    /// <param name="Index">The index.</param>
    /// <param name="Type">The type, <see cref="PlaceholderType.Obj"/> when the layout names none.</param>
    [StructLayout(LayoutKind.Auto)]
    public readonly record struct Entry(bool HasIndex, uint Index, PlaceholderType Type);
}
