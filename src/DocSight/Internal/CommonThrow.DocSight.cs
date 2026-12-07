namespace Sight.Common;

/// <summary>DocSight's implementation of the shared exception factories.</summary>
internal static partial class CommonThrow
{
    internal static partial Exception NonSeekableStream() =>
        new InvalidOperationException(
            "Non-seekable streams are not supported by this synchronous method. Use the asynchronous overload instead.");
}
