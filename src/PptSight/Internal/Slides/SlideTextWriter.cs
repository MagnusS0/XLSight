using Sight.Common.Markdown;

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
    private static readonly ParagraphInfo s_paragraph = new(HeadingLevel: 0);

    private readonly MarkdownBlockWriter _writer;
    private readonly InlineBuffer _buffer;
    private RunFlags _script;

    public SlideTextWriter(MarkdownBlockWriter writer, int bufferBytes, int bufferItems)
    {
        _writer = writer;
        _buffer = new InlineBuffer(bufferBytes, bufferItems);
    }

    public bool Stopped { get; private set; }

    public void BeginParagraph()
    {
        _buffer.Clear();
        _script = RunFlags.None;
    }

    public void EndParagraph()
    {
        if (Stopped)
        {
            return;
        }

        CloseScript();
        if (!_writer.WriteParagraphEnd(_buffer, s_paragraph))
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
        if (_writer.WriteOverflowPiece(_buffer, s_paragraph, itemCapReached))
        {
            return true;
        }

        Stopped = true;
        return false;
    }
}
