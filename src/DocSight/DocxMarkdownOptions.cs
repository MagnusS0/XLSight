using DocSight.Internal.Markdown;
using DocSight.Internal.Package;

namespace DocSight;

/// <summary>Options for <see cref="DocxMarkdown"/>.</summary>
public sealed class DocxMarkdownOptions
{
    private long? _maxOutputBytes;
    private string? _imageBaseUrl;

    /// <summary>Gets the shared default options instance.</summary>
    public static DocxMarkdownOptions Default { get; } = new();

    /// <summary>
    /// Gets or initializes the most bytes of Markdown that DocSight writes, including the truncation notice. The default, <see langword="null"/>, has no limit.
    /// </summary>
    /// <value>
    /// <see langword="null"/> for no limit, or a value of at least 0. When the output reaches the limit, DocSight truncates it: it stops after the last complete
    /// unit that fits (a heading, a paragraph, a list item, a table, or a piece of a long one), then writes a notice. The result reports the truncation
    /// through <see cref="DocxMarkdownResult.IsTruncated"/>. If even the notice does not fit, the output is empty.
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
    /// Gets or initializes the text that DocSight writes before the part name of each embedded image. The default, <see langword="null"/>, writes
    /// the part name alone: <c>![alt](word/media/image1.png)</c>.
    /// </summary>
    /// <value>
    /// <see langword="null"/>, or a URL or path that ends with <c>/</c>, such as <c>https://example.com/doc-42/</c>. DocSight concatenates the value
    /// and the part name as they are, so <c>https://example.com/doc-42/</c> gives <c>![alt](https://example.com/doc-42/word/media/image1.png)</c>.
    /// It does not add a <c>/</c> and does not encode the part name. An image whose destination would pass 4,096 UTF-8 bytes writes its alt
    /// text as plain text instead. External images do not use this value.
    /// </value>
    /// <remarks>
    /// The part name is the name of the image in the .docx zip archive. Use it to fetch the image from the package, or to map the destination to
    /// a location where the host has stored the image.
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

    internal DocxLimits? Limits { get; init; }
}
