namespace PptSight;

/// <summary>
/// The exception that PptSight throws when it cannot read a presentation because of the presentation's
/// content. Check <see cref="Kind"/> to tell the causes apart.
/// </summary>
/// <remarks>
/// Argument errors and I/O errors on the caller's stream or file use the usual .NET exception
/// types, not this one. So does an exception that the caller's output writer throws, and an
/// <see cref="OperationCanceledException"/> from a canceled token. Any other exception that a
/// conversion raises is a defect in PptSight. PptSight wraps it in this type with the kind
/// <see cref="PptSightErrorKind.InternalError"/> and keeps the original as the inner exception,
/// so a caller that only catches this type never sees an untyped failure from a presentation.
/// </remarks>
public sealed class PptSightException : Exception
{
    /// <summary>Initializes a new instance with the specified kind and message.</summary>
    /// <param name="kind">The cause of the error.</param>
    /// <param name="message">A description of the error.</param>
    public PptSightException(PptSightErrorKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    /// <summary>Initializes a new instance with the specified kind, message and inner exception.</summary>
    /// <param name="kind">The cause of the error.</param>
    /// <param name="message">A description of the error.</param>
    /// <param name="innerException">The exception that caused this exception.</param>
    public PptSightException(PptSightErrorKind kind, string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = kind;
    }

    /// <summary>Gets the cause of the error.</summary>
    public PptSightErrorKind Kind { get; }
}
