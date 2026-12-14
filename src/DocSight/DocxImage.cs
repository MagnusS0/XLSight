using System.IO.Compression;
using Sight.Common.Images;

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
    internal DocxImage(object owner, ZipArchiveEntry entry, int entryIndex, string partName)
    {
        Owner = owner;
        EntryIndex = entryIndex;
        EntryName = entry.FullName;
        Length = entry.Length;
        CompressedLength = entry.CompressedLength;
        Crc32 = entry.Crc32;
        PartName = partName;
        ContentType = ImageMediaType.Of(partName);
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

    // The token of the document that listed the image. The image keeps no reference to the document, its archive or its buffers, so an image
    // that outlives its document holds only these few fields.
    internal object Owner { get; }

    // The position of the entry in the zip directory. The document finds the entry there, never by name, so that entries whose names differ
    // only in case or in '\' and '/' each give their own bytes. The name, the sizes and the checksum confirm that the position still holds
    // the entry that the document listed.
    internal int EntryIndex { get; }

    internal string EntryName { get; }

    internal long Length { get; }

    internal long CompressedLength { get; }

    internal uint Crc32 { get; }

    // Tests whether an entry of an archive of the package is the entry that the image names.
    internal bool Names(ZipArchiveEntry entry) =>
        string.Equals(entry.FullName, EntryName, StringComparison.Ordinal)
        && entry.Length == Length
        && entry.CompressedLength == CompressedLength
        && entry.Crc32 == Crc32;

    /// <inheritdoc/>
    public override string ToString() => PartName;
}
