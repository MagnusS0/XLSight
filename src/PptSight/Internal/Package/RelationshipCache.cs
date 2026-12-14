namespace PptSight.Internal.Package;

/// <summary>
/// Keeps the relationship tables that one slide needs, so that a slide part reads its <c>.rels</c> part once instead of once for the layout,
/// once for the pictures and links, and once for the notes.
/// </summary>
/// <remarks>
/// A hit charges the inflate budget the amount that the first read charged, so the budget and the limit errors are the same as when every use reads
/// the part again. The cache holds at most <see cref="Capacity"/> tables and replaces the oldest, so the tables of earlier slides leave on their own.
/// It is not thread safe.
/// </remarks>
internal sealed class RelationshipCache(PptxPackage package, InflateBudget budget)
{
    private const int Capacity = 4;

    private readonly Entry[] _entries = new Entry[Capacity];
    private int _next;

    /// <summary>Reads the relationships of a part, or gives the table of an earlier read.</summary>
    /// <param name="ownerPartPath">The part name of the owner of the relationships.</param>
    /// <returns>The table.</returns>
    /// <exception cref="PptSightException">The part exceeds a limit, or the budget is used up.</exception>
    public RelationshipTable Get(string ownerPartPath)
    {
        foreach (Entry entry in _entries)
        {
            if (entry.Table is not null && string.Equals(entry.Owner, ownerPartPath, StringComparison.Ordinal))
            {
                budget.Charge(entry.Charge);
                return entry.Table;
            }
        }

        long before = budget.Remaining;
        RelationshipTable table = package.ReadRelationships(ownerPartPath, budget);
        _entries[_next] = new Entry(ownerPartPath, table, before - budget.Remaining);
        _next = (_next + 1) % Capacity;
        return table;
    }

    private readonly record struct Entry(string Owner, RelationshipTable? Table, long Charge);
}
