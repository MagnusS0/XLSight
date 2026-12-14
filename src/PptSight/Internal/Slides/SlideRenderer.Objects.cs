using Sight.Common.Text;
using PptSight.Internal.Xml;

namespace PptSight.Internal.Slides;

// The embedded and linked objects of a slide (PS-OBJ-01). A graphic frame holds a p:oleObj, whose payload PptSight never reads: the frame writes its alt text and one line
// that names the program identifier. The preview picture inside the object is not written.
internal sealed partial class SlideRenderer<TSink>
{
    // The most bytes of the program identifier in the line.
    private const int MaxProgIdBytes = 64;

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
