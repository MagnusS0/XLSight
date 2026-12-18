using System.Runtime.InteropServices;

namespace Sight.Common.Markdown;

/// <summary>An emphasis marker (<c>**</c>, <c>*</c> or <c>~~</c>) that the renderer wrote, and where.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct EmphasisMarker
{
    public int Position;

    public byte Character;

    public byte Width;

    public bool Closing;

    public int Owner;

    /// <summary>Set by <see cref="EmphasisCheck.Check"/> when the marker cannot do its job.</summary>
    public bool Failed;
}
