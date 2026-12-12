using System.Collections.Concurrent;
using System.Text;
using Sight.Common.Packaging;
using XLSight.Internal.Packaging;
using XLSight.Internal.Parsing;
using XLSight.Internal.Readers.Xlsx;
using XLSight.Internal.Vba;
using XLSight.Analysis;

namespace XLSight.Internal.Analysis;

internal static class AnalyzerMetadataReader
{
    private const string TableRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/table";
    private const string DrawingRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing";
    private const string PivotTableRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/pivotTable";
    private const string CommentsRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/comments";
    private const string PivotCacheDefinitionRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/pivotCacheDefinition";

    private static ReadOnlySpan<byte> TagTable => "table"u8;
    private static ReadOnlySpan<byte> TagTableColumn => "tableColumn"u8;
    private static ReadOnlySpan<byte> TagPivotTableDefinition => "pivotTableDefinition"u8;
    private static ReadOnlySpan<byte> TagLocation => "location"u8;
    private static ReadOnlySpan<byte> TagWorksheetSource => "worksheetSource"u8;
    private static ReadOnlySpan<byte> TagComment => "comment"u8;

    private static ReadOnlySpan<byte> RefAttr => "ref="u8;
    private static ReadOnlySpan<byte> NameAttr => "name="u8;
    private static ReadOnlySpan<byte> DisplayNameAttr => "displayName="u8;
    private static ReadOnlySpan<byte> CacheIdAttr => "cacheId="u8;
    private static ReadOnlySpan<byte> SheetAttr => "sheet="u8;

    public static AnalyzerMetadata Read(
        OpcPackage package,
        WorkbookMetadata metadata,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(metadata);

        var allTables = new List<TableInfo>();
        var allPivotTables = new List<PivotTableInfo>();
        var allCharts = new List<ChartInfo>();
        var sheetsByPath = new Dictionary<string, SheetExactMetadata>(StringComparer.OrdinalIgnoreCase);

        foreach (var sheet in metadata.Sheets)
        {
            ct.ThrowIfCancellationRequested();
            AddSheetMetadata(package, sheet, sheetsByPath, allTables, allPivotTables, allCharts, ct);
        }

        return new AnalyzerMetadata
        {
            WorkbookExact = BuildWorkbookExact(
                package, metadata, allTables, allPivotTables, allCharts, ct),
            SheetsByPath = sheetsByPath,
        };
    }

    private static List<TableInfo> ReadTables(
        OpcPackage package,
        string sheetName,
        string[] tablePaths,
        CancellationToken ct)
    {
        var tables = new List<TableInfo>(tablePaths.Length);
        foreach (string tablePath in tablePaths)
        {
            ct.ThrowIfCancellationRequested();
            using var stream = package.TryOpenEntryBuffered(tablePath);
            if (stream is null)
            {
                continue;
            }

            using var buf = new ScanBuffer(stream);
            string? name = null;
            ExcelRange? range = null;
            var columns = new List<string>();

            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var span = buf.Span;
                if (!TryAdvanceTableTag(buf, span, ref name, ref range, columns))
                {
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(name) || range is null)
            {
                continue;
            }

            tables.Add(new TableInfo
            {
                Name = name,
                Sheet = sheetName,
                Range = range.Value,
                ColumnNames = columns,
            });
        }

        return tables;
    }

    private static List<PivotTableInfo> ReadPivots(
        OpcPackage package,
        string sheetName,
        string[] pivotPaths,
        CancellationToken ct)
    {
        var pivots = new List<PivotTableInfo>(pivotPaths.Length);
        foreach (string pivotPath in pivotPaths)
        {
            ct.ThrowIfCancellationRequested();
            using var stream = package.TryOpenEntryBuffered(pivotPath);
            if (stream is null)
            {
                continue;
            }

            using var buf = new ScanBuffer(stream);
            string? name = null;
            string? cacheId = null;
            ExcelRange? range = null;

            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var span = buf.Span;
                if (!TryAdvancePivotTag(buf, span, ref name, ref cacheId, ref range))
                {
                    break;
                }
            }

            pivots.Add(new PivotTableInfo
            {
                Name = name ?? Path.GetFileNameWithoutExtension(pivotPath),
                Sheet = sheetName,
                Range = range,
                SourceReference = ReadPivotSource(package, pivotPath, ct) ?? cacheId,
            });
        }

        return pivots;
    }

    private static string? ReadPivotSource(
        OpcPackage package,
        string pivotPath,
        CancellationToken ct)
    {
        IReadOnlyList<PackageRelationshipReader.RelationshipInfo> rels =
            ReadRelationships(package, pivotPath, ct);
        var cacheRel = rels.FirstOrDefault(rel => string.Equals(rel.Type, PivotCacheDefinitionRelationshipType, StringComparison.Ordinal));
        if (cacheRel is null)
        {
            return null;
        }

        using var stream = package.TryOpenEntryBuffered(cacheRel.Target);
        if (stream is null)
        {
            return null;
        }

        using var buf = new ScanBuffer(stream);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var span = buf.Span;
            var status = XmlByteReader.TryFindStartTag(span, TagWorksheetSource, out var match, out int partialIndex);
            if (status == TagSearchResult.NotFound)
            {
                if (!XmlByteReader.RefillKeepingTagStart(buf, span, partialIndex))
                {
                    break;
                }

                continue;
            }

            if (status == TagSearchResult.NeedMoreData)
            {
                buf.Advance(match.Start);
                if (!buf.Refill())
                {
                    break;
                }

                continue;
            }

            var attrs = span.Slice(match.AfterName, match.EndExclusive - match.AfterName);
            string? sheet = TryGetUtf8Attribute(attrs, SheetAttr);
            string? reference = TryGetUtf8Attribute(attrs, RefAttr);
            if (!string.IsNullOrWhiteSpace(sheet) && !string.IsNullOrWhiteSpace(reference))
            {
                return $"{sheet}!{reference}";
            }

            buf.Advance(match.EndExclusive);
        }

        return null;
    }

    private static int ReadCommentCount(
        OpcPackage package,
        string? commentsPath,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(commentsPath))
        {
            return 0;
        }

        using var stream = package.TryOpenEntryBuffered(commentsPath);
        if (stream is null)
        {
            return 0;
        }

        int count = 0;
        using var buf = new ScanBuffer(stream);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var span = buf.Span;
            var status = XmlByteReader.TryFindStartTag(span, TagComment, out var match, out int partialIndex);
            if (status == TagSearchResult.NotFound)
            {
                if (!XmlByteReader.RefillKeepingTagStart(buf, span, partialIndex))
                {
                    break;
                }

                continue;
            }

            if (status == TagSearchResult.NeedMoreData)
            {
                buf.Advance(match.Start);
                if (!buf.Refill())
                {
                    break;
                }

                continue;
            }

            count++;
            buf.Advance(match.EndExclusive);
        }

        return count;
    }

    internal static IReadOnlyList<PackageRelationshipReader.RelationshipInfo> ReadRelationships(
        OpcPackage package,
        string ownerPath,
        CancellationToken ct = default)
    {
        string relPath = OpcPackage.BuildRelationshipsPath(ownerPath);
        using var relStream = package.TryOpenEntryBuffered(relPath);
        if (relStream is null)
        {
            return [];
        }

        return [.. PackageRelationshipReader.Read(relStream, ownerPath, ct).Values];
    }

    private static string? TryGetUtf8Attribute(ReadOnlySpan<byte> attrBytes, ReadOnlySpan<byte> attrName)
        => CellAttributeParser.TryGetAttributeValue(attrBytes, attrName, out var valueBytes)
            ? Encoding.UTF8.GetString(valueBytes)
            : null;

    private static ExcelRange? TryParseRangeFromAttribute(ReadOnlySpan<byte> attrBytes)
    {
        if (!CellAttributeParser.TryGetAttributeValue(attrBytes, RefAttr, out var refBytes)) { return null; }
        Span<char> charBuf = stackalloc char[Math.Min(64, refBytes.Length)];
        if (refBytes.Length > charBuf.Length)
        {
            return AddressParser.TryParse(Encoding.UTF8.GetString(refBytes).AsSpan(), out ExcelRange range)
                ? range : null;
        }

        int chars = Encoding.UTF8.GetChars(refBytes, charBuf);
        return AddressParser.TryParse(charBuf[..chars], out ExcelRange parsed) ? parsed : null;
    }

    private static WorkbookAnalysisExact BuildWorkbookExact(
        OpcPackage package,
        WorkbookMetadata metadata,
        List<TableInfo> allTables,
        List<PivotTableInfo> allPivotTables,
        List<ChartInfo> allCharts,
        CancellationToken ct)
    {
        var warnings = new List<AnalysisWarning>();
        VbaProjectInfo? vbaProject = ReadVbaProject(package, metadata, warnings);

        return new WorkbookAnalysisExact
        {
            NamedRanges = metadata.NamedRanges
                .Select(nr => new NamedRange
                {
                    Name = nr.Name,
                    Sheet = nr.ScopeSheetName,
                    Reference = nr.Reference,
                })
                .ToArray(),
            Tables = allTables,
            PivotTables = allPivotTables,
            Charts = allCharts,
            ExternalLinks = ExternalLinkMetadataReader.Read(package, "xl/workbook.xml", ct),
            HasMacros = metadata.HasMacros,
            VbaProject = vbaProject,
            IsDate1904 = metadata.UsesDate1904,
            Warnings = warnings,
        };
    }

    private static VbaProjectInfo? ReadVbaProject(
        OpcPackage package,
        WorkbookMetadata metadata,
        List<AnalysisWarning> warnings)
    {
        if (!metadata.HasMacros)
        {
            return null;
        }

        try
        {
            using var stream = package.TryOpenEntryBuffered("xl/vbaProject.bin");
            return stream is null ? null : VbaProjectParser.Parse(stream);
        }
        catch (Exception ex) when (ex is VbaProjectParseException or IOException or InvalidDataException or ArgumentException or ArithmeticException)
        {
            AddVbaWarning(warnings, ex.Message);
            return null;
        }
    }

    private static void AddVbaWarning(List<AnalysisWarning> warnings, string message)
    {
        warnings.Add(new AnalysisWarning
        {
            Code = "vba.parse.failed",
            Message = $"VBA project metadata could not be parsed: {message}",
        });
    }

    private static void AddSheetMetadata(
        OpcPackage package,
        WorkbookMetadata.WorkbookSheetInfo sheet,
        Dictionary<string, SheetExactMetadata> sheetsByPath,
        List<TableInfo> allTables,
        List<PivotTableInfo> allPivotTables,
        List<ChartInfo> allCharts,
        CancellationToken ct)
    {
        var (meta, tables, pivots, charts) = GatherSheetSecondaryFiles(package, sheet, ct);
        sheetsByPath[sheet.Path] = meta;
        allTables.AddRange(tables);
        allPivotTables.AddRange(pivots);
        allCharts.AddRange(charts);
    }

    private static (SheetExactMetadata Meta, List<TableInfo> Tables, List<PivotTableInfo> Pivots, List<ChartInfo> Charts)
        GatherSheetSecondaryFiles(
            OpcPackage package,
            WorkbookMetadata.WorkbookSheetInfo sheet,
            CancellationToken ct)
    {
        // Only reads secondary files; dimension/CF/DV/hyperlinks come from AnalysisSink.
        IReadOnlyList<PackageRelationshipReader.RelationshipInfo> rels =
            ReadRelationships(package, sheet.Path, ct);

        string? commentsPath = rels.FirstOrDefault(rel => string.Equals(rel.Type, CommentsRelationshipType, StringComparison.Ordinal))?.Target;
        string[] drawingPaths = rels.Where(rel => string.Equals(rel.Type, DrawingRelationshipType, StringComparison.Ordinal))
                                    .Select(rel => rel.Target).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string[] tablePaths = rels.Where(rel => string.Equals(rel.Type, TableRelationshipType, StringComparison.Ordinal))
                                  .Select(rel => rel.Target).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string[] pivotPaths = rels.Where(rel => string.Equals(rel.Type, PivotTableRelationshipType, StringComparison.Ordinal))
                                  .Select(rel => rel.Target).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        List<TableInfo> tables = ReadTables(package, sheet.Name, tablePaths, ct);
        List<PivotTableInfo> pivots = ReadPivots(package, sheet.Name, pivotPaths, ct);
        List<ChartInfo> charts = ChartMetadataReader.ReadCharts(package, sheet.Name, drawingPaths, ct);
        int commentCount = ReadCommentCount(package, commentsPath, ct);

        return (new SheetExactMetadata
        {
            Exact = new SheetAnalysisExact
            {
                DeclaredDimension = null,
                MergedRegions = [],
                ConditionalFormattingCount = 0,
                DataValidationCount = 0,
                DataValidations = [],
                HyperlinkCount = 0,
                Tables = tables,
                PivotTables = pivots,
                Charts = charts,
                CommentCount = commentCount,
                DrawingCount = drawingPaths.Length,
            },
        }, tables, pivots, charts);
    }

    internal static AnalyzerMetadata ReadParallel(
        OpcPackage package,
        WorkbookMetadata metadata,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(metadata);

        if (metadata.Sheets.Count <= 1)
        {
            return Read(package, metadata, ct);
        }

        var allTables = new ConcurrentBag<(int Order, TableInfo Info)>();
        var allPivotTables = new ConcurrentBag<(int Order, PivotTableInfo Info)>();
        var allCharts = new ConcurrentBag<(int Order, ChartInfo Info)>();
        var sheetsByPath = new ConcurrentDictionary<string, SheetExactMetadata>(StringComparer.OrdinalIgnoreCase);

        int dop = Math.Min(4, metadata.Sheets.Count);
        Parallel.ForEach(
            metadata.Sheets.Select((s, i) => (Sheet: s, Order: i)),
            new ParallelOptions { MaxDegreeOfParallelism = dop, CancellationToken = ct },
            item =>
            {
                var (meta, tables, pivots, charts) =
                    GatherSheetSecondaryFiles(package, item.Sheet, ct);
                sheetsByPath[item.Sheet.Path] = meta;
                foreach (var t in tables) { allTables.Add((item.Order, t)); }
                foreach (var p in pivots) { allPivotTables.Add((item.Order, p)); }
                foreach (var c in charts) { allCharts.Add((item.Order, c)); }
            });

        return new AnalyzerMetadata
        {
            WorkbookExact = BuildWorkbookExact(
                package,
                metadata,
                allTables.OrderBy(x => x.Order).Select(x => x.Info).ToList(),
                allPivotTables.OrderBy(x => x.Order).Select(x => x.Info).ToList(),
                allCharts.OrderBy(x => x.Order).Select(x => x.Info).ToList(),
                ct),
            SheetsByPath = sheetsByPath,
        };
    }

    private static bool TryAdvanceTableTag(
        ScanBuffer buf,
        ReadOnlySpan<byte> span,
        ref string? name,
        ref ExcelRange? range,
        List<string> columns)
    {
        var tableStatus = XmlByteReader.TryFindStartTag(span, TagTable, out var tableMatch, out int tablePartial);
        var columnStatus = XmlByteReader.TryFindStartTag(span, TagTableColumn, out var columnMatch, out int columnPartial);

        bool tableFound = tableStatus == TagSearchResult.Found;
        bool columnFound = columnStatus == TagSearchResult.Found;
        if (!tableFound && !columnFound)
        {
            return XmlByteReader.RefillKeepingTagStart(buf, span, XmlByteReader.MaxPartial(tablePartial, columnPartial));
        }

        if ((tableStatus == TagSearchResult.NeedMoreData && !columnFound) ||
            (columnStatus == TagSearchResult.NeedMoreData && !tableFound))
        {
            int start = tableStatus == TagSearchResult.NeedMoreData ? tableMatch.Start : columnMatch.Start;
            buf.Advance(start);
            return buf.Refill();
        }

        if ((tableFound ? tableMatch.Start : int.MaxValue) < (columnFound ? columnMatch.Start : int.MaxValue))
        {
            var attrs = span.Slice(tableMatch.AfterName, tableMatch.EndExclusive - tableMatch.AfterName);
            name = TryGetUtf8Attribute(attrs, DisplayNameAttr) ?? TryGetUtf8Attribute(attrs, NameAttr);
            range = TryParseRangeFromAttribute(attrs);
            buf.Advance(tableMatch.EndExclusive);
            return true;
        }

        var columnAttrs = span.Slice(columnMatch.AfterName, columnMatch.EndExclusive - columnMatch.AfterName);
        string? columnName = TryGetUtf8Attribute(columnAttrs, NameAttr);
        if (!string.IsNullOrWhiteSpace(columnName))
        {
            columns.Add(columnName);
        }

        buf.Advance(columnMatch.EndExclusive);
        return true;
    }

    private static bool TryAdvancePivotTag(
        ScanBuffer buf,
        ReadOnlySpan<byte> span,
        ref string? name,
        ref string? cacheId,
        ref ExcelRange? range)
    {
        var pivotStatus = XmlByteReader.TryFindStartTag(span, TagPivotTableDefinition, out var pivotMatch, out int pivotPartial);
        var locationStatus = XmlByteReader.TryFindStartTag(span, TagLocation, out var locationMatch, out int locationPartial);

        bool pivotFound = pivotStatus == TagSearchResult.Found;
        bool locationFound = locationStatus == TagSearchResult.Found;
        if (!pivotFound && !locationFound)
        {
            return XmlByteReader.RefillKeepingTagStart(buf, span, XmlByteReader.MaxPartial(pivotPartial, locationPartial));
        }

        int pivotPos = pivotFound ? pivotMatch.Start : int.MaxValue;
        int locationPos = locationFound ? locationMatch.Start : int.MaxValue;
        if (pivotPos < locationPos)
        {
            var attrs = span.Slice(pivotMatch.AfterName, pivotMatch.EndExclusive - pivotMatch.AfterName);
            name = TryGetUtf8Attribute(attrs, NameAttr);
            cacheId = TryGetUtf8Attribute(attrs, CacheIdAttr);
            buf.Advance(pivotMatch.EndExclusive);
            return true;
        }

        var locationAttrs = span.Slice(locationMatch.AfterName, locationMatch.EndExclusive - locationMatch.AfterName);
        range = TryParseRangeFromAttribute(locationAttrs);
        buf.Advance(locationMatch.EndExclusive);
        return true;
    }

}
