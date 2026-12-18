namespace PptSight.Internal.Xml;

internal enum OoxmlEventKind : byte
{
    None,

    Start,

    /// <summary>An element ends. See <see cref="OoxmlReader.IsRepaired"/>.</summary>
    End,

    /// <summary>A chunk of raw character data. Adjacent chunks belong to one run of text.</summary>
    Text,
}
