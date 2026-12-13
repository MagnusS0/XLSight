namespace Sight.Common;

/// <summary>XLSight's implementation of the shared exception factories.</summary>
internal static partial class CommonThrow
{
    internal static partial Exception NonSeekableStream() =>
        new InvalidOperationException(
            "Non-seekable streams require OpenAsync. Use ExcelWorkbook.OpenAsync() instead.");
}
