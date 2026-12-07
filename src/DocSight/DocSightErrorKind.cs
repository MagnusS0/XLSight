namespace DocSight;

/// <summary>Identifies why DocSight could not read a document. See <see cref="DocSightException.Kind"/>.</summary>
public enum DocSightErrorKind
{
    /// <summary>
    /// The input is not a readable Word (.docx) package. The file is not a zip archive, or it is an
    /// Office Open XML package without a main document part, or a part is damaged or uses an
    /// unsupported text encoding.
    /// </summary>
    InvalidPackage,

    /// <summary>
    /// The input is an Office file that is encrypted or protected with a password. DocSight cannot
    /// decrypt it.
    /// </summary>
    Encrypted,

    /// <summary>
    /// The input is larger or deeper than a DocSight reading limit, for example a part that
    /// inflates to more than the part-size limit or beyond the inflate-ratio limit.
    /// </summary>
    LimitExceeded,

    /// <summary>
    /// DocSight failed because of a defect in DocSight, not because of the document. The
    /// <see cref="System.Exception.InnerException"/> of the <see cref="DocSightException"/> holds the original exception.
    /// Report the document and the inner exception as a DocSight bug. Output written before the error is valid Markdown.
    /// </summary>
    InternalError,
}
