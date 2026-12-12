namespace DocSight;

/// <summary>Identifies why DocSight could not read a document. See <see cref="DocSightException.Kind"/>.</summary>
public enum DocSightErrorKind
{
    /// <summary>
    /// The input is not a readable Word package. The file is not a zip archive, the package has no main
    /// document part, the root element of the main part is not a Word <c>document</c>, the main part is damaged, or the
    /// main part uses a text encoding other than UTF-8 or UTF-16.
    /// </summary>
    InvalidPackage,

    /// <summary>
    /// The input is an Office file that is encrypted or protected with a password. DocSight cannot
    /// decrypt it.
    /// </summary>
    Encrypted,

    /// <summary>
    /// The input passes a DocSight reading limit: a part is too large or inflates too much, elements nest too deep,
    /// more than 256 namespace prefixes are in scope, text boxes nest deeper than eight levels, too many fields are open,
    /// the package has too many zip entries, the numbering part is too large, or
    /// <see cref="DocxMarkdown.ConvertAsync(Stream, Stream, DocxMarkdownOptions?, CancellationToken)"/> gets a stream
    /// that cannot seek and is larger than 64 MiB. See
    /// <see href="https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-converting.md#errors">Errors</see>.
    /// </summary>
    LimitExceeded,

    /// <summary>
    /// DocSight failed because of a defect in DocSight, not because of the document. The
    /// <see cref="System.Exception.InnerException"/> of the <see cref="DocSightException"/> holds the original exception.
    /// Report the document and the inner exception as a DocSight bug. Output written before the error is valid Markdown.
    /// </summary>
    InternalError,
}
