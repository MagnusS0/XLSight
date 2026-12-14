namespace PptSight.Internal.Package;

/// <summary>A package that an <see cref="ArchivePool"/> lends to one operation. Disposing the lease returns the archive.</summary>
/// <param name="pool">The pool.</param>
/// <param name="package">The package over the lent archive.</param>
internal readonly struct ArchiveLease(ArchivePool pool, PptxPackage package) : IDisposable
{
    /// <summary>Gets the package over the lent archive.</summary>
    public PptxPackage Package => package;

    /// <inheritdoc/>
    public void Dispose() => pool.Return(package);
}
