using System.Runtime.InteropServices;
using DocSight.Internal.Styles;

namespace DocSight.Internal.Markdown;

/// <summary>One item of a paragraph: a run of text, a break, a link boundary, a check box or a note reference.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct InlineItem
{
    /// <summary>The offset of the text in the buffer. For an item without text, the offset where it occurred.</summary>
    public int Start;

    /// <summary>The length of the text in bytes. Zero for an item that is not text, except an image: the length of its target in bytes.</summary>
    public int Length;

    /// <summary>For a link start: the offset of its destination in the auxiliary area of the buffer. For an image: the offset of its alt text, which its target follows. For an equation: the offset of its LaTeX. For a note reference: the number of the note.</summary>
    public int AuxStart;

    /// <summary>For a link start: the length of its destination in bytes. For an image: the length of its alt text. For an equation: the length of its LaTeX.</summary>
    public int AuxLength;

    /// <summary>The kind of the item.</summary>
    public InlineKind Kind;

    /// <summary>The emphasis of a text item: <see cref="RunToggles.Bold"/>, <see cref="RunToggles.Italic"/> and <see cref="RunToggles.Strike"/>.</summary>
    public RunToggles Style;

    /// <summary>The properties of a link start or a check box.</summary>
    public InlineFlags Flags;
}
