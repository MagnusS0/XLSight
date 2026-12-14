namespace Sight.Common.Images;

/// <summary>The media type that the extension of an image part name suggests.</summary>
internal static class ImageMediaType
{
    /// <summary>Finds the media type for a part name.</summary>
    /// <param name="partName">The part name, with <c>/</c> as the separator.</param>
    /// <returns>One of the image types of the formats that Office stores, or <c>application/octet-stream</c> for any other extension.</returns>
    public static string Of(string partName)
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
