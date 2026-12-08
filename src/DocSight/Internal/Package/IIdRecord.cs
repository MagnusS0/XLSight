namespace DocSight.Internal.Package;

/// <summary>A record whose id is a byte range in a shared arena.</summary>
internal interface IIdRecord
{
    /// <summary>Gets the offset of the id in the arena.</summary>
    public int IdStart { get; }

    /// <summary>Gets the length of the id in bytes.</summary>
    public int IdLength { get; }
}
