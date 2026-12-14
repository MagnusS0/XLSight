using Sight.Common.Text;
using PptSight.Internal.Package;
using PptSight.Internal.Xml;

namespace PptSight.Internal.Slides;

// The embedded and linked objects of a slide (PS-OBJ-01). A graphic frame holds a p:oleObj, whose payload PptSight never reads: the frame writes its alt text, one line
// that names the program identifier, and then the preview picture of the object as any picture is written.
internal sealed partial class SlideRenderer<TSink>
{
    // The most bytes of the program identifier in the line.
    private const int MaxProgIdBytes = 64;

    // The preview picture has a description of its own: the one of the frame is still needed for the click link at the end of the shape.
    private ShapeDescription? _previewDescription;

    // The line, and then the p:pic inside the object (PS-OBJ-02). The reader stands on the p:oleObj and leaves it at its end.
    private void WriteObject(ref TSink sink)
    {
        WriteObjectLine(ref sink);
        if (_reader.IsEmptyElement)
        {
            return;
        }

        int depth = _reader.Depth;
        bool done = false;
        while (_reader.Read() && !(_reader.Kind == OoxmlEventKind.End && _reader.Depth == depth))
        {
            if (_reader.Kind != OoxmlEventKind.Start)
            {
                continue;
            }

            if (!done && _reader.Depth == depth + 1 && _reader.Namespace == NsClass.P && _reader.LocalName.SequenceEqual("pic"u8))
            {
                done = true;
                WriteObjectPreview(ref sink);
            }
            else
            {
                _reader.SkipChildren();
            }
        }
    }

    // The picture of an object is written by the rules of a picture, with its own alt text. A hidden or decorative picture writes nothing. The reader stands on the p:pic.
    private void WriteObjectPreview(ref TSink sink)
    {
        if (_reader.IsEmptyElement)
        {
            return;
        }

        int depth = _reader.Depth;
        ShapeDescription description = _previewDescription ??= new ShapeDescription(_cleaner, _limits.MaxAltTextBytes);
        var header = new ShapeHeader { Kind = ShapeKind.Picture };
        bool pending = ShapeHeaderReader.Read(_reader, ShapeNeeds.AltText, ref header, description);
        bool found = false;
        while (pending || _reader.Read())
        {
            pending = false;
            if (_reader.Kind == OoxmlEventKind.End && _reader.Depth == depth)
            {
                return;
            }

            if (!found && !header.IsHidden && !header.IsDecorative && _reader.Kind == OoxmlEventKind.Start && _reader.Namespace == NsClass.A && _reader.LocalName.SequenceEqual("blip"u8))
            {
                found = true;
                WritePreviewImage(description, ref sink);
            }
        }
    }

    private void WritePreviewImage(ShapeDescription description, ref TSink sink)
    {
        if (!_reader.TryGetAttribute(NsClass.R, "embed"u8, out ReadOnlySpan<byte> id) && !_reader.TryGetAttribute(NsClass.R, "link"u8, out id))
        {
            return;
        }

        RelationshipTable relationships = _relationships ??= _layouts.Relationships.Get(_slidePath);
        if (TryBuildDestination(relationships, id, isMedia: false, out int length))
        {
            sink.Image(description.Alt, _destination.AsSpan(0, length));
        }
    }

    private void WriteObjectLine(ref TSink sink)
    {
        FlushAltText(ref sink);
        Span<byte> id = stackalloc byte[MaxProgIdBytes * 2];
        int length = 0;
        if (_reader.TryGetAttribute(NsClass.Unbound, "progId"u8, out ReadOnlySpan<byte> raw))
        {
            length = CleanProgId(_cleaner.Clean(raw, isCData: false), id);
        }

        Span<byte> line = stackalloc byte[MaxProgIdBytes + 64];
        "> **[PptSight: embedded object"u8.CopyTo(line);
        int written = "> **[PptSight: embedded object"u8.Length;
        if (length > 0)
        {
            " ("u8.CopyTo(line[written..]);
            written += 2;
            id[..length].CopyTo(line[written..]);
            written += length;
            line[written++] = (byte)')';
        }

        " not read]**"u8.CopyTo(line[written..]);
        written += " not read]**"u8.Length;
        sink.Statement(line[..written]);
    }

    // The identifier is text of the file inside a line of PptSight: the characters that Markdown or HTML would read are removed, and the rest is cut at a code point.
    private static int CleanProgId(ReadOnlySpan<byte> text, Span<byte> destination)
    {
        int length = 0;
        foreach (byte b in text)
        {
            if (b is (byte)'*' or (byte)'[' or (byte)']' or (byte)'\\' or (byte)'<' or (byte)'>' or (byte)'`' or (byte)'&' or 0x7F)
            {
                continue;
            }

            if (length == destination.Length)
            {
                break;
            }

            destination[length++] = b;
        }

        return Utf8CodePoints.Boundary(destination[..length], MaxProgIdBytes);
    }
}
