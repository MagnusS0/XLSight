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

    /// <summary>
    /// Creates a table. <paramref name="title"/> and <paramref name="body"/> hold the levels of a placeholder of that class that the layout does not have, and
    /// <paramref name="other"/> those of a shape that is no placeholder or of another class, all with the master and the defaults resolved.
    /// </summary>
    public LayoutPlaceholders(Entry[] entries, ListLevel[] title, ListLevel[] body, ListLevel[] other)
    {
        _entries = entries;
        _title = title;
        _body = body;
        _other = other;
    }

    /// <summary>
    /// Finds the type of a slide placeholder that has no <c>type</c> attribute: it takes the type of the layout placeholder with
    /// the same index. A placeholder whose index is the sentinel value or cannot be read, one that no layout placeholder matches, and a layout placeholder
    /// without a type give <see cref="PlaceholderType.Obj"/>, the schema default.
    /// </summary>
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

    /// <summary>One placeholder of a layout. <c>Type</c> is <see cref="PlaceholderType.Obj"/> when the layout names none, and <c>Levels</c> is empty when no tier sets a bullet.</summary>
    [StructLayout(LayoutKind.Auto)]
    public readonly record struct Entry(bool HasIndex, uint Index, PlaceholderType Type, ListLevel[] Levels);
}
