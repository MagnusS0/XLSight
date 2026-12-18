using System.Runtime.InteropServices;

namespace DocSight.Internal.Package;

/// <summary>A relationship found by <see cref="RelationshipTable.TryGet"/>.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly ref struct Relationship
{
    public Relationship(RelationshipKind kind, bool isExternal, ReadOnlySpan<byte> target)
    {
        Kind = kind;
        IsExternal = isExternal;
        Target = target;
    }

    public RelationshipKind Kind { get; }

    public bool IsExternal { get; }

    /// <summary>Gets the target as UTF-8, with entity references decoded. It stays valid as long as the table.</summary>
    public ReadOnlySpan<byte> Target { get; }
}
