namespace Sight.Common.Charts;

/// <summary>What an open series of a chart is. <see cref="ChartReader"/> decides it from the parts of the series, not from their order.</summary>
internal enum SeriesKind
{
    /// <summary>No category, value or scatter part has started. The name, if it came, waits in <see cref="ChartBuffer.PendingName"/>.</summary>
    Undetermined,

    /// <summary>The series has categories or values, or ends without any part: it has a column of the category table. Its scatter parts are not read.</summary>
    Category,

    /// <summary>The series has scatter parts and no category or value part so far. A category or value part that follows makes it a <see cref="Category"/> series. Its name is charged to its scatter slot when both are known; a copy waits in <see cref="ChartBuffer.PendingName"/> so a category part can still take it.</summary>
    Scatter,
}
