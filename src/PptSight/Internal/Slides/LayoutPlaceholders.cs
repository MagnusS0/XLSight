using System.Runtime.InteropServices;

namespace PptSight.Internal.Slides;

/// <summary>
/// The placeholders of one layout, reduced to what a slide needs: the index and the type of each placeholder, so that a placeholder without a
/// type finds its type, and the bullet properties that the cascade gives each placeholder, so that a paragraph finds its list properties. The
/// table is a pure function of the layout part, its master and the presentation.
/// </summary>
internal sealed class LayoutPlaceholders
{
    /// <summary>Gets the table of a layout that PptSight could not read or found no placeholder in.</summary>
    public static LayoutPlaceholders Empty { get; } = new([], [], [], []);

    private readonly Entry[] _entries;
    private readonly ListLevel[] _title;
    private readonly ListLevel[] _body;
    private readonly ListLevel[] _other;

    /// <summary>Creates a table.</summary>
    /// <param name="entries">The placeholders of the layout.</param>
    /// <param name="title">The levels of a title placeholder that the layout does not have, with the master and the defaults resolved.</param>
    /// <param name="body">The same for a body placeholder.</param>
    /// <param name="other">The levels of a shape that is no placeholder, such as a text box, or a placeholder of another class.</param>
    public LayoutPlaceholders(Entry[] entries, ListLevel[] title, ListLevel[] body, ListLevel[] other)
    {
        _entries = entries;
        _title = title;
        _body = body;
        _other = other;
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

    /// <summary>
    /// Gives the inherited bullet properties of a shape: the layout placeholder that the shape matches, resolved over its master placeholder, the
    /// text style of the master and the defaults of the presentation. The match is by index first, then by the class of the type; the index
    /// 4294967295 matches nothing. A placeholder that matches no layout placeholder takes the class tiers of the master. A shape that is no placeholder takes the
    /// <c>otherStyle</c> of the master and the defaults.
    /// </summary>
    /// <param name="header">The header of the shape, with its type resolved.</param>
    /// <returns>The nine levels, or an empty span when no tier sets a bullet.</returns>
    public ReadOnlySpan<ListLevel> StyleOf(in ShapeHeader header)
    {
        if (!header.IsPlaceholder)
        {
            return _other;
        }

        if (header.HasIndex)
        {
            foreach (Entry entry in _entries)
            {
                if (entry.HasIndex && entry.Index == header.Index)
                {
                    return entry.Levels;
                }
            }
        }

        PlaceholderClass placeholderClass = PlaceholderClasses.Of(header.Type);
        foreach (Entry entry in _entries)
        {
            if (PlaceholderClasses.Of(entry.Type) == placeholderClass)
            {
                return entry.Levels;
            }
        }

        return placeholderClass switch
        {
            PlaceholderClass.Title => _title,
            PlaceholderClass.Body => _body,
            _ => _other,
        };
    }

    /// <summary>One placeholder of a layout.</summary>
    /// <param name="HasIndex">Whether the placeholder has an index that can match.</param>
    /// <param name="Index">The index.</param>
    /// <param name="Type">The type, <see cref="PlaceholderType.Obj"/> when the layout names none.</param>
    /// <param name="Levels">The bullet properties after the cascade, or an empty array when no tier sets one.</param>
    [StructLayout(LayoutKind.Auto)]
    public readonly record struct Entry(bool HasIndex, uint Index, PlaceholderType Type, ListLevel[] Levels);
}
