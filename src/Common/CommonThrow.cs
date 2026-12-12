namespace Sight.Common;

/// <summary>
/// Exception factories that shared code uses for errors with product-specific wording or
/// exception types. Each consuming assembly implements these partial methods, so XLSight keeps
/// its public exceptions and messages while DocSight supplies its own. Callers write
/// <c>throw CommonThrow.X()</c> so the throw stays visible to flow analysis.
/// </summary>
internal static partial class CommonThrow
{
    /// <summary>Creates the exception for a non-seekable stream passed to a synchronous open method.</summary>
    internal static partial Exception NonSeekableStream();
}
