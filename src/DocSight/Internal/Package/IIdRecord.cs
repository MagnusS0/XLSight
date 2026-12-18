namespace DocSight.Internal.Package;

/// <summary>A record whose id is a byte range in a shared arena.</summary>
internal interface IIdRecord
{
    public int IdStart { get; }

    public int IdLength { get; }
}
