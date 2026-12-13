using System.Globalization;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Parameters;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;

namespace DocSight.Benchmarks;

/// <summary>Adds an "XML MB/s" column: size of <c>word/document.xml</c> divided by the mean time.</summary>
public sealed class XmlThroughputColumn : IColumn
{
    public string Id => nameof(XmlThroughputColumn);

    public string ColumnName => "XML MB/s";

    public bool AlwaysShow => true;

    public ColumnCategory Category => ColumnCategory.Custom;

    public int PriorityInCategory => 0;

    public bool IsNumeric => true;

    public UnitType UnitType => UnitType.Dimensionless;

    public string Legend => "Uncompressed word/document.xml bytes per second at the mean time";

    public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;

    public bool IsAvailable(Summary summary) => true;

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase) =>
        GetValue(summary, benchmarkCase, SummaryStyle.Default);

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style)
    {
        BenchmarkReport? report = summary[benchmarkCase];
        if (report?.ResultStatistics is null)
        {
            return "-";
        }

        foreach (ParameterInstance parameter in benchmarkCase.Parameters.Items)
        {
            if (parameter.Value is DocFixture fixture)
            {
                return (fixture.XmlBytes / 1e6 / (report.ResultStatistics.Mean / 1e9)).ToString("F0", CultureInfo.InvariantCulture);
            }
        }

        return "-";
    }
}
