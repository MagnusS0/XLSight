using System.IO.Compression;
using Microsoft.Win32.SafeHandles;

namespace Sight.Common.Archives;

/// <summary>What an <see cref="ArchivePool{TPackage}"/> needs from the package type of a product.</summary>
/// <typeparam name="TPackage">The package type itself.</typeparam>
internal interface IPooledPackage<TPackage>
    where TPackage : class, IPooledPackage<TPackage>
{
    /// <summary>Gets the message of the exception for an operation that starts while another one holds the only archive of a stream-backed document.</summary>
    public static abstract string ConcurrencyMessage { get; }

    /// <summary>Tests whether an exception is the product's own error, such as a limit that a zip directory passes.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns><see langword="true"/> for the product's exception type.</returns>
    public static abstract bool IsProductException(Exception exception);

    /// <summary>Gets the archive that the package reads.</summary>
    public ZipArchive Archive { get; }

    /// <summary>Gets a value indicating whether the package reads a plain file, so that more archives can open over its handle.</summary>
    public bool IsPositionalFile { get; }

    /// <summary>Gets the handle of the file that the package reads, when <see cref="IsPositionalFile"/> is <see langword="true"/>.</summary>
    /// <returns>The handle.</returns>
    public SafeFileHandle GetFileHandle();

    /// <summary>Creates a package over another archive of the same file. The view shares what the package reads once.</summary>
    /// <param name="archive">The archive. The view does not own it.</param>
    /// <returns>The view.</returns>
    public TPackage CreateView(ZipArchive archive);

    /// <summary>Checks the zip directory that a stream holds against the limits of the package, before a <see cref="ZipArchive"/> reads it.</summary>
    /// <param name="stream">The stream.</param>
    public void CheckDirectory(Stream stream);
}
