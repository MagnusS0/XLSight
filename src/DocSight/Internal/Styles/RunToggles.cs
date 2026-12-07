namespace DocSight.Internal.Styles;

/// <summary>
/// The run properties that Word treats as toggle properties and that DocSight reads
/// (ECMA-376 Part 1, section 17.7.3). Within the style hierarchy, a style that sets one of them to
/// true flips the inherited value. Direct formatting sets the value outright.
/// </summary>
[Flags]
internal enum RunToggles : byte
{
    /// <summary>No toggle is set.</summary>
    None = 0,

    /// <summary><c>w:b</c>.</summary>
    Bold = 1,

    /// <summary><c>w:i</c>.</summary>
    Italic = 2,

    /// <summary><c>w:strike</c> or <c>w:dstrike</c>. Both give one strikethrough state (MD-INL-01).</summary>
    Strike = 4,

    /// <summary><c>w:caps</c>.</summary>
    Caps = 8,

    /// <summary><c>w:vanish</c>: the text is hidden (MD-DOC-05).</summary>
    Vanish = 16,
}
