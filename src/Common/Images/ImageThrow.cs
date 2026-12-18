namespace Sight.Common.Images;

/// <summary>
/// Exception factories that the image code uses for errors with a product exception type. Each product that links the Images area implements these
/// partial methods, so a failed copy throws the exception type of the product, with the kind that the contract of the product names.
/// </summary>
internal static partial class ImageThrow
{
    /// <summary>Creates the invalid-package exception for an entry that cannot be opened or decompressed.</summary>
    /// <param name="inner">The exception of System.IO.Compression.</param>
    /// <returns>The exception to throw.</returns>
    internal static partial Exception Damaged(Exception inner);

    /// <summary>Creates the invalid-package exception for an entry whose size or CRC-32 differs from the zip directory.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The exception to throw.</returns>
    internal static partial Exception Mismatch(string message);

    /// <summary>Creates the limit exception for an image that passes the cap of a copy.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The exception to throw.</returns>
    internal static partial Exception TooLarge(string message);

    /// <summary>Tests whether an exception of a read is a defect, not an error that passes through with its own type.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns><see langword="true"/> for a defect.</returns>
    internal static partial bool IsDefect(Exception exception);

    /// <summary>Wraps a defect of a read as the internal-error exception of the product.</summary>
    /// <param name="exception">The exception that <see cref="IsDefect"/> accepted.</param>
    /// <returns>The exception to throw.</returns>
    internal static partial Exception Defect(Exception exception);
}
