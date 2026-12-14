using BenchmarkDotNet.Running;
using PptSight.Benchmarks;

if (args.Length > 0 && string.Equals(args[0], "--rss", StringComparison.Ordinal))
{
    return RssDriver.Run(args[1..]);
}

if (args.Length > 0 && string.Equals(args[0], "--heading-scan", StringComparison.Ordinal))
{
    return HeadingScanCost.Run(args[1..]);
}

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
return 0;
