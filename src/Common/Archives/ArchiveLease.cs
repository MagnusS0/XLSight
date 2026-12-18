namespace Sight.Common.Archives;

/// <summary>A package that an <see cref="ArchivePool{TPackage}"/> lends to one operation. Disposing the lease returns the archive.</summary>
internal readonly struct ArchiveLease<TPackage>(ArchivePool<TPackage> pool, TPackage package) : IDisposable
    where TPackage : class, IPooledPackage<TPackage>
{
    public TPackage Package => package;

    public void Dispose() => pool.Return(package);
}
