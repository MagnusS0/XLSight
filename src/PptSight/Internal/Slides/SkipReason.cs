namespace PptSight.Internal.Slides;

/// <summary>Why the filter policy dropped a shape. Each reason has an exclusion row in the Markdown contract.</summary>
internal enum SkipReason : byte
{
    /// <summary>A date or slide-number placeholder (PS-EXC-03).</summary>
    DateOrSlideNumber,

    /// <summary>A footer placeholder (PS-EXC-04).</summary>
    Footer,

    /// <summary>A shape that the author hid in the selection pane (PS-EXC-08).</summary>
    HiddenShape,

    /// <summary>A header or slide-image placeholder of a notes page (PS-EXC-22).</summary>
    NotesFurniture,
}
