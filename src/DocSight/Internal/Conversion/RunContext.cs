using System.Runtime.InteropServices;
using DocSight.Internal.Styles;

namespace DocSight.Internal.Conversion;

/// <summary>The state of the run that <see cref="BodyReader"/> reads, as one value for the story stack. It is resolved when the first content of the run arrives.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct RunContext
{
    public int CharacterStyle;

    /// <summary>The properties that the run sets itself.</summary>
    public DirectRunProperties Direct;

    /// <summary><see cref="Value"/> is valid.</summary>
    public bool Resolved;

    /// <summary>The properties of the run after the paragraph style, the character style and the direct properties.</summary>
    public ResolvedRunProperties Value;

    /// <summary>Sets the state of a reader that has not met a run.</summary>
    public void Reset()
    {
        this = default;
        CharacterStyle = -1;
    }

    public void Begin()
    {
        CharacterStyle = -1;
        Direct = default;
        Resolved = false;
    }
}

