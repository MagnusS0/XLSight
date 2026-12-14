using PptSight.Internal.Xml;

namespace PptSight.Internal.Slides;

/// <summary>The checks of a slide part that the heading scan and the render pass share.</summary>
internal static class SlidePartChecks
{
    /// <summary>Tests whether the reader stands on the root element of the given PresentationML name.</summary>
    public static bool IsRoot(OoxmlReader reader, ReadOnlySpan<byte> name) =>
        reader.Kind == OoxmlEventKind.Start && reader.Depth == 0 && reader.Namespace == NsClass.P && reader.LocalName.SequenceEqual(name);

    /// <summary>
    /// Reads the part to its end and throws when it is damaged. The lexer does not throw at the end of a cut part or at a DOCTYPE
    /// declaration, which Office Open XML does not allow. A part that ends with elements still open is cut too. The read to the end comes
    /// first, so the answer depends on the file only.
    /// </summary>
    /// <exception cref="PptSightException">The part is damaged (<see cref="PptSightErrorKind.InvalidPackage"/>).</exception>
    public static void ThrowIfDamaged(OoxmlReader reader, string partPath)
    {
        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.Start)
            {
                reader.SkipChildren();
            }
        }

        if (reader.IsTruncated || reader.UnclosedAtEndCount > 0 || reader.HasDocumentTypeDeclaration)
        {
            throw Damaged(partPath);
        }
    }

    public static PptSightException Damaged(string partPath) =>
        new(PptSightErrorKind.InvalidPackage, $"The slide part '{partPath}' is damaged: it ends inside markup or has a DOCTYPE declaration.");
}
