namespace Sight.Common.Archives;

/// <summary>A package that an <see cref="ArchivePool{TPackage}"/> lends to one operation. Disposing the lease returns the archive.</summary>
/// <param name="pool">The pool.</param>
/// <param name="package">The package over the lent archive.</param>
internal readonly struct ArchiveLease<TPackage>(ArchivePool<TPackage> pool, TPackage package) : IDisposable
    where TPackage : class, IPooledPackage<TPackage>
{
    /// <summary>Gets the package over the lent archive.</summary>
    public TPackage Package => package;

    /// <inheritdoc/>
    public void Dispose() => pool.Return(package);
}
