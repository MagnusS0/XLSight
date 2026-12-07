# DocSight

Streaming Word (.docx) to Markdown converter for .NET 10.

DocSight is under development and has no public API yet. The planned output format is described
in `docs/docsight-markdown.md` in the repository.

## Errors

DocSight reports a document it cannot read with `DocSightException`. Its `Kind` property tells
the causes apart:

| `DocSightErrorKind` | Meaning |
|---------------------|---------|
| `InvalidPackage` | The input is not a readable Word package: not a zip archive, no main document part, a root element that is not a Word `document`, a damaged part, or a part with an encoding other than UTF-8 or UTF-16. |
| `Encrypted` | The file is encrypted or password-protected. DocSight cannot decrypt it. |
| `LimitExceeded` | A part is larger than the part-size limit (128 MiB for the main part, 32 MiB for others), or it inflates by more than 512 times its compressed size. |

Argument errors and I/O errors on your own stream or file use the usual .NET exceptions.
