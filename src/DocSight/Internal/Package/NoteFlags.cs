namespace DocSight.Internal.Package;

/// <summary>The state of a note, kept in its <see cref="NoteRecord"/>.</summary>
[Flags]
internal enum NoteFlags : byte
{
    /// <summary>No flag.</summary>
    None = 0x0,

    /// <summary>The note is an endnote. A footnote has no flag.</summary>
    Endnote = 0x1,

    /// <summary>The definition of the note is written.</summary>
    Written = 0x2,

    /// <summary>A reference to the note was shown in the text.</summary>
    RefShown = 0x4,

    /// <summary>A reference to the note was dropped because its content is not shown.</summary>
    RefSuppressed = 0x8,

    /// <summary>The note was passed over in its phase because every reference to it was in content that is not shown, so it will not be written.</summary>
    Dropped = 0x10,
}
