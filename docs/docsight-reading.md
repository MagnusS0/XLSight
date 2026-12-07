# Reading Word documents with DocSight

DocSight converts a `.docx` file to Markdown in one streaming pass. The Markdown output follows
the [DocSight Markdown output contract](docsight-markdown.md).

> [!NOTE]
> DocSight is in development. This page will describe the reading API, its options such as
> `MaxOutputBytes`, and the typed errors when the public API exists.

## Errors

DocSight reports these conditions as typed errors:

- The file is encrypted.
- The file is not a valid `.docx` package, or a part uses an XML encoding other than UTF-8 or
  UTF-16.
- The file exceeds a reading limit, such as nesting depth, part size, or inflate ratio.

## See also

- [DocSight Markdown output contract](docsight-markdown.md)
