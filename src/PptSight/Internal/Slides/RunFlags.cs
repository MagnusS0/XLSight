namespace PptSight.Internal.Slides;

/// <summary>The direct properties of a run that the content sink receives. The first three bits match <c>EmphasisStyle</c> of the Markdown writer.</summary>
[Flags]
internal enum RunFlags : byte
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Strike = 4,

    /// <summary>The baseline is raised (<c>baseline</c> above 0).</summary>
    Superscript = 8,

    /// <summary>The baseline is lowered (<c>baseline</c> below 0).</summary>
    Subscript = 16,
}
