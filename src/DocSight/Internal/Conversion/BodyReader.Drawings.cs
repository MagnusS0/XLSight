using System.Buffers;
using System.Text;
using DocSight.Internal.Markdown;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using static DocSight.Internal.Xml.Utf8WhiteSpace;

namespace DocSight.Internal.Conversion;

// Images, alt text and the embedded-object line (MD-LNK-05, MD-SPC-10, MD-SPC-11). The reader keeps a small state for the outermost drawing of a
// run, reads six kinds of element in it, and decides what to write when the drawing ends, because the text box, chart and object checks of
// MD-SPC-11 come later in the stream than the picture. No part of the package is opened for an image: an embedded image writes the name of its part.
internal sealed partial class BodyReader
{
    private const string ObjectPrefix = "Embedded object: ";

    // The state of the open drawing. One value is enough: a drawing in a text box starts when the outer drawing already holds a box, and an
    // outer drawing that holds a box writes nothing.
    private DrawingState _drawing = DrawingState.Closed;

    // The alt text of the open drawing, then its ProgID. Rented at the first drawing that needs it.
    private byte[]? _drawingText;

    /// <summary>Gets or initializes the prefix of the destination of an embedded image, as UTF-8 (<see cref="DocxMarkdownOptions.ImageBaseUrl"/>).</summary>
    public byte[]? ImageBaseUrl { get; init; }

    // The zip entry name of each image relationship of _imageNamesTable, by position: null before the first lookup, empty when there is no part.
    private byte[]?[]? _imageNames;
    private RelationshipTable? _imageNamesTable;

    // Starts the state of a drawing at the current element. Only a run child starts one: a drawing inside another drawing is a descendant.
    private void BeginDrawing() => _drawing = DrawingState.Open(_reader.Depth);

    // Reads the elements of a drawing that decide what it writes. The caller has checked that the drawing is open and holds no text box.
    private void ReadDrawingElement()
    {
        if (_reader.Depth <= _drawing.DocPrDepth)
        {
            // An element at the depth of the wp:docPr or above it ends the wp:docPr.
            _drawing.DocPrDepth = -1;
        }

        ReadOnlySpan<byte> local = _reader.LocalName;
        switch (_reader.Namespace)
        {
            case NsClass.WP when Is(local, "docPr"u8):
                ReadDocPr();
                break;
            case NsClass.Adec when _drawing.DocPrDepth >= 0 && Is(local, "decorative"u8):
                ReadDecorative();
                break;
            case NsClass.A when Is(local, "blip"u8):
                ReadBlip();
                break;
            case NsClass.V when Is(local, "imagedata"u8):
                if (_drawing.ImageRank == 0 && TryGetRelationshipId("id"u8, out ReadOnlySpan<byte> imageId))
                {
                    SetImageRelationship(imageId, rank: 1);
                }

                break;
            case NsClass.Chart when Is(local, "chart"u8):
                if (TryGetRelationshipId("id"u8, out ReadOnlySpan<byte> chartId))
                {
                    SetPartRelationship(chartId, DrawingFlags.Chart);
                }

                break;
            case NsClass.Dgm when Is(local, "relIds"u8):
                if (TryGetRelationshipId("dm"u8, out ReadOnlySpan<byte> dataId))
                {
                    SetPartRelationship(dataId, DrawingFlags.Diagram);
                }

                break;
            case NsClass.O when Is(local, "OLEObject"u8):
                ReadObject();
                break;
        }
    }

    // The alt text is the descr of the first wp:docPr. It is cleaned like text, trimmed and cut at MaxAltTextBytes.
    private void ReadDocPr()
    {
        if (_drawing.Has(DrawingFlags.HasDocPr))
        {
            return;
        }

        _drawing.Flags |= DrawingFlags.HasDocPr;
        _drawing.DocPrDepth = _reader.Depth;
        if (!_reader.TryGetAttribute(NsClass.Unbound, "descr"u8, out ReadOnlySpan<byte> raw) && !_reader.TryGetAttribute(NsClass.WP, "descr"u8, out raw))
        {
            return;
        }

        _cleaner.Reset();
        ReadOnlySpan<byte> alt = TrimWhiteSpace(_cleaner.Clean(raw, isCData: false));
        if (alt.Length > DrawingState.MaxAltTextBytes)
        {
            int cut = CodePointBoundary(alt, DrawingState.MaxAltTextBytes);
            alt = alt[..cut];
        }

        alt = TrimWhiteSpace(alt);
        _drawingText ??= ArrayPool<byte>.Shared.Rent(DrawingState.MaxAltTextBytes + DrawingState.MaxProgIdBytes);
        alt.CopyTo(_drawingText);
        _drawing.AltLength = alt.Length;
    }

    // Word marks a decorative picture with adec:decorative in the extension list of wp:docPr. The val attribute is an xsd:boolean.
    private void ReadDecorative()
    {
        if (_reader.TryGetAttribute(NsClass.Unbound, "val"u8, out ReadOnlySpan<byte> raw)
            && TrimWhiteSpace(OoxmlValues.Decoded(raw)) is var value
            && (value.SequenceEqual("1"u8) || value.SequenceEqual("true"u8)))
        {
            _drawing.Flags |= DrawingFlags.Decorative;
        }
    }

    // The relationship of the image is r:embed of the first a:blip, else its r:link. A later a:blip is not read.
    private void ReadBlip()
    {
        if (_drawing.Has(DrawingFlags.HasBlip))
        {
            return;
        }

        _drawing.Flags |= DrawingFlags.HasBlip;
        if (TryGetRelationshipId("embed"u8, out ReadOnlySpan<byte> id))
        {
            SetImageRelationship(id, rank: 3);
        }
        else if (TryGetRelationshipId("link"u8, out id))
        {
            SetImageRelationship(id, rank: 2);
        }
    }

    // Reads an attribute that names a relationship. The table holds decoded ids, so the value is decoded too.
    private bool TryGetRelationshipId(ReadOnlySpan<byte> localName, out ReadOnlySpan<byte> id)
    {
        if (!_reader.TryGetAttribute(NsClass.R, localName, out ReadOnlySpan<byte> raw))
        {
            id = default;
            return false;
        }

        id = OoxmlValues.Decoded(raw);
        return true;
    }

    private void SetImageRelationship(ReadOnlySpan<byte> id, byte rank)
    {
        _drawing.ImageRank = rank;
        _drawing.ImageRecord = _relationships.TryFind(id, out int record) ? record : -1;
    }

    // The first chart and the first diagram of the drawing each keep their own relationship, so the choice between them (a chart wins) does not depend on the XML order.
    private void SetPartRelationship(ReadOnlySpan<byte> id, DrawingFlags flag)
    {
        if (!_drawing.Has(flag))
        {
            int record = _relationships.TryFind(id, out int found) ? found : -1;
            if (flag == DrawingFlags.Chart)
            {
                _drawing.ChartRecord = record;
            }
            else
            {
                _drawing.DiagramRecord = record;
            }
        }

        _drawing.Flags |= flag;
    }

    private void ReadObject()
    {
        _drawing.Flags |= DrawingFlags.Object;
        if (!_reader.TryGetAttribute(NsClass.Unbound, "ProgID"u8, out ReadOnlySpan<byte> raw))
        {
            return;
        }

        _cleaner.Reset();
        ReadOnlySpan<byte> progId = TrimWhiteSpace(_cleaner.Clean(raw, isCData: false));
        progId = progId[..CodePointBoundary(progId, DrawingState.MaxProgIdBytes)];
        _drawingText ??= ArrayPool<byte>.Shared.Rent(DrawingState.MaxAltTextBytes + DrawingState.MaxProgIdBytes);
        progId.CopyTo(_drawingText.AsSpan(DrawingState.MaxAltTextBytes));
        _drawing.ProgIdLength = progId.Length;
        _drawing.Flags |= DrawingFlags.HasProgId;
    }

    // The end of the outermost drawing element: the first match of MD-SPC-11 decides.
    private void EndDrawing()
    {
        DrawingState drawing = _drawing;
        _drawing = DrawingState.Closed;
        if (SawTextBox)
        {
            // A drawing with a text box writes only the box.
            return;
        }

        if (drawing.Has(DrawingFlags.Chart))
        {
            // A chart writes its title and table, and no alt text (MD-SPC-08).
            WriteChart(drawing.ChartRecord);
            return;
        }

        if (drawing.Has(DrawingFlags.Diagram))
        {
            // A diagram writes the list of its points and no alt text (MD-SPC-09).
            WriteDiagram(drawing.DiagramRecord);
            return;
        }

        ReadOnlySpan<byte> alt = drawing.AltLength > 0 ? _drawingText.AsSpan(0, drawing.AltLength) : default;
        if (drawing.Has(DrawingFlags.Object))
        {
            WriteObjectLine(alt, drawing);
            return;
        }

        if (drawing.Has(DrawingFlags.Decorative))
        {
            // Word marks the picture as decorative: it carries no content, so it writes nothing, not even its alt text (MD-LNK-05).
            return;
        }

        if (drawing.ImageRecord >= 0)
        {
            Relationship relationship = _relationships.At(drawing.ImageRecord);
            if (relationship.IsExternal)
            {
                ReadOnlySpan<byte> target = relationship.Target;
                if (target.Length is > 0 and <= InlineBuffer.MaxDestinationBytes && LinkDestination.IsUsable(target, isImage: true))
                {
                    WriteLinkedImage(alt, target);
                    return;
                }

                WriteImageWithoutTarget(alt);
                return;
            }

            if (relationship.Kind == RelationshipKind.Image && TryBuildPartDestination(drawing.ImageRecord, in relationship, out int length))
            {
                WriteLinkedImage(alt, _destination.AsSpan(0, length));
                return;
            }
        }

        WriteAltText(alt);
    }

    // The zip entry name of the image part, or an empty span when there is none. The answer is kept for each relationship of the part, so a
    // document with many images resolves each target once.
    private ReadOnlySpan<byte> ImageEntryName(int record, in Relationship relationship)
    {
        if (_drawingParts is null)
        {
            return default;
        }

        if (!ReferenceEquals(_imageNamesTable, _relationships))
        {
            _imageNamesTable = _relationships;
            _imageNames = new byte[]?[_relationships.Count];
        }

        return _imageNames![record] ??= _drawingParts.EntryName(_reader.PartPath, in relationship) ?? [];
    }

    // The destination of an embedded image: ImageBaseUrl, then the zip entry name of the image part, in the destination buffer (MD-LNK-05).
    // A target that leaves the package or names no part, a destination over the size limit, and a destination with a script scheme give none.
    private bool TryBuildPartDestination(int record, in Relationship relationship, out int length)
    {
        length = 0;
        ReadOnlySpan<byte> name = ImageEntryName(record, in relationship);
        if (name.IsEmpty)
        {
            return false;
        }

        ReadOnlySpan<byte> prefix = ImageBaseUrl;
        if (prefix.Length + name.Length > InlineBuffer.MaxDestinationBytes)
        {
            return false;
        }

        prefix.CopyTo(_destination);
        name.CopyTo(_destination.AsSpan(prefix.Length));
        length = prefix.Length + name.Length;

        // The base URL was checked when it was set, so only a bare part name can bring a scheme. A part name like "file:x" is no relative path.
        return LinkDestination.IsUsable(_destination.AsSpan(0, length), isImage: prefix.IsEmpty);
    }

    // The alt text, or "Embedded object: ProgID" when the alt text is empty (MD-SPC-10).
    private void WriteObjectLine(ReadOnlySpan<byte> alt, in DrawingState drawing)
    {
        if (!alt.IsEmpty)
        {
            WriteAltText(alt);
            return;
        }

        Span<byte> line = stackalloc byte[ObjectPrefix.Length + DrawingState.MaxProgIdBytes];
        int length = Encoding.UTF8.GetBytes(ObjectPrefix, line);
        ReadOnlySpan<byte> progId = drawing.Has(DrawingFlags.HasProgId)
            ? _drawingText.AsSpan(DrawingState.MaxAltTextBytes, drawing.ProgIdLength)
            : "object"u8;
        progId.CopyTo(line[length..]);
        // The attribute can be empty: the line is then "Embedded object:", as anydoc trims it.
        WriteAltText(TrimWhiteSpace(line[..(length + progId.Length)]));
    }

    // The target of an image that DocSight does not write: the alt text stands for it (MD-LNK-05).
    private void WriteImageWithoutTarget(ReadOnlySpan<byte> alt)
    {
        if (alt.IsEmpty)
        {
            IsShown(alt, Suppression.Text);
        }
        else
        {
            WriteAltText(alt);
        }
    }

    // Writes alt text as plain inline text: no emphasis, and it merges with the plain text next to it.
    private void WriteAltText(ReadOnlySpan<byte> text)
    {
        if (text.IsEmpty || !Accepts(text))
        {
            return;
        }

        AppendVisible(text, AltKind.Alt);
        if (EndsWithLetterOrDigit(text))
        {
            _buffer.MarkAltWordEnd();
        }
    }

    // An image with a source: ![alt](target). It is shown where text is shown, and a probe counts it as content.
    private void WriteLinkedImage(ReadOnlySpan<byte> alt, ReadOnlySpan<byte> target)
    {
        if (!IsShown(alt, Suppression.Text))
        {
            return;
        }

        if (_probe)
        {
            ProbeShownText(alt);
            _probeContent = true;
            return;
        }

        AppendPendingHeadingLabel();
        // Alt text is placeholder text, so a placeholder that shows an image with alt text gets its markers (MD-SPC-02).
        OpenPlaceholderMarker(alt);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (_buffer.AppendImage(alt, target))
            {
                return;
            }

            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    // One space between alt text and a letter or digit next to it, on either side.
    private void SeparateAltText(ReadOnlySpan<byte> next, AltKind nextKind)
    {
        bool join = (_buffer.AfterAltWord || (nextKind != AltKind.None && _buffer.EndsWithWordCharacter)) && StartsWithLetterOrDigit(next);
        if (!join)
        {
            return;
        }

        while (_buffer.AppendText(" "u8, RunToggles.None, out bool itemCapReached) == 0)
        {
            if (!Overflow(itemCapReached))
            {
                return;
            }
        }
    }

    private static bool StartsWithLetterOrDigit(ReadOnlySpan<byte> text) =>
        !text.IsEmpty && Rune.DecodeFromUtf8(text, out Rune first, out _) == OperationStatus.Done && Rune.IsLetterOrDigit(first);

    private static bool EndsWithLetterOrDigit(ReadOnlySpan<byte> text) =>
        !text.IsEmpty && Rune.DecodeLastFromUtf8(text, out Rune last, out _) == OperationStatus.Done && Rune.IsLetterOrDigit(last);

    private static int CodePointBoundary(ReadOnlySpan<byte> text, int limit)
    {
        if (text.Length <= limit)
        {
            return text.Length;
        }

        int cut = limit;
        while (cut > 0 && (text[cut] & 0xC0) == 0x80)
        {
            cut--;
        }

        return cut;
    }

    // What kind of text AppendVisible adds: a run of the document, or alt text. Alt text has no emphasis and gets a space next to a word (MD-LNK-05).
    private enum AltKind : byte
    {
        // Text of a run.
        None,

        // The alt text of an image, or the object line.
        Alt,
    }
}
