using System.Runtime.InteropServices;

namespace DocSight.Internal.Diagnostics;

/// <summary>
/// Builds the nested lists of a run of list items the way anydoc does, and compares the item counts and the depth with the lists that
/// DocSight writes, for the deviation sidecar (MD-LST-05).
/// </summary>
/// <remarks>
/// <para>
/// The class follows <c>build_lists</c> in <c>src/shared/list.rs</c> of anydoc (https://github.com/firecrawl/anydoc, MIT). anydoc takes
/// the lowest level of the whole run as the root level, and an item that is deeper than that level and has no parent item before it
/// gets an empty parent item. It then indents the children of an item by the whole marker, label included. CommonMark reads a line
/// that is 4 or more columns inside its parent item as text of the parent, so the items below a parent with a long label (4 or more
/// columns for the label and its space) are lost to a Markdown parser, with all their descendants.
/// </para>
/// <para>Only the diagnostics path uses this type. It allocates freely.</para>
/// </remarks>
internal sealed class AnydocListShape
{
    private const int LostLabelColumns = 4;

    private readonly List<Entry> _entries = [];
    private readonly List<Entry> _anydocEntries = [];
    private int _ourMaxDepth;
    private int _anydocMaxDepth;
    private int _anydocOrdered;
    private int _anydocUnordered;
    private int _orderedDelta;
    private int _unorderedDelta;

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Entry(int Level, bool Ordered, int LabelColumns);

    /// <summary>Adds an item to the run that is open.</summary>
    /// <param name="level">The level 0 to 8 of the item.</param>
    /// <param name="ordered">Whether the item has a native number.</param>
    /// <param name="labelColumns">The number of characters of the literal marker with its space, or 0 when the item has none.</param>
    /// <param name="depth">The depth of the item in the output of DocSight, from 0.</param>
    /// <param name="inAnydoc">Whether anydoc reads the paragraph as a list item too. A paragraph that only the default paragraph style numbers is an ordinary paragraph there (MD-BLK-13), so it takes no part in the lists that anydoc builds.</param>
    public void Add(int level, bool ordered, int labelColumns, int depth, bool inAnydoc = true)
    {
        var entry = new Entry(level, ordered, labelColumns);
        _entries.Add(entry);
        if (inAnydoc)
        {
            _anydocEntries.Add(entry);
        }

        _ourMaxDepth = Math.Max(_ourMaxDepth, depth + 1);
    }

    /// <summary>Ends the run: adds how many items anydoc has more or fewer than DocSight to the totals of the document, and forgets the run.</summary>
    /// <param name="recorder">The recorder that receives the entries.</param>
    public void EndRun(DeviationRecorder recorder)
    {
        if (_entries.Count == 0)
        {
            return;
        }

        _anydocOrdered = 0;
        _anydocUnordered = 0;
        Build(_anydocEntries, 0, _anydocEntries.Count, 1, parentLost: false);
        int ordered = _entries.Count(static e => e.Ordered);
        int unordered = _entries.Count - ordered;
        _orderedDelta += ordered - _anydocOrdered;
        _unorderedDelta += unordered - _anydocUnordered;
        _entries.Clear();
        _anydocEntries.Clear();
    }

    /// <summary>Reports the totals of the document: the items and the depth that anydoc has more or fewer than DocSight.</summary>
    /// <param name="recorder">The recorder that receives the entry.</param>
    public void EndDocument(DeviationRecorder recorder)
    {
        EndRun(recorder);
        if (_orderedDelta != 0)
        {
            recorder.Structure("MD-LST-05", "list_items_ordered", _orderedDelta);
            _orderedDelta = 0;
        }

        if (_unorderedDelta != 0)
        {
            recorder.Structure("MD-LST-05", "list_items_unordered", _unorderedDelta);
            _unorderedDelta = 0;
        }

        if (_ourMaxDepth != _anydocMaxDepth)
        {
            recorder.Structure("MD-LST-05", "list_max_depth", _ourMaxDepth - _anydocMaxDepth);
            _ourMaxDepth = _anydocMaxDepth;
        }
    }

    // anydoc's build_lists: the entries of the range whose level is at most the lowest level are the items of one list level. The entries
    // between them are deeper, and they form the list below the item before them.
    private void Build(List<Entry> entries, int start, int end, int depth, bool parentLost)
    {
        int lowest = int.MaxValue;
        for (int i = start; i < end; i++)
        {
            lowest = Math.Min(lowest, entries[i].Level);
        }

        bool hasParent = false;
        bool lastLost = false;
        int lastColumns = 0;
        for (int i = start; i < end;)
        {
            if (entries[i].Level <= lowest)
            {
                Count(entries[i].Ordered, depth, parentLost);
                hasParent = true;
                lastLost = parentLost;
                lastColumns = entries[i].LabelColumns;
                i++;
                continue;
            }

            int next = i;
            while (next < end && entries[next].Level > lowest)
            {
                next++;
            }

            if (!hasParent)
            {
                // An empty item hosts the list. It is a bullet item, and nothing is lost below it.
                Count(ordered: false, depth, parentLost);
                hasParent = true;
                lastLost = parentLost;
                lastColumns = 0;
            }

            Build(entries, i, next, depth + 1, lastLost || lastColumns >= LostLabelColumns);
            i = next;
        }
    }

    private void Count(bool ordered, int depth, bool lost)
    {
        if (lost)
        {
            return;
        }

        _anydocMaxDepth = Math.Max(_anydocMaxDepth, depth);
        if (ordered)
        {
            _anydocOrdered++;
        }
        else
        {
            _anydocUnordered++;
        }
    }
}
