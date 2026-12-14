using Sight.Common.Markdown;
using Sight.Common.Text;

namespace PptSight.Internal.Slides;

/// <summary>
/// Collects the runs of one paragraph in the paragraph buffer and gives the paragraph to the block writer (PS-TXT-01 to PS-TXT-07). It owns the buffer,
/// not the block writer or the output gate.
/// </summary>
/// <remarks>
/// A paragraph that fills the buffer leaves it in pieces that the block writer joins into one block, so the output does not depend
/// on the size of the buffer. When the output gate refuses a unit, <see cref="Stopped"/> is set and every later call does nothing.
/// </remarks>
internal sealed class SlideTextWriter : IDisposable
{
    // The largest number that Markdown numbering writes.
    private const int MaxMarkdownNumber = 999_999_999;

    private static readonly ParagraphInfo s_plain = new(HeadingLevel: 0);

    private readonly MarkdownBlockWriter _writer;
    private readonly InlineBuffer _buffer;
    private readonly ListItemMarker _marker = new();
    private ParagraphInfo _paragraph = s_plain;
    private RunFlags _script;
    private bool _hasText;

    public SlideTextWriter(MarkdownBlockWriter writer, int bufferBytes, int bufferItems)
    {
        _writer = writer;
        _buffer = new InlineBuffer(bufferBytes, bufferItems);
    }

    public bool Stopped { get; private set; }

    /// <summary>Starts a slide: a list of the slide before does not continue, because the heading comes between.</summary>
    public void BeginSlide() => _writer.BreakList();

    /// <summary>Ends a shape, which is a story of its own: its lists do not continue in the next shape (PS-LST-05).</summary>
    public void EndShape()
    {
        if (!Stopped)
        {
            _writer.BreakListAtStory();
        }
    }

    public void BeginParagraph(in ParagraphList list)
    {
        _buffer.Clear();
        _script = RunFlags.None;
        _hasText = false;
        _paragraph = list.Style.IsListItem ? new ParagraphInfo(HeadingLevel: 0, FillMarker(in list)) : s_plain;
    }

    public void EndParagraph()
    {
        if (Stopped)
        {
            return;
        }

        // The writer would give a list item without text a bare marker. A paragraph without text writes nothing (PS-EXC-07).
        if (!_hasText && _paragraph.IsListItem)
        {
            return;
        }

        CloseScript();
        if (!_writer.WriteParagraphEnd(_buffer, _paragraph))
        {
            Stopped = true;
        }
    }

    // The tags of a script are written around the text of the runs that have it, so that adjacent runs with the same baseline share one pair.
    // A run that carries a script and no text writes no tag, because the tag opens with the first text.
    public void Text(ReadOnlySpan<byte> text, RunFlags flags)
    {
        if (Stopped || text.IsEmpty)
        {
            return;
        }

        _hasText |= Utf8WhiteSpace.HasNonWhiteSpace(text);
        SetScript(flags & (RunFlags.Superscript | RunFlags.Subscript));
        var style = (EmphasisStyle)(flags & (RunFlags.Bold | RunFlags.Italic | RunFlags.Strike));
        while (!text.IsEmpty)
        {
            int stored = _buffer.AppendText(text, style, out bool itemCapReached);
            text = text[stored..];
            if (!text.IsEmpty && !Overflow(itemCapReached))
            {
                return;
            }
        }
    }

    public void LineBreak()
    {
        if (Stopped)
        {
            return;
        }

        CloseScript();
        while (!_buffer.AppendBreak())
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    public void BeginLink(ReadOnlySpan<byte> destination, LinkKind kind)
    {
        if (Stopped || _buffer.LinkOpen || destination.Length > InlineBuffer.MaxDestinationBytes)
        {
            return;
        }

        CloseScript();
        InlineFlags flags = kind == LinkKind.SlideJump ? InlineFlags.InternalLink : InlineFlags.None;
        while (!_buffer.AppendLinkStart(destination, flags))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    public void EndLink()
    {
        if (Stopped)
        {
            return;
        }

        CloseScript();
        while (!_buffer.AppendLinkEnd())
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    public void Dispose() => _buffer.Dispose();

    // Every automatic number is a Markdown number, whatever its scheme (PS-LST-03).
    private ListItemMarker FillMarker(in ParagraphList list)
    {
        _marker.NumId = list.ListId;
        _marker.Level = list.Level;
        _marker.LabelLength = 0;
        bool numbered = list.Style.Kind == BulletKind.Number;
        _marker.Kind = numbered ? MarkerKind.Number : MarkerKind.Bullet;
        _marker.Number = numbered ? Math.Min(list.Number, MaxMarkdownNumber) : 0;
        return _marker;
    }

    private void CloseScript() => SetScript(RunFlags.None);

    private void SetScript(RunFlags script)
    {
        if (script == _script)
        {
            return;
        }

        if (_script != RunFlags.None)
        {
            AppendTag(_script == RunFlags.Superscript ? HtmlTag.SuperscriptEnd : HtmlTag.SubscriptEnd);
        }

        _script = script;
        if (script != RunFlags.None)
        {
            AppendTag(script == RunFlags.Superscript ? HtmlTag.SuperscriptStart : HtmlTag.SubscriptStart);
        }
    }

    private void AppendTag(HtmlTag tag)
    {
        while (!Stopped && !_buffer.AppendTag(tag))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    // Writes the part of the paragraph that is complete and makes room in the buffer.
    private bool Overflow(bool itemCapReached)
    {
        if (_writer.WriteOverflowPiece(_buffer, _paragraph, itemCapReached))
        {
            return true;
        }

        Stopped = true;
        return false;
    }
}
