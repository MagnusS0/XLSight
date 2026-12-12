namespace Sight.Common.Xml;

/// <summary>The kind of token that <see cref="XmlLexer.Read"/> produced.</summary>
internal enum XmlTokenKind : byte
{
    /// <summary>No token yet, or the input is exhausted.</summary>
    None,

    /// <summary>A start tag, or an empty-element tag when <see cref="XmlLexer.IsEmptyElement"/> is set.</summary>
    StartElement,

    /// <summary>An end tag.</summary>
    EndElement,

    /// <summary>Character data, possibly one chunk of a longer run. CDATA sections also produce this kind.</summary>
    Text,
}
