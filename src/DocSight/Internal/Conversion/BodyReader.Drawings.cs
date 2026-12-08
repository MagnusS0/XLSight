using System.Buffers;
using System.Text;
using DocSight.Internal.Markdown;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

// Images, alt text and the embedded-object line (MD-LNK-05, MD-SPC-10, MD-SPC-11). The reader keeps a small state for the outermost drawing of a
// run, reads five kinds of element in it, and decides what to write when the drawing ends, because the text box, chart and object checks of
// MD-SPC-11 come later in the stream than the picture. No part of the package is opened for an image.
internal sealed partial class BodyReader
{
    private const string ObjectPrefix = "Embedded object: ";

    // The state of the open drawing. One value is enough: a drawing in a text box starts when the outer drawing already holds a box, and an
    // outer drawing that holds a box writes nothing.
    private DrawingState _drawing = DrawingState.Closed;

    // The alt text of the open drawing, then its ProgID. Rented at the first drawing that needs it.
    private byte[]? _drawingText;

    // Starts the state of a drawing at the current element. Only a run child starts one: a drawing inside another drawing is a descendant.
    private void BeginDrawing() => _drawing = DrawingState.Open(_reader.Depth);

    // Reads the elements of a drawing that decide what it writes. The caller has checked that the drawing is open and holds no text box.
    private void ReadDrawingElement()
    {
        ReadOnlySpan<byte> local = _reader.LocalName;
        switch (_reader.Namespace)
        {
            case NsClass.WP when Is(local, "docPr"u8):
                ReadDocPr();
                break;
            case NsClass.A when Is(local, "blip"u8):
                ReadBlip();
                break;
            case NsClass.V when Is(local, "imagedata"u8):
                if (_drawing.ImageRank == 0 && _reader.TryGetAttribute(NsClass.R, "id"u8, out ReadOnlySpan<byte> imageId))
                {
                    SetImageRelationship(imageId, rank: 1);
                }

                break;
            case NsClass.Chart when Is(local, "chart"u8):
                if (_reader.TryGetAttribute(NsClass.R, "id"u8, out ReadOnlySpan<byte> chartId))
                {
                    SetPartRelationship(chartId, DrawingFlags.Chart);
                }

                break;
            case NsClass.Dgm when Is(local, "relIds"u8):
                if (_reader.TryGetAttribute(NsClass.R, "dm"u8, out ReadOnlySpan<byte> dataId))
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
        if (!_reader.TryGetAttribute(NsClass.Unbound, "descr"u8, out ReadOnlySpan<byte> raw) && !_reader.TryGetAttribute(NsClass.WP, "descr"u8, out raw))
        {
            return;
        }

        _cleaner.Reset();
        ReadOnlySpan<byte> alt = TrimWhiteSpace(_cleaner.Clean(raw, isCData: false));
        if (alt.Length > DrawingState.MaxAltTextBytes)
        {
            int cut = CodePointBoundary(alt, DrawingState.MaxAltTextBytes);
            _recorder?.Dropped("MD-LNK-05", alt[cut..]);
            alt = alt[..cut];
        }

        alt = TrimWhiteSpace(alt);
        _drawingText ??= ArrayPool<byte>.Shared.Rent(DrawingState.MaxAltTextBytes + DrawingState.MaxProgIdBytes);
        alt.CopyTo(_drawingText);
        _drawing.AltLength = alt.Length;
    }

    // The relationship of the image is r:embed of the first a:blip, else its r:link. A later a:blip is not read.
    private void ReadBlip()
    {
        if (_drawing.Has(DrawingFlags.HasBlip))
        {
            return;
        }

        _drawing.Flags |= DrawingFlags.HasBlip;
        if (_reader.TryGetAttribute(NsClass.R, "embed"u8, out ReadOnlySpan<byte> id))
        {
            SetImageRelationship(id, rank: 3);
        }
        else if (_reader.TryGetAttribute(NsClass.R, "link"u8, out id))
        {
            SetImageRelationship(id, rank: 2);
        }
    }

    private void SetImageRelationship(ReadOnlySpan<byte> id, byte rank)
    {
        _drawing.ImageRank = rank;
        _drawing.ImageRecord = _relationships.TryFind(id, out int record) ? record : -1;
    }

    // The first chart or diagram of the drawing names the part that it writes from.
    private void SetPartRelationship(ReadOnlySpan<byte> id, DrawingFlags flag)
    {
        if (!_drawing.Has(DrawingFlags.Chart | DrawingFlags.Diagram))
        {
            _drawing.PartRecord = _relationships.TryFind(id, out int record) ? record : -1;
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
            WriteChart(drawing.PartRecord);
            return;
        }

        if (drawing.Has(DrawingFlags.Diagram))
        {
            // A diagram writes the list of its points and no alt text (MD-SPC-09).
            WriteDiagram(drawing.PartRecord);
            return;
        }

        ReadOnlySpan<byte> alt = drawing.AltLength > 0 ? _drawingText.AsSpan(0, drawing.AltLength) : default;
        if (drawing.Has(DrawingFlags.Object))
        {
            WriteObjectLine(alt, drawing);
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
                    WriteLinkedImage(alt, drawing.ImageRecord);
                    return;
                }

                WriteImageWithoutTarget(alt, target);
                return;
            }
        }

        WriteAltText(alt);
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

    // The target of an image that DocSight does not write: the alt text stands for it (MD-LNK-05). The parity parser (markdown-it) does not
    // parse an image with the scheme file, javascript, vbscript or data, except a data URI of a picture, so the oracle's line is text there and the
    // words of its target are words that DocSight does not have. A data URI of a picture parses: the oracle has an image that DocSight does not.
    private void WriteImageWithoutTarget(ReadOnlySpan<byte> alt, ReadOnlySpan<byte> target)
    {
        bool shown = alt.IsEmpty ? IsShown(alt) : WriteAltText(alt, AltKind.OfLinkedImage);
        if (_recorder is null || !shown || LinkDestination.IsUsable(target, isImage: true))
        {
            return;
        }

        if (IsPictureDataUri(target))
        {
            _recorder.Structure("MD-LNK-05", "images", -1);
            if (HasNonWhiteSpace(alt))
            {
                _recorder.Added("MD-LNK-05", alt);
            }

            return;
        }

        _recorder.Dropped("MD-LNK-05", target);
    }

    private static bool IsPictureDataUri(ReadOnlySpan<byte> target)
    {
        ReadOnlySpan<byte> trimmed = TrimWhiteSpace(target);
        return StartsWithIgnoreCase(trimmed, "data:image/gif;"u8)
            || StartsWithIgnoreCase(trimmed, "data:image/png;"u8)
            || StartsWithIgnoreCase(trimmed, "data:image/jpeg;"u8)
            || StartsWithIgnoreCase(trimmed, "data:image/webp;"u8);
    }

    private static bool StartsWithIgnoreCase(ReadOnlySpan<byte> text, ReadOnlySpan<byte> prefix) =>
        text.Length >= prefix.Length && Ascii.EqualsIgnoreCase(text[..prefix.Length], prefix);

    // A link to a file: its destination has the backslashes of a Windows path. DocSight writes them as %5C (MD-LNK-02). The parity parser does not
    // parse a link with the scheme file, so the destination is text there, and the two spellings are different words.
    private void ReportFileDestination(ReadOnlySpan<byte> destination)
    {
        ReadOnlySpan<byte> trimmed = TrimWhiteSpace(destination);
        if (_recorder is null || destination.IndexOf((byte)'\\') < 0 || !StartsWithIgnoreCase(trimmed, "file:"u8))
        {
            return;
        }

        string original = Encoding.UTF8.GetString(destination);
        _recorder.Replaced("MD-LNK-02", original, original.Replace("\\", "%5C", StringComparison.Ordinal));
    }

    // Writes alt text as plain inline text: no emphasis, and it merges with the plain text next to it. Returns whether it was shown.
    private bool WriteAltText(ReadOnlySpan<byte> text, AltKind kind = AltKind.Embedded)
    {
        if (text.IsEmpty || !Accepts(text))
        {
            return false;
        }

        AppendVisible(text, addedByDocSight: false, kind);
        if (EndsWithLetterOrDigit(text))
        {
            _buffer.MarkAltWordEnd();
            if (_recorder is not null)
            {
                _para.AltTail = kind == AltKind.Embedded ? TrailingWord(text) : null;
            }
        }

        return true;
    }

    // An image with an external source: ![alt](target). It is shown where text is shown, and a probe counts it as content.
    private void WriteLinkedImage(ReadOnlySpan<byte> alt, int record)
    {
        if (!IsShown(alt))
        {
            return;
        }

        if (_probe)
        {
            ProbeShownText(alt);
            _probeContent = true;
            return;
        }

        ReadOnlySpan<byte> target = _relationships.At(record).Target;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (_buffer.AppendImage(alt, target))
            {
                if (_recorder is not null)
                {
                    _para.Visible = true;
                    _recorder.VisibleText();
                }

                return;
            }

            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    // One space between alt text and a letter or digit next to it, on either side. Deviation from anydoc, which glues them.
    private void SeparateAltText(ReadOnlySpan<byte> next, AltKind nextKind, bool addedByDocSight)
    {
        bool join = (_buffer.AfterAltWord || (nextKind != AltKind.None && _buffer.EndsWithWordCharacter)) && StartsWithLetterOrDigit(next);
        if (_recorder is not null)
        {
            TrackGlue(next, nextKind, join, addedByDocSight);
        }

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

    // The sidecar reports each word that anydoc glues and DocSight separates: the whole word of anydoc, as the parity tool reads it, and the words that
    // DocSight writes instead. A word can run through several pieces of alt text and plain text, so the reader keeps the word that ends at the end of the
    // buffer while it holds a space, and reports it when the word ends. anydoc writes an image with an external source as ![alt](url), which separates the
    // words already, so a space next to such an image is not a deviation.
    private void TrackGlue(ReadOnlySpan<byte> next, AltKind nextKind, bool join, bool addedByDocSight)
    {
        if (_para.GlueGlued is not null && !_buffer.EndsWithWordCharacter && !_para.GlueAddedAtEnd)
        {
            // An item that is not text came between: the word ended.
            FlushGlue();
        }

        _para.GlueAddedAtEnd = addedByDocSight && _para.GlueGlued is not null;
        if (addedByDocSight)
        {
            // A symbol or a hyphen that anydoc drops: the word of anydoc goes on past it, and the words of DocSight have it.
            if (_para.GlueGlued is not null)
            {
                _para.GlueSpaced += Encoding.UTF8.GetString(next);
            }

            return;
        }

        if (_para.GlueGlued is null && !join)
        {
            return;
        }

        string leading = StartsWithWordCharacter(next) ? LeadingWord(next) : string.Empty;
        if (_para.GlueGlued is not null)
        {
            if (nextKind == AltKind.OfLinkedImage || leading.Length == 0)
            {
                FlushGlue();
                return;
            }

            _para.GlueGlued += leading;
            _para.GlueSpaced += (join ? " " : string.Empty) + leading;
        }
        else if (join && nextKind != AltKind.OfLinkedImage && leading.Length > 0)
        {
            string? left = _buffer.AfterAltWord ? _para.AltTail : TrailingWordOfBuffer();
            if (string.IsNullOrEmpty(left))
            {
                return;
            }

            _para.GlueGlued = left + leading;
            _para.GlueSpaced = left + " " + leading;
        }
        else
        {
            return;
        }

        if (leading.Length != Encoding.UTF8.GetCharCount(next))
        {
            // The text has more than the word that joins, so the word ends inside it.
            FlushGlue();
        }
    }

    // Reports the word that ends at the end of the buffer, when a space was put into it, and forgets it.
    private void FlushGlue()
    {
        if (_para.GlueGlued is not null)
        {
            _recorder?.Replaced("MD-LNK-05", _para.GlueGlued, _para.GlueSpaced!);
        }

        _para.GlueGlued = null;
        _para.GlueSpaced = null;
    }

    private static bool StartsWithWordCharacter(ReadOnlySpan<byte> text) =>
        !text.IsEmpty && Rune.DecodeFromUtf8(text, out Rune first, out _) == OperationStatus.Done && IsWordCharacter(first);

    private string TrailingWordOfBuffer()
    {
        // The word can run back through several text items of different emphasis, as the parity tool reads words across emphasis markers.
        ReadOnlySpan<InlineItem> items = _buffer.Items;
        string word = string.Empty;
        for (int i = items.Length - 1; i >= 0 && items[i].Kind == InlineKind.Text; i--)
        {
            ReadOnlySpan<byte> text = _buffer.Text.Slice(items[i].Start, items[i].Length);
            string part = TrailingWord(text);
            word = part + word;
            if (part.Length != Encoding.UTF8.GetCharCount(text))
            {
                break;
            }
        }

        return word;
    }

    private static bool IsWordCharacter(Rune rune) =>
        Rune.IsLetter(rune) || Rune.IsNumber(rune) || rune.Value == '_';

    private static bool StartsWithLetterOrDigit(ReadOnlySpan<byte> text) =>
        !text.IsEmpty && Rune.DecodeFromUtf8(text, out Rune first, out _) == OperationStatus.Done && Rune.IsLetterOrDigit(first);

    private static bool EndsWithLetterOrDigit(ReadOnlySpan<byte> text) =>
        !text.IsEmpty && Rune.DecodeLastFromUtf8(text, out Rune last, out _) == OperationStatus.Done && Rune.IsLetterOrDigit(last);

    // The word characters at the end of the text: the characters that a word of the parity tool (\w) has.
    private static string TrailingWord(ReadOnlySpan<byte> text)
    {
        int start = text.Length;
        while (start > 0)
        {
            Rune.DecodeLastFromUtf8(text[..start], out Rune rune, out int consumed);
            if (!IsWordCharacter(rune))
            {
                break;
            }

            start -= consumed;
        }

        return Encoding.UTF8.GetString(text[start..]);
    }

    // The letters and digits at the start of the text.
    private static string LeadingWord(ReadOnlySpan<byte> text)
    {
        int end = 0;
        while (end < text.Length)
        {
            Rune.DecodeFromUtf8(text[end..], out Rune rune, out int consumed);
            if (!IsWordCharacter(rune))
            {
                break;
            }

            end += consumed;
        }

        return Encoding.UTF8.GetString(text[..end]);
    }

    private static ReadOnlySpan<byte> TrimWhiteSpace(ReadOnlySpan<byte> text)
    {
        int start = 0;
        while (start < text.Length)
        {
            Rune.DecodeFromUtf8(text[start..], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                break;
            }

            start += consumed;
        }

        int end = text.Length;
        while (end > start)
        {
            Rune.DecodeLastFromUtf8(text[start..end], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                break;
            }

            end -= consumed;
        }

        return text[start..end];
    }

    // The largest length that is at most the limit and ends at a code point boundary.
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

        // The alt text of an embedded image, or the object line. anydoc writes it as plain text, glued to the words around it.
        Embedded,

        // The alt text of an image whose target DocSight does not write. anydoc writes the image markup there, so the words are not glued.
        OfLinkedImage,
    }
}
