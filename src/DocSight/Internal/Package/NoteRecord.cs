using System.Runtime.InteropServices;

namespace DocSight.Internal.Package;

/// <summary>
/// What the table knows about one note that has visible content. The record holds no text, so the table stays small.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NoteRecord
{
    /// <summary>The value of <c>w:id</c>. It can be negative.</summary>
    public int Id;

    /// <summary>The position of the note element among the note elements of its part, counted from 0. It tells pass 2 which element is the definition.</summary>
    public uint Ordinal;

    /// <summary>The number of the note in the output, or 0 when it has none yet.</summary>
    public ushort Number;

    /// <summary>The kind and the state of the note.</summary>
    public NoteFlags Flags;

    /// <summary>Reserved. It keeps the record at 12 bytes.</summary>
    public byte Reserved;

    /// <summary>Gets a value indicating whether the note is an endnote.</summary>
    public readonly bool IsEndnote => (Flags & NoteFlags.Endnote) != NoteFlags.None;
}
