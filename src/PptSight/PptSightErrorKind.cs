namespace PptSight;

/// <summary>Identifies why PptSight could not read a presentation. See <see cref="PptSightException.Kind"/>.</summary>
public enum PptSightErrorKind
{
    /// <summary>
    /// The input is not a readable PowerPoint package. The file is not a zip archive, the package has no
    /// presentation part, the root element of the presentation part is not a PresentationML <c>presentation</c>,
    /// or the presentation part is damaged.
    /// </summary>
    InvalidPackage,

    /// <summary>
    /// The input is an Office file that is encrypted or protected with a password. PptSight cannot
    /// decrypt it.
    /// </summary>
    Encrypted,

    /// <summary>
    /// The input passes a PptSight reading limit, such as the size of a part, the inflate ratio, the
    /// nesting depth, or the number of zip entries.
    /// </summary>
    LimitExceeded,

    /// <summary>
    /// PptSight failed because of a defect in PptSight, not because of the presentation. The
    /// <see cref="System.Exception.InnerException"/> of the <see cref="PptSightException"/> holds the original exception.
    /// Report the presentation and the inner exception as a PptSight bug. Output written before the error is valid Markdown.
    /// </summary>
    InternalError,
}
