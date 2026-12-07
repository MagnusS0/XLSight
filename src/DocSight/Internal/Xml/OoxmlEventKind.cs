namespace DocSight.Internal.Xml;

/// <summary>The kind of event that <see cref="OoxmlReader"/> produced.</summary>
internal enum OoxmlEventKind : byte
{
    /// <summary>No event yet, or the part is exhausted.</summary>
    None,

    /// <summary>An element starts.</summary>
    Start,

    /// <summary>An element ends. See <see cref="OoxmlReader.IsRepaired"/>.</summary>
    End,

    /// <summary>A chunk of raw character data. Adjacent chunks belong to one run of text.</summary>
    Text,
}
