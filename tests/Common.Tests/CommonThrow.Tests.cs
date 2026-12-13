namespace Sight.Common;

/// <summary>Test implementation of the shared exception factories.</summary>
internal static partial class CommonThrow
{
    internal static partial Exception NonSeekableStream() =>
        new InvalidOperationException("Non-seekable stream.");
}
