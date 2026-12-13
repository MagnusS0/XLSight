using BenchmarkDotNet.Configs;

namespace DocSight.Benchmarks;

/// <summary>The shared configuration: the default columns plus <see cref="XmlThroughputColumn"/>.</summary>
public sealed class ThroughputConfig : ManualConfig
{
    public ThroughputConfig()
    {
        AddColumn(new XmlThroughputColumn());
    }
}
