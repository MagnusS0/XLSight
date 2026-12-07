using System.Runtime.InteropServices;
using DocSight.Internal.Styles;

namespace DocSight.Internal.Markdown;

/// <summary>One item of a paragraph: a run of text or a break.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct InlineItem
{
    /// <summary>The offset of the text in the buffer. For a break, the offset where it occurred.</summary>
    public int Start;

    /// <summary>The length of the text in bytes. Zero for a break.</summary>
    public int Length;

    /// <summary>The kind of the item.</summary>
    public InlineKind Kind;

    /// <summary>The emphasis of a text item: <see cref="RunToggles.Bold"/>, <see cref="RunToggles.Italic"/> and <see cref="RunToggles.Strike"/>.</summary>
    public RunToggles Style;
}
