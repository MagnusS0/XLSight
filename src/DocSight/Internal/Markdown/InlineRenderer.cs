using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using DocSight.Internal.Styles;

namespace DocSight.Internal.Markdown;

/// <summary>
/// Turns the items of a paragraph piece into Markdown: it merges runs, moves edge white space
/// outside the emphasis markers, writes the markers, and escapes the text.
/// </summary>
/// <remarks>
/// <para>
/// This is a port of <c>normalize</c> and <c>render_text_run</c> in <c>src/render/markdown/inline.rs</c>
/// of anydoc (https://github.com/firecrawl/anydoc, MIT). The merge pass reads the items without
/// changing them. A run of the document that has the same style as its neighbour merges with it,
/// a run of only white space loses its style, and two runs of one style that only white space
/// separates join (<c>**a** **b**</c> becomes <c>**a b**</c>, MD-INL-03).
/// </para>
/// <para>
/// The renderer defers two things until it knows that more content follows on the line: a hard
/// break and a space that a heading break or a piece boundary leaves. A break at the start or the
/// end of a paragraph, or one that follows another break, therefore writes nothing (MD-BLK-08).
/// The <see cref="State"/> value carries these deferrals from one piece of a paragraph to the next.
/// </para>
/// </remarks>
internal sealed class InlineRenderer : IDisposable
{
    private const RunToggles EmphasisMask = RunToggles.Bold | RunToggles.Italic | RunToggles.Strike;

    private Run[] _runs = ArrayPool<Run>.Shared.Rent(256);

    /// <summary>What the renderer remembers between the pieces of one paragraph.</summary>
    [StructLayout(LayoutKind.Auto)]
    internal struct State
    {
        /// <summary>The current output line has content.</summary>
        public bool LineHasContent;

        /// <summary>A hard break waits for the next content on the paragraph.</summary>
        public bool PendingBreak;

        /// <summary>One space waits for the next content on the line.</summary>
        public bool PendingSpace;
    }

    /// <summary>Appends the Markdown of the first <paramref name="itemCount"/> items of <paramref name="buffer"/> to <paramref name="unit"/>.</summary>
    /// <param name="buffer">The paragraph buffer. The method does not change it.</param>
    /// <param name="itemCount">The number of items to render.</param>
    /// <param name="context">Where the text is rendered.</param>
    /// <param name="state">The deferrals of the paragraph so far. The method updates them.</param>
    /// <param name="unit">The unit buffer to append to.</param>
    public void Render(InlineBuffer buffer, int itemCount, InlineContext context, ref State state, UnitBuffer unit)
    {
        int count = Normalize(buffer, itemCount);
        ReadOnlySpan<byte> text = buffer.Text;
        for (int i = 0; i < count; i++)
        {
            Run run = _runs[i];
            if (run.IsBreak)
            {
                if (state.LineHasContent)
                {
                    if (context == InlineContext.Heading)
                    {
                        state.PendingSpace = true;
                    }
                    else
                    {
                        state.PendingBreak = true;
                    }
                }

                continue;
            }

            bool nextIsStyled = i + 1 < count && !_runs[i + 1].IsBreak && _runs[i + 1].Style != RunToggles.None;
            bool nextIsBreak = i + 1 < count && _runs[i + 1].IsBreak;
            RenderText(text.Slice(run.Start, run.Length), run.Style, context, nextIsStyled, nextIsBreak && context != InlineContext.Heading, ref state, unit);
        }
    }

    /// <summary>Returns the pooled array.</summary>
    public void Dispose()
    {
        Run[] runs = _runs;
        _runs = [];
        if (runs.Length > 0)
        {
            ArrayPool<Run>.Shared.Return(runs);
        }
    }

    private static void RenderText(
        ReadOnlySpan<byte> text,
        RunToggles style,
        InlineContext context,
        bool nextIsStyled,
        bool nextIsBreak,
        ref State state,
        UnitBuffer unit)
    {
        // Leading white space of an output line is dropped (MD-BLK-07).
        if (!state.LineHasContent || state.PendingBreak || state.PendingSpace)
        {
            text = TrimStartWhiteSpace(text);
        }

        if (text.IsEmpty)
        {
            return;
        }

        WriteDeferred(ref state, unit);
        if (style == RunToggles.None)
        {
            bool hasContent = !IsAllWhiteSpace(text);
            var options = new EscapeOptions(AtLineStart: !state.LineHasContent, Styled: false, TrailingActive: nextIsStyled, TrailingNonSpace: nextIsBreak);
            MarkdownEscaper.Escape(text, context, options, unit);
            state.LineHasContent |= hasContent;
            return;
        }

        // Edge white space of a styled run moves outside the markers (MD-INL-04).
        int coreStart = IndexOfNonWhiteSpace(text);
        int coreEnd = LastIndexOfNonWhiteSpaceEnd(text);
        unit.Write(text[..coreStart]);
        ReadOnlySpan<byte> core = text[coreStart..coreEnd];
        WriteMarkers(style, closing: false, unit);
        MarkdownEscaper.Escape(core, context, new EscapeOptions(AtLineStart: false, Styled: true, TrailingActive: false, TrailingNonSpace: false), unit);
        WriteMarkers(style, closing: true, unit);
        unit.Write(text[coreEnd..]);
        state.LineHasContent = true;
    }

    // Writes the hard break or the space that waited for content.
    private static void WriteDeferred(ref State state, UnitBuffer unit)
    {
        if (state.PendingBreak)
        {
            unit.Write("\\\n"u8);
            state.PendingBreak = false;
            state.PendingSpace = false;
            state.LineHasContent = false;
        }
        else if (state.PendingSpace)
        {
            unit.WriteByte((byte)' ');
            state.PendingSpace = false;
        }
    }

    private static void WriteMarkers(RunToggles style, bool closing, UnitBuffer unit)
    {
        // Open with strike, bold, italic. Close in the reverse order.
        if (closing)
        {
            if ((style & RunToggles.Italic) != RunToggles.None)
            {
                unit.WriteByte((byte)'*');
            }

            if ((style & RunToggles.Bold) != RunToggles.None)
            {
                unit.Write("**"u8);
            }

            if ((style & RunToggles.Strike) != RunToggles.None)
            {
                unit.Write("~~"u8);
            }

            return;
        }

        if ((style & RunToggles.Strike) != RunToggles.None)
        {
            unit.Write("~~"u8);
        }

        if ((style & RunToggles.Bold) != RunToggles.None)
        {
            unit.Write("**"u8);
        }

        if ((style & RunToggles.Italic) != RunToggles.None)
        {
            unit.WriteByte((byte)'*');
        }
    }

    // Merges the first itemCount items into runs. Returns the number of runs.
    private int Normalize(InlineBuffer buffer, int itemCount)
    {
        if (_runs.Length < itemCount)
        {
            ArrayPool<Run>.Shared.Return(_runs);
            _runs = ArrayPool<Run>.Shared.Rent(itemCount);
        }

        ReadOnlySpan<InlineItem> items = buffer.Items;
        ReadOnlySpan<byte> text = buffer.Text;
        int count = 0;
        for (int i = 0; i < itemCount; i++)
        {
            InlineItem item = items[i];
            if (item.Kind == InlineKind.HardBreak)
            {
                _runs[count++] = new Run { IsBreak = true };
                continue;
            }

            bool whiteSpaceOnly = IsAllWhiteSpace(text.Slice(item.Start, item.Length));
            RunToggles style = whiteSpaceOnly ? RunToggles.None : item.Style & EmphasisMask;
            if (count > 0 && !_runs[count - 1].IsBreak && _runs[count - 1].Style == style)
            {
                _runs[count - 1].Length += item.Length;
                _runs[count - 1].WhiteSpaceOnly &= whiteSpaceOnly;
                continue;
            }

            // [styled S][white space][styled S] is one run of style S.
            if (style != RunToggles.None
                && count >= 2
                && !_runs[count - 1].IsBreak
                && _runs[count - 1].Style == RunToggles.None
                && _runs[count - 1].WhiteSpaceOnly
                && !_runs[count - 2].IsBreak
                && _runs[count - 2].Style == style)
            {
                _runs[count - 2].Length += _runs[count - 1].Length + item.Length;
                count--;
                continue;
            }

            _runs[count++] = new Run { Start = item.Start, Length = item.Length, Style = style, WhiteSpaceOnly = whiteSpaceOnly };
        }

        return count;
    }

    private static bool IsAllWhiteSpace(ReadOnlySpan<byte> text) => IndexOfNonWhiteSpace(text) == text.Length;

    private static ReadOnlySpan<byte> TrimStartWhiteSpace(ReadOnlySpan<byte> text) => text[IndexOfNonWhiteSpace(text)..];

    private static int IndexOfNonWhiteSpace(ReadOnlySpan<byte> text)
    {
        int position = 0;
        while (position < text.Length)
        {
            Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                break;
            }

            position += consumed;
        }

        return position;
    }

    private static int LastIndexOfNonWhiteSpaceEnd(ReadOnlySpan<byte> text)
    {
        int end = text.Length;
        while (end > 0)
        {
            Rune.DecodeLastFromUtf8(text[..end], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                break;
            }

            end -= consumed;
        }

        return end;
    }

    [StructLayout(LayoutKind.Auto)]
    private struct Run
    {
        public int Start;
        public int Length;
        public RunToggles Style;
        public bool IsBreak;
        public bool WhiteSpaceOnly;
    }
}
