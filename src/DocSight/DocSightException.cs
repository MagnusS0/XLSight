namespace DocSight;

/// <summary>
/// The exception that DocSight throws when it cannot read a document because of the document's
/// content. Check <see cref="Kind"/> to tell the causes apart.
/// </summary>
/// <remarks>
/// Argument errors and I/O errors on the caller's stream or file use the usual .NET exception
/// types, not this one. So does an exception that the caller's output writer throws, and an
/// <see cref="OperationCanceledException"/> from a canceled token. Any other exception that a
/// conversion raises is a defect in DocSight. DocSight wraps it in this type with the kind
/// <see cref="DocSightErrorKind.InternalError"/> and keeps the original as the inner exception,
/// so a caller that only catches this type never sees an untyped failure from a document.
/// See <see href="https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md#errors">Errors</see>.
/// </remarks>
public sealed class DocSightException : Exception
{
    /// <summary>Initializes a new instance with the specified kind and message.</summary>
    /// <param name="kind">The cause of the error.</param>
    /// <param name="message">A description of the error.</param>
    public DocSightException(DocSightErrorKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    /// <summary>Initializes a new instance with the specified kind, message and inner exception.</summary>
    /// <param name="kind">The cause of the error.</param>
    /// <param name="message">A description of the error.</param>
    /// <param name="innerException">The exception that caused this exception.</param>
    public DocSightException(DocSightErrorKind kind, string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = kind;
    }

    /// <summary>Gets the cause of the error.</summary>
    public DocSightErrorKind Kind { get; }
}
