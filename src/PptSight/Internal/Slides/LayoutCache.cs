using System.Text;
using PptSight.Internal.Package;
using PptSight.Internal.Xml;
using Sight.Common.Office;

namespace PptSight.Internal.Slides;

/// <summary>
/// Gives the placeholder table of the layout of a slide. At most <see cref="PptxLimits.MaxLayoutCacheEntries"/> tables stay in memory.
/// When the cache is full it is cleared, and a layout is read again when a later slide needs it. A table is a function of the layout
/// part alone, so the output does not depend on the size of the cache. Re-reads charge the inflate budget.
/// </summary>
/// <remarks>The cache holds one reader for the layout that it reads. It is not thread safe.</remarks>
internal sealed class LayoutCache(PptxPackage package, InflateBudget budget)
{
    private readonly PptxLimits _limits = package.Limits;
    private readonly OoxmlReader _reader = new(package.Limits.MaxElementDepth);
    private readonly Dictionary<string, LayoutPlaceholders> _tables = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the table of the layout of a slide. A layout that is missing or damaged gives an empty table.</summary>
    /// <param name="slidePart">The part name of the slide.</param>
    /// <returns>The table.</returns>
    /// <exception cref="PptSightException">The relationships or the layout pass a limit.</exception>
    public LayoutPlaceholders Load(string slidePart)
    {
        RelationshipTable relationships = package.ReadRelationships(slidePart, budget);
        if (!relationships.TryGetFirst(RelationshipKind.SlideLayout, internalOnly: true, out Relationship relationship)
            || PartPath.Resolve(slidePart, Encoding.UTF8.GetString(relationship.Target)) is not { } layoutPath)
        {
            return LayoutPlaceholders.Empty;
        }

        if (_tables.TryGetValue(layoutPath, out LayoutPlaceholders? cached))
        {
            return cached;
        }

        LayoutPlaceholders table = ReadLayout(layoutPath);
        if (_tables.Count >= _limits.MaxLayoutCacheEntries)
        {
            _tables.Clear();
        }

        _tables[layoutPath] = table;
        return table;
    }

    private LayoutPlaceholders ReadLayout(string layoutPath)
    {
        int entryIndex = package.IndexOfEntry(layoutPath);
        if (entryIndex < 0)
        {
            return LayoutPlaceholders.Empty;
        }

        try
        {
            using XmlPart part = package.OpenEntry(entryIndex, _limits.MaxSlidePartBytes, budget);
            _reader.Rebind(part);
            if (!_reader.Read() || _reader.Kind != OoxmlEventKind.Start || _reader.Depth != 0
                || _reader.Namespace != NsClass.P || !_reader.LocalName.SequenceEqual("sldLayout"u8))
            {
                return LayoutPlaceholders.Empty;
            }

            var entries = new List<LayoutPlaceholders.Entry>();
            var walker = new ShapeTreeWalker(_reader, ShapePolicy.KeepAll, ShapeNeeds.None, _limits.MaxGroupDepth);
            while (walker.Read() is var walkEvent && walkEvent != WalkEvent.End)
            {
                if (walkEvent != WalkEvent.ShapeStart)
                {
                    continue;
                }

                ShapeHeader header = walker.Header;
                if (header.Kind == ShapeKind.Shape && header.IsPlaceholder && entries.Count < _limits.MaxLayoutPlaceholders)
                {
                    entries.Add(new LayoutPlaceholders.Entry(header.HasIndex, header.Index, header.Type));
                }

                walker.SkipContent();
            }

            return entries.Count == 0 ? LayoutPlaceholders.Empty : new LayoutPlaceholders([.. entries]);
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            // A damaged layout only leaves its placeholders without a type, so the slide keeps its heading and its other content.
            return LayoutPlaceholders.Empty;
        }
    }
}
