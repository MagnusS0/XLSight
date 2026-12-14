namespace PptSight.Internal;

/// <summary>
/// The error contract of <see cref="PptxDocument"/>: an exception that PptSight did not expect is a defect, and reaches the caller as a
/// <see cref="PptSightException"/> of kind <see cref="PptSightErrorKind.InternalError"/> with the original as the inner exception.
/// </summary>
internal static class Defects
{
    /// <summary>Tests whether an exception is a defect, not an error that passes through with its own type.</summary>
    /// <param name="exception">The exception.</param>
    /// <param name="sinkFailure">The exception of the caller's output, if one failed. It passes through, whatever its type.</param>
    /// <returns>
    /// <see langword="false"/> for <see cref="PptSightException"/>, <see cref="OperationCanceledException"/>, <see cref="ObjectDisposedException"/>
    /// (an archive or stream disposed by <see cref="PptxDocument.Dispose"/> while an operation reads it), <see cref="IOException"/>,
    /// <see cref="OutOfMemoryException"/> and <paramref name="sinkFailure"/>; otherwise <see langword="true"/>.
    /// </returns>
    public static bool IsDefect(Exception exception, Exception? sinkFailure) =>
        exception is not (PptSightException or OperationCanceledException or ObjectDisposedException or IOException or OutOfMemoryException)
        && !ReferenceEquals(exception, sinkFailure);

    /// <summary>Wraps a defect.</summary>
    /// <param name="exception">The exception that <see cref="IsDefect"/> accepted.</param>
    /// <param name="activity">What PptSight did, after "while it", such as "converted the document".</param>
    /// <returns>The exception to throw.</returns>
    public static PptSightException Wrap(Exception exception, string activity) =>
        new(
            PptSightErrorKind.InternalError,
            $"PptSight failed unexpectedly ({exception.GetType().Name}) while it {activity}. This is a defect in PptSight, not in the document.",
            exception);
}
