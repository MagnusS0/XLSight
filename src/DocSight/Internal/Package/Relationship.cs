using System.Runtime.InteropServices;

namespace DocSight.Internal.Package;

/// <summary>A relationship found by <see cref="RelationshipTable.TryGet"/>.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly ref struct Relationship
{
    /// <summary>Creates a relationship.</summary>
    /// <param name="kind">The kind of the relationship.</param>
    /// <param name="isExternal">Whether the target is outside the package, such as a web address.</param>
    /// <param name="target">The target as UTF-8, with entity references decoded.</param>
    public Relationship(RelationshipKind kind, bool isExternal, ReadOnlySpan<byte> target)
    {
        Kind = kind;
        IsExternal = isExternal;
        Target = target;
    }

    /// <summary>Gets the kind of the relationship.</summary>
    public RelationshipKind Kind { get; }

    /// <summary>Gets a value indicating whether the target is outside the package, such as a web address.</summary>
    public bool IsExternal { get; }

    /// <summary>Gets the target as UTF-8, with entity references decoded. It stays valid as long as the table.</summary>
    public ReadOnlySpan<byte> Target { get; }
}
