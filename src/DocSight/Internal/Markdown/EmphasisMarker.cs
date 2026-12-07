using System.Runtime.InteropServices;

namespace DocSight.Internal.Markdown;

/// <summary>An emphasis marker (<c>**</c>, <c>*</c> or <c>~~</c>) that the renderer wrote, and where.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct EmphasisMarker
{
    /// <summary>The offset of the marker in the unit buffer.</summary>
    public int Position;

    /// <summary>The marker character, <c>*</c> or <c>~</c>.</summary>
    public byte Character;

    /// <summary>The length of the marker, 1 or 2.</summary>
    public byte Width;

    /// <summary>Whether the marker closes emphasis.</summary>
    public bool Closing;

    /// <summary>The index of the run that wrote the marker.</summary>
    public int Owner;

    /// <summary>Set by <see cref="EmphasisCheck.Check"/> when the marker cannot do its job.</summary>
    public bool Failed;
}
