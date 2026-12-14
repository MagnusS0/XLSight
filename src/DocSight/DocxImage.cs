using System.IO.Compression;

namespace DocSight;

/// <summary>
/// A part that a <see cref="DocxDocument"/> lists as an image. Get one from <see cref="DocxDocument.GetImages"/> or
/// <see cref="DocxDocument.TryGetImage"/>, and copy its bytes with <see cref="DocxDocument.CopyImageTo"/>.
/// </summary>
/// <remarks>
/// The part is a part that the package labels as an image. DocSight does not check that its bytes are an image of
/// <see cref="ContentType"/>. An image belongs to the document that listed it and works only with that document.
/// </remarks>
public sealed class DocxImage
{
    internal DocxImage(DocxDocument owner, ZipArchiveEntry entry, int entryIndex, string partName)
    {
        Owner = owner;
        Entry = entry;
        EntryIndex = entryIndex;
        PartName = partName;
        ContentType = ContentTypeOf(partName);
    }

    /// <summary>
    /// Gets the name of the image part in the package, with no leading slash, such as <c>word/media/image1.png</c>.
    /// </summary>
    /// <value>
    /// The zip entry name with <c>\</c> written as <c>/</c>. This is the destination that the converter writes for the image when
    /// <see cref="DocxMarkdownOptions.ImageBaseUrl"/> is not set, before Markdown escaping. The name is untrusted document content.
    /// </value>
    public string PartName { get; }

    /// <summary>Gets the media type that the extension of <see cref="PartName"/> suggests, such as <c>image/png</c>.</summary>
    /// <value>
    /// One of <c>image/png</c>, <c>image/jpeg</c>, <c>image/gif</c>, <c>image/bmp</c>, <c>image/tiff</c>, <c>image/webp</c>,
    /// <c>image/svg+xml</c>, <c>image/emf</c>, <c>image/wmf</c> and <c>image/vnd.ms-photo</c>, or <c>application/octet-stream</c> for any
    /// other extension. The value comes from the name, which the document chooses. Check the first bytes before you trust it.
    /// </value>
    public string ContentType { get; }

    internal DocxDocument Owner { get; }

    // The entry that the relationship resolved to. It is kept, never looked up again by name, so that entries whose names differ only in
    // case or in '\' and '/' each give their own bytes.
    internal ZipArchiveEntry Entry { get; }

    // The position of Entry in the zip directory, which finds the same entry in a pooled archive of a file-backed document.
    internal int EntryIndex { get; }

    /// <inheritdoc/>
    public override string ToString() => PartName;

    private static string ContentTypeOf(string partName)
    {
        int dot = partName.LastIndexOf('.');
        ReadOnlySpan<char> extension = dot > partName.LastIndexOf('/') ? partName.AsSpan(dot + 1) : default;
        return extension switch
        {
            _ when extension.Equals("png", StringComparison.OrdinalIgnoreCase) => "image/png",
            _ when extension.Equals("jpg", StringComparison.OrdinalIgnoreCase) || extension.Equals("jpeg", StringComparison.OrdinalIgnoreCase) => "image/jpeg",
            _ when extension.Equals("gif", StringComparison.OrdinalIgnoreCase) => "image/gif",
            _ when extension.Equals("bmp", StringComparison.OrdinalIgnoreCase) => "image/bmp",
            _ when extension.Equals("tif", StringComparison.OrdinalIgnoreCase) || extension.Equals("tiff", StringComparison.OrdinalIgnoreCase) => "image/tiff",
            _ when extension.Equals("webp", StringComparison.OrdinalIgnoreCase) => "image/webp",
            _ when extension.Equals("svg", StringComparison.OrdinalIgnoreCase) => "image/svg+xml",
            _ when extension.Equals("emf", StringComparison.OrdinalIgnoreCase) => "image/emf",
            _ when extension.Equals("wmf", StringComparison.OrdinalIgnoreCase) => "image/wmf",
            _ when extension.Equals("wdp", StringComparison.OrdinalIgnoreCase) => "image/vnd.ms-photo",
            _ => "application/octet-stream",
        };
    }
}
