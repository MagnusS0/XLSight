namespace PptSight.Internal.Xml;

/// <summary>The kind of event that <see cref="OoxmlReader"/> produced.</summary>
internal enum OoxmlEventKind : byte
{
    /// <summary>No event yet, or the part is exhausted.</summary>
    None,

    Start,

    /// <summary>An element ends. See <see cref="OoxmlReader.IsRepaired"/>.</summary>
    End,

    Text,
}
