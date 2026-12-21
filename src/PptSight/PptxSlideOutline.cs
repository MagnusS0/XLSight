namespace PptSight;

/// <summary>One slide of the outline that <see cref="PptxDocument.ReadOutline"/> returns.</summary>
public sealed class PptxSlideOutline
{
    internal PptxSlideOutline(int number, string? title, bool isHidden, string? section)
    {
        Number = number;
        Title = title;
        IsHidden = isHidden;
        Section = section;
    }

    /// <summary>Gets the number of the slide: its position in the slide list, from 1.</summary>
    /// <value>The number that the slide heading shows and that <see cref="SlideRange"/> takes.</value>
    public int Number { get; }

    /// <summary>Gets the title of the slide, the text that its Markdown heading shows.</summary>
    /// <value>
    /// The plain text, on one line and not Markdown-escaped, cut at 1 KiB with an ellipsis. <see langword="null"/> when the slide
    /// has no title with visible text, so that its heading is <c># Slide N</c>.
    /// </value>
    public string? Title { get; }

    /// <summary>Gets a value indicating whether the slide is hidden in a slide show.</summary>
    public bool IsHidden { get; }

    /// <summary>Gets the name of the section that holds the slide.</summary>
    /// <value>
    /// The name as the flags comment of the heading shows it: quotes, tabs, <c>&lt;</c> and <c>&gt;</c> become spaces, the ends are trimmed,
    /// and the name is cut at 256 bytes. <see langword="null"/> when no section lists the slide or its name is empty.
    /// </value>
    public string? Section { get; }
}
