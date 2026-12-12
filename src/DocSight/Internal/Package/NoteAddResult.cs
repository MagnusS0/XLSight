namespace DocSight.Internal.Package;

/// <summary>The result of <see cref="NoteTable.TryAdd"/>.</summary>
internal enum NoteAddResult : byte
{
    /// <summary>The note got a record.</summary>
    Added,

    /// <summary>An earlier note with the same kind and id has a record. The first non-blank definition wins.</summary>
    Duplicate,

    /// <summary>The table holds the most notes it may hold. The note has no record.</summary>
    Capped,
}
