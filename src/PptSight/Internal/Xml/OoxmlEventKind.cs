namespace PptSight.Internal.Xml;

internal enum OoxmlEventKind : byte
{
    None,

    Start,

    /// <summary>An element ends. See <see cref="OoxmlReader.IsRepaired"/>.</summary>
    End,

    Text,
}
