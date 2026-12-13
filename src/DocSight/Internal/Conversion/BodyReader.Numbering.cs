using DocSight.Internal.Markdown;
using DocSight.Internal.Numbering;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

// The numbering of paragraphs: list items (MD-LST-01 to MD-LST-14) and the labels of numbered headings (MD-BLK-04).
internal sealed partial class BodyReader
{
    private ListItemMarker? ParagraphMarker => _para.MarkerSlot < 0 ? null : _markers![_para.MarkerSlot];

    // The label that the current numbered heading still has to write before the first item that it writes.
    private ListItemMarker? HeadingLabel => _para.LabelSlot < 0 ? null : _markers![_para.LabelSlot];

    // The numbering of a held paragraph, which is resolved when the paragraph is written (MD-SPC-04).
    private int _heldNumId = -1;
    private int _heldLevel = -1;
    private int _heldStyle = -1;

    private void ReadNumberingProperty(ReadOnlySpan<byte> local)
    {
        bool isId = Is(local, "numId"u8);
        if (!isId && !Is(local, "ilvl"u8))
        {
            return;
        }

        if (!_reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> raw) || !OoxmlValues.TryParseNonNegative(raw, out int value))
        {
            return;
        }

        if (isId && _para.DirectNumId < 0)
        {
            _para.DirectNumId = value;
        }
        else if (!isId && _para.DirectLevel < 0)
        {
            _para.DirectLevel = value;
        }
    }

    // Steps the counters in the order of the paragraphs. A paragraph with a deleted mark joins the next paragraph and
    // takes no number (MD-SPC-04). A heading keeps its heading rules and gets a label when its format is ordered (MD-BLK-04).
    // Every call steps the counters. EnsureParagraph calls it once for each paragraph, and ResolveHeldNumbering calls it again for a held paragraph.
    private void ResolveNumbering()
    {
        if (_para.MarkDeleted || IsSuppressed(Suppression.HiddenStory | Suppression.DeletedRow) || _probe)
        {
            // A paragraph in a story that is not shown, or in a deleted row, steps no counter (MD-SPC-04). A probe steps none either, so it leaves the counters as the body finds them.
            return;
        }

        int slot = _storyTop;
        ListItemMarker? slotMarker = _markers?[slot];
        ListItemMarker? marker = _numbering.Resolve(_para.DirectNumId, _para.DirectLevel, _styles.EffectiveParagraphStyle(_para.Style), ref slotMarker);
        if (marker is null)
        {
            return;
        }

        _markers ??= new ListItemMarker?[MaxStoryDepth + 1];
        _markers[slot] = marker;
        if (_para.HeadingLevel == 0)
        {
            _para.MarkerSlot = (sbyte)slot;
        }
        else if (marker.IsOrdered && !_mergesEarlierParagraphs)
        {
            _para.LabelSlot = (sbyte)slot;
        }
    }

    // A held paragraph with no paragraph after it is an ordinary paragraph. Its text is already in the buffer, so a
    // heading cannot take a label any more.
    private void ResolveHeldNumbering()
    {
        _para.DirectNumId = _heldNumId;
        _para.DirectLevel = _heldLevel;
        _para.Style = _heldStyle;
        _para.HeadingLevel = _heldHeadingLevel;
        _para.MarkDeleted = false;
        _para.MarkerSlot = -1;
        _para.LabelSlot = -1;
        _para.NumberingResolved = true;
        ResolveNumbering();
        _para.LabelSlot = -1;
    }

    // Writes the label of a numbered heading before the first item that the heading writes, whatever its kind (MD-BLK-04).
    private void AppendPendingHeadingLabel()
    {
        EnsureParagraph();
        if (HeadingLabel is not null)
        {
            AppendHeadingLabel();
        }
    }

    // A link that starts the heading takes the label before its text. The label waits for the end of the paragraph to know whether
    // the link writes anything.
    private void AppendHeadingLabelBeforeLink()
    {
        // Only a heading takes a label. The link of another paragraph may write nothing, so it leaves the numbering pending.
        EnsureParagraphStyle();
        if (_para.HeadingLevel == 0)
        {
            return;
        }

        EnsureParagraph();
        if (HeadingLabel is not null)
        {
            AppendHeadingLabel();
            _para.LabelItem = _buffer.ItemCount - 1;
        }
    }

    // Tests whether the paragraph writes anything other than a label that stands before a link that writes nothing (MD-BLK-04).
    private static bool WritesMoreThanLabel(InlineBuffer source, in ParagraphContext paragraph) =>
        source.HasVisibleContent(paragraph.LabelItem < 0 ? 0 : paragraph.LabelItem + 1);

    // Writes the label of a numbered heading and a space as plain text (MD-BLK-04).
    private void AppendHeadingLabel()
    {
        ListItemMarker marker = HeadingLabel!;
        _para.LabelSlot = -1;
        Span<byte> text = stackalloc byte[ListItemMarker.MaxLabelBytes + 1];
        marker.Label.CopyTo(text);
        text[marker.Label.Length] = (byte)' ';
        ReadOnlySpan<byte> rest = text[..(marker.Label.Length + 1)];
        while (!rest.IsEmpty)
        {
            int stored = _buffer.AppendText(rest, RunToggles.None, out bool itemCapReached);
            rest = rest[stored..];
            if (!rest.IsEmpty && !Overflow(itemCapReached))
            {
                return;
            }
        }
    }
}
