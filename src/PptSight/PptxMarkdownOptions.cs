using Sight.Common.Markdown;

namespace PptSight;

/// <summary>Options for a conversion of a presentation to Markdown.</summary>
public sealed class PptxMarkdownOptions
{
    private long? _maxOutputBytes;
    private string? _imageBaseUrl;

    internal static PptxMarkdownOptions Default { get; } = new();

    /// <summary>
    /// Gets or initializes the most bytes of Markdown that PptSight writes, including the truncation notice. The default, <see langword="null"/>, has no limit.
    /// </summary>
    /// <value>
    /// <see langword="null"/> for no limit, or a value of at least 0. When the output reaches the limit, PptSight truncates it: it stops after the last complete
    /// unit that fits (a heading, a paragraph, a list item, a table, or a piece of a long one), then writes a notice that names the slide. The result reports the truncation
    /// through <see cref="PptxMarkdownResult.IsTruncated"/>. If even the notice does not fit, the output is empty.
    /// </value>
    /// <remarks>Set a limit when you convert input that you do not trust: a small file can expand to a very large output.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public long? MaxOutputBytes
    {
        get => _maxOutputBytes;
        init
        {
            if (value is { } limit)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(limit, nameof(value));
            }

            _maxOutputBytes = value;
        }
    }

    /// <summary>
    /// Gets or initializes the text that PptSight writes before the part name of each embedded picture and each media file. The default, <see langword="null"/>, writes
    /// the part name alone: <c>![alt](ppt/media/image1.png)</c>.
    /// </summary>
    /// <value>
    /// <see langword="null"/>, or a URL or path that ends with <c>/</c>, such as <c>https://example.com/deck-42/</c>. PptSight concatenates the value
    /// and the part name as they are. It does not add a <c>/</c> and does not encode the part name. External pictures and links do not use this value.
    /// </value>
    /// <remarks>
    /// The part name is the name of the picture in the .pptx zip archive. Use it to fetch the picture from the package, or to map the destination to
    /// a location where the host has stored the picture.
    /// </remarks>
    /// <exception cref="ArgumentException">The value has the scheme <c>javascript</c>, <c>vbscript</c> or <c>data</c>.</exception>
    public string? ImageBaseUrl
    {
        get => _imageBaseUrl;
        init
        {
            if (value is not null && !LinkDestination.IsUsable(System.Text.Encoding.UTF8.GetBytes(value), isImage: false))
            {
                throw new ArgumentException("The image base URL must not have the scheme javascript, vbscript or data.", nameof(value));
            }

            _imageBaseUrl = value;
        }
    }

    /// <summary>Gets or initializes a value indicating whether PptSight writes the speaker notes of each slide. The default is <see langword="true"/>.</summary>
    /// <value><see langword="true"/> to write the notes of a slide after its content; <see langword="false"/> to leave them out.</value>
    public bool IncludeNotes { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether PptSight writes hidden slides. The default is <see langword="true"/>.</summary>
    /// <value>
    /// <see langword="true"/> to write a hidden slide and flag it in a comment after its heading; <see langword="false"/> to skip it.
    /// A skipped slide keeps its number, so the numbers of the other slides do not change.
    /// </value>
    public bool IncludeHiddenSlides { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether PptSight writes the comments of each slide. The default is <see langword="false"/>.</summary>
    /// <value>
    /// <see langword="true"/> to write the comments of a slide under <c>## Comments</c>, after its notes. Each comment is a list item <c>- Author: text</c>, and a reply is an item one level down, under
    /// the comment that starts its thread. <see langword="false"/> does not read the comments parts.
    /// </value>
    /// <remarks>
    /// PptSight reads the modern comments of PowerPoint (<c>modernComment_*.xml</c>, with the authors of <c>authors.xml</c>) and the legacy ones (<c>commentN.xml</c>, with <c>commentAuthors.xml</c>).
    /// A slide that has both gets the modern comments. A slide writes at most 256 comments, and a line counts the others. The output of the section counts toward <see cref="MaxOutputBytes"/>.
    /// </remarks>
    public bool IncludeComments { get; init; }

    /// <summary>Gets or initializes the slides to convert. The default, <see langword="null"/>, converts every slide.</summary>
    /// <value>
    /// <see langword="null"/> for every slide, or a <see cref="SlideRange"/>. A range that starts after the last slide selects no slides.
    /// </value>
    public SlideRange? Slides { get; init; }
}
