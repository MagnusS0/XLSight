using System.Text;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Numbering;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

// The numbering of paragraphs: list items (MD-LST-01 to MD-LST-14) and the labels of numbered headings (MD-BLK-04).
internal sealed partial class BodyReader
{
    // The marker of the current paragraph when it is a list item.
    private ListItemMarker? ParagraphMarker => _para.MarkerSlot < 0 ? null : _markers![_para.MarkerSlot];

    // The label that the current numbered heading still has to write before its first text.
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
    private void ResolveNumbering()
    {
        if (_para.NumberingResolved || _para.MarkDeleted || _hiddenStories > 0 || _probe)
        {
            // A paragraph in a story that is not shown steps no counter. A probe steps none either, so it leaves the counters as the body finds them.
            return;
        }

        _para.NumberingResolved = true;
        int slot = _storyTop;
        ListItemMarker? slotMarker = _markers?[slot];
        ListItemMarker? marker = _numbering.Resolve(_para.DirectNumId, _para.DirectLevel, _styles.EffectiveParagraphStyle(_para.Style), ref slotMarker, anydocStyle: _para.Style);
        if (_recorder is not null)
        {
            BeginMarkerReport(marker);
        }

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

    // ---- Deviation sidecar (MD-LST-02, MD-LST-14) ----

    private const int MaxSnippetWords = 8;

    private StringBuilder? _snippet;
    private const int MaxSnippetChars = 200;

    private void BeginMarkerReport(ListItemMarker? marker)
    {
        AnydocNumbering.Marker? anydoc = _numbering.AnydocMarker;
        // anydoc applies no default style, so a paragraph that only the default style numbers is not a list item there, and it steps no counter (MD-BLK-13).
        _para.AnydocItem = anydoc is not null && (_para.DirectNumId >= 0 || _para.Style >= 0);
        _para.MarkerReport = marker is null && anydoc is null
            ? null
            : new MarkerReport(
                _para.HeadingLevel > 0,
                marker?.IsOrdered ?? false,
                marker?.Kind == MarkerKind.Literal,
                marker is null ? string.Empty : Encoding.UTF8.GetString(marker.Label),
                anydoc);
        _snippet!.Clear();
    }

    // The first words of the item text. They tie the label to its item in the sidecar entry, so the entry is found in both outputs.
    private void CollectSnippet(ReadOnlySpan<byte> text)
    {
        if (_para.MarkerReport is not null && _snippet!.Length < MaxSnippetChars)
        {
            _snippet.Append(Encoding.UTF8.GetString(text));
        }
    }

    // The first words of the text that the paragraph collected. Adjacent runs form one word, as in the output.
    private string SnippetWords() =>
        string.Join(' ', _snippet!.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(MaxSnippetWords));

    // Reports the item or heading whose marker text anydoc writes differently. A block shows only a literal marker as words.
    // A heading and a table cell show every ordered label, because their number is text there.
    private void ReportMarkerDeviation()
    {
        if (_para.MarkerReport is not { } report)
        {
            return;
        }

        _para.MarkerReport = null;
        bool showsEveryLabel = report.IsHeading || _tables.RoutesToCell;
        string ours = showsEveryLabel ? (report.OurOrdered ? report.OurLabel : string.Empty) : (report.OurLiteral ? report.OurLabel : string.Empty);
        string theirs = string.Empty;
        if (report.Anydoc is { } anydoc)
        {
            theirs = showsEveryLabel || anydoc.IsLiteral ? anydoc.Label : string.Empty;
        }

        string snippet = SnippetWords();
        if (string.Equals(Words(ours), Words(theirs), StringComparison.Ordinal))
        {
            return;
        }

        string rule = report.Anydoc?.Rule ?? (IsDefaultStyleItem ? "MD-BLK-13" : "MD-LST-02");
        _recorder!.Replaced(rule, $"{theirs} {snippet}".Trim(), $"{ours} {snippet}".Trim());
    }

    // The word characters of a label, as the parity report reads them.
    private static string Words(string label) => string.Concat(label.Where(char.IsLetterOrDigit)).ToUpperInvariant();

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
        _para.NumberingResolved = false;
        ResolveNumbering();
        _para.LabelSlot = -1;
    }

    // Writes the label of a numbered heading and a space as plain text before the first text of the heading (MD-BLK-04).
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
