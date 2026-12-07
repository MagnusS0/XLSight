using System.Runtime.InteropServices;

namespace DocSight.Internal.Numbering;

/// <summary>One <c>w:abstractNum</c>. Its nine levels are in <see cref="NumberingTable"/> at <c>index * 9</c>.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct AbstractRecord
{
    /// <summary>The value of <c>w:abstractNumId</c>.</summary>
    public int Id;

    /// <summary>The offset of the decoded <c>w:numStyleLink</c> style id in the table arena.</summary>
    public int NumStyleLinkStart;

    /// <summary>The length of the <c>w:numStyleLink</c> id, or 0 when the definition has none.</summary>
    public byte NumStyleLinkLength;

    /// <summary>The offset of the decoded <c>w:styleLink</c> style id in the table arena.</summary>
    public int StyleLinkStart;

    /// <summary>The length of the <c>w:styleLink</c> id, or 0 when the definition has none.</summary>
    public byte StyleLinkLength;

    /// <summary>
    /// The index of the abstract definition that holds the levels, after <c>numStyleLink</c> chains: this definition
    /// when it has no link, when the link does not resolve, or when the chain has a cycle (MD-LST-14). Set by the link step.
    /// </summary>
    public int Source;

    /// <summary>
    /// The definition that anydoc would take the levels from: it follows only the <c>numId</c> of the numbering style, and it has no
    /// handling for a cycle. Only the deviation sidecar reads it.
    /// </summary>
    public int AnydocSource;
}
