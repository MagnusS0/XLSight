# XLSight

[![NuGet](https://img.shields.io/nuget/v/XLSight)](https://www.nuget.org/packages/XLSight/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](https://github.com/MagnusS0/XLSight/blob/master/LICENSE)

XLSight is a fast, dependency-free Excel reader for .NET 10. It streams `.xlsx`, `.xlsm`, and
`.xlsb` files row by row and analyzes their structure without loading the workbook into memory.
Its Layout and Query packages let a program or an AI agent explore a workbook it has never seen
and get back only the answer it needs.

- Reads the NYC 311 workbook with one million rows in **2.92 s** with **164 MiB** peak memory (RSS): **2.71×** faster than [`calamine`](https://github.com/tafia/calamine), **5.92×** faster than [`ExcelDataReader`](https://github.com/ExcelDataReader/ExcelDataReader), and **7.09×** faster than [`MiniExcel`](https://github.com/mini-software/MiniExcel). See [Performance](https://github.com/MagnusS0/XLSight/blob/master/docs/performance.md).
- Stops as soon as the caller has read the rows it needs, so sample reads are fast and allocate little.
- Analyzes workbook structure (tables, used ranges, column profiles, formula dependencies, VBA metadata) without loading cell data.
- Uses only the .NET 10 base class library, and supports Native AOT and trimming.

> **Scope:** XLSight reads Open XML and binary workbooks. It can inspect VBA metadata without
> running macros. It does not write workbooks, and it does not support legacy `.xls` or `.csv` files.

This repository also contains [DocSight](https://github.com/MagnusS0/XLSight/tree/master/src/DocSight),
a streaming Word (`.docx`) to Markdown converter, and
[PptSight](https://github.com/MagnusS0/XLSight/tree/master/src/PptSight), a streaming PowerPoint (`.pptx`) to Markdown converter.

## Installation

```bash
dotnet add package XLSight
```

The packages target .NET 10, so they work in .NET 10 and later projects. They cannot be used from
.NET 8 or 9 projects.

## Quick start

```csharp
using XLSight;
using XLSight.Analysis;

using var workbook = ExcelWorkbook.Open("report.xlsx");
Console.WriteLine(string.Join(", ", workbook.SheetNames));

// Read one cell
ExcelCellValue cell = workbook.ReadCell("Sheet1", "B2");

// Read a range
RangeResult range = workbook.ReadRange("Sheet1", "A1:D10");
foreach (ExcelRow row in range.Rows)
{
    Console.WriteLine(string.Join("\t", row));
}

// Stream a large sheet one row at a time
foreach (ExcelRow row in workbook.StreamSheet("Sheet1"))
{
    if (row.GetCell(1).TryGetText(out string? name))
        Console.WriteLine($"{row.RowIndex}: {name}");
}

// Analyze structure without reading cell data
WorkbookInfo info = workbook.Analyze();
foreach (var sheet in info.Sheets)
    Console.WriteLine($"{sheet.SheetName}: {sheet.UsedRange}");
```

The open, read, stream, and analysis methods have async variants, such as `OpenAsync`,
`ReadRangeAsync`, `StreamSheetAsync`, and `AnalyzeAsync`.

### Ask a question with XLSight.Query

`XLSight.Query` filters, groups, and aggregates a range in one pass and returns only the result.
With the `workbook` from the example above:

```csharp
using XLSight.Query;

QueryResult result = workbook.ExecuteQuery("""
    FROM "Sheet1"!A6:F2410 HEADER ROW 6
    SELECT SUM(NetSales), COUNT()
    WHERE Region = 'EMEA'
    GROUP BY Month
    """);
```

## Packages

| Package | Purpose | Docs |
|---|---|---|
| [XLSight](https://www.nuget.org/packages/XLSight/) | Read cells, ranges, and rows; analyze workbook structure. | [Reading](https://github.com/MagnusS0/XLSight/blob/master/docs/reading.md), [Analysis](https://github.com/MagnusS0/XLSight/blob/master/docs/analysis.md) |
| [XLSight.Layout](https://www.nuget.org/packages/XLSight.Layout/) | Infer label axes, data blocks, and table groups in unknown worksheets. | [README](https://github.com/MagnusS0/XLSight/tree/master/src/XLSight.Layout) |
| [XLSight.Query](https://www.nuget.org/packages/XLSight.Query/) | Filter, group, aggregate, and order worksheet data in one streaming pass, from .NET code or a text query language. | [README](https://github.com/MagnusS0/XLSight/tree/master/src/XLSight.Query) |
| [DocSight](https://www.nuget.org/packages/DocSight/) | Convert `.docx`, `.docm`, and `.dotx` files to Markdown in one streaming pass. | [README](https://github.com/MagnusS0/XLSight/tree/master/src/DocSight), [Converting](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md), [Output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-markdown.md) |
| [PptSight](https://www.nuget.org/packages/PptSight/) | Convert `.pptx`, `.pptm`, `.potx`, `.potm`, `.ppsx`, and `.ppsm` files to Markdown in one streaming pass, with bounded memory and Native AOT support, for AI agents and search. It does not depend on the Excel packages. `dotnet add package PptSight`. | [README](https://github.com/MagnusS0/XLSight/tree/master/src/PptSight), [Converting](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md), [Output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-markdown.md) |

### How the packages fit together

The packages let a program, or an AI agent, work through a workbook it has never seen without
loading it all at once. Each step returns a small result:

1. **Analyze** (`XLSight`): list sheets, used ranges, tables, and column profiles without
   reading cell data. A host can turn this into a short summary for an LLM.
2. **Layout** (`XLSight.Layout`): for the sheets that matter, find label axes, data blocks, and
   table groups.
3. **Query** (`XLSight.Query`): filter, group, and aggregate the chosen ranges in one streaming
   pass, so only the answer comes back. When layout inference does not fit a sheet, read the
   header rows first and then query or read a narrow range directly.

See [Use with AI agents](https://github.com/MagnusS0/XLSight/tree/master/src/XLSight.Query#use-with-ai-agents)
for a tool example.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/MagnusS0/XLSight/master/docs/images/agent-workflow-dark.png">
  <img src="https://raw.githubusercontent.com/MagnusS0/XLSight/master/docs/images/agent-workflow.png" alt="How an agent reads an unknown workbook with XLSight: Analyze to orient, AnalyzeLayout to locate the table, ReadRange to peek at a few rows, and ExecuteQuery to ask a grouped question">
</picture>

## Documentation

| Topic | Page |
|---|---|
| Opening workbooks, reading cells and ranges, streaming, cell values, exceptions | [Reading workbooks](https://github.com/MagnusS0/XLSight/blob/master/docs/reading.md) |
| Analysis levels, column profiles, VBA, validations, links, formula dependencies | [Analyzing workbooks](https://github.com/MagnusS0/XLSight/blob/master/docs/analysis.md) |
| File-backed vs stream-backed workbooks and concurrency | [Workbook backing and concurrency](https://github.com/MagnusS0/XLSight/blob/master/docs/concurrency.md) |
| Benchmarks, methodology, and how XLSight reduces work | [Performance](https://github.com/MagnusS0/XLSight/blob/master/docs/performance.md) |
| Converting Word documents, options, results, and errors | [Converting Word documents](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md) |
| The Markdown that DocSight writes, with stable rule ids | [Output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-markdown.md) |
| DocSight memory bounds, throughput, and how to measure them | [DocSight performance](https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-performance.md) |
| Converting PowerPoint presentations, options, results, and errors | [Converting PowerPoint presentations](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md) |
| The Markdown that PptSight writes, with stable rule ids | [Output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-markdown.md) |
| PptSight memory bounds, throughput, and how to measure them | [PptSight performance](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-performance.md) |

## License

[MIT](https://github.com/MagnusS0/XLSight/blob/master/LICENSE)
