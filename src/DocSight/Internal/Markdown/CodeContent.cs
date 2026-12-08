using System.Buffers;
using System.Text;

namespace DocSight.Internal.Markdown;

/// <summary>
/// Turns the paragraphs of a code run into the content of one code block (MD-BLK-12). The paragraphs are the entries of the run. The content is
/// the entries joined with a line end, without the blank entries at the start and at the end, and without the line ends at the very end. A blank
/// entry is one that holds only white space. This is <c>StyledRun::flush</c> and <c>render_block</c> of anydoc, done as the text arrives, so the
/// state that waits for a later decision is small: the line ends at the end of the text so far, and the white space that has not shown yet whether
/// its entry is blank.
/// </summary>
/// <remarks>
/// The waiting white space is capped at <see cref="MaxWaitingBytes"/>. A longer run of white space is written as it is, so a block of
/// blank entries of more than 4 KiB in all, between two lines of code, keeps them, and so does one at the end of the block. The cap is a
/// constant, so the output depends on the document alone.
/// </remarks>
internal sealed class CodeContent : IDisposable
{
    /// <summary>The most bytes of white space that wait for the entry to show whether it is blank.</summary>
    public const int MaxWaitingBytes = 4096;

    private readonly ICodeSink _sink;
    private byte[] _waiting = ArrayPool<byte>.Shared.Rent(MaxWaitingBytes);
    private int _waitingLength;

    // Where the current entry starts in the waiting bytes. The white space of the blank entries before it is dropped while no line has started.
    private int _entryStart;

    // A non-blank entry was seen, so the content has started.
    private bool _started;

    // The current entry has shown text.
    private bool _entryHasText;

    // Line ends at the end of the text so far. They are not written until more text follows.
    private int _newlines;

    /// <summary>Creates the normalizer.</summary>
    /// <param name="sink">The receiver of the content.</param>
    public CodeContent(ICodeSink sink) => _sink = sink;

    /// <summary>Gets a value indicating whether any entry has begun since the last <see cref="Reset"/>.</summary>
    public bool HasEntries { get; private set; }

    /// <summary>Gets a value indicating whether a non-blank entry has been seen.</summary>
    public bool HasText => _started;

    /// <summary>Gets a value indicating whether the current entry has shown text.</summary>
    public bool EntryHasText => _entryHasText;

    /// <summary>Starts the next entry: a paragraph of the run.</summary>
    public void BeginEntry()
    {
        HasEntries = true;
        if (!_started)
        {
            // The blank entries before the first line are dropped.
            _waitingLength = 0;
            _entryStart = 0;
        }
        else if (_entryHasText)
        {
            // The line ends of the last line, and the line end between the entries, wait until more text follows.
            _newlines++;
            _waitingLength = 0;
            _entryStart = 0;
        }
        else
        {
            AddWaiting("\n"u8);
            _entryStart = _waitingLength;
        }

        _entryHasText = false;
    }

    /// <summary>Adds text to the current entry. A line end in the text is a line end of the content.</summary>
    /// <param name="text">UTF-8 text.</param>
    public void Add(ReadOnlySpan<byte> text)
    {
        while (!text.IsEmpty)
        {
            if (_entryHasText)
            {
                text = AddAfterText(text);
                continue;
            }

            // White space waits. The first character that is not white space shows that the entry is not blank.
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

            if (position > 0)
            {
                AddWaiting(text[..position]);
                text = text[position..];
            }

            if (!text.IsEmpty)
            {
                StartText();
            }
        }
    }

    /// <summary>
    /// Adds the plain text of the first items of a paragraph buffer to the current entry, as <c>inlines_to_plain_text</c> of anydoc writes it: text, link text,
    /// the alt text of an image, a check box as <c>[x]</c> or <c>[ ]</c>. A line break is a line end. An anchor and a note reference are nothing.
    /// </summary>
    /// <param name="buffer">The paragraph buffer.</param>
    /// <param name="itemCount">The number of leading items to add.</param>
    /// <param name="tabs">Whether a space that stands for a <c>w:tab</c> is written as a TAB. A table cell writes a space.</param>
    public void AddItems(InlineBuffer buffer, int itemCount, bool tabs)
    {
        ReadOnlySpan<InlineItem> items = buffer.Items;
        ReadOnlySpan<byte> text = buffer.Text;
        ReadOnlySpan<int> marks = tabs ? buffer.TabMarks : default;
        int mark = 0;
        for (int i = 0; i < itemCount; i++)
        {
            InlineItem item = items[i];
            switch (item.Kind)
            {
                case InlineKind.Text:
                    int position = item.Start;
                    int end = item.Start + item.Length;
                    while (mark < marks.Length && marks[mark] < end)
                    {
                        int at = marks[mark++];
                        if (at < position || text[at] != (byte)' ')
                        {
                            continue;
                        }

                        Add(text[position..at]);
                        Add("\t"u8);
                        position = at + 1;
                    }

                    Add(text[position..end]);
                    break;
                case InlineKind.HardBreak:
                    Add("\n"u8);
                    break;
                case InlineKind.Checkbox:
                    Add((item.Flags & InlineFlags.Checked) != InlineFlags.None ? "[x]"u8 : "[ ]"u8);
                    break;
                case InlineKind.Image or InlineKind.Math:
                    Add(buffer.Aux.Slice(item.AuxStart, item.AuxLength));
                    break;
            }
        }
    }

    /// <summary>Ends the block: the waiting white space and the line ends at the end are dropped. The next entry starts a new block.</summary>
    public void Reset()
    {
        _waitingLength = 0;
        _entryStart = 0;
        _started = false;
        _entryHasText = false;
        _newlines = 0;
        HasEntries = false;
    }

    /// <summary>Returns the pooled array.</summary>
    public void Dispose()
    {
        byte[] waiting = _waiting;
        _waiting = [];
        if (waiting.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(waiting);
        }
    }

    // The entry has text: the waiting bytes become content, and the entry is not blank.
    private void StartText()
    {
        if (!_started)
        {
            // The blank entries before the entry are not content. Its own leading white space is.
            _waiting.AsSpan(_entryStart, _waitingLength - _entryStart).CopyTo(_waiting);
            _waitingLength -= _entryStart;
            _started = true;
        }

        _entryHasText = true;
        _entryStart = 0;
        WriteNewlines();
        if (_waitingLength > 0)
        {
            int length = _waitingLength;
            _waitingLength = 0;
            _sink.Content(_waiting.AsSpan(0, length));
        }
    }

    // In an entry with text, line ends wait and everything else is content.
    private ReadOnlySpan<byte> AddAfterText(ReadOnlySpan<byte> text)
    {
        if (text[0] == (byte)'\n')
        {
            int count = 1;
            while (count < text.Length && text[count] == (byte)'\n')
            {
                count++;
            }

            _newlines += count;
            return text[count..];
        }

        int end = text.IndexOf((byte)'\n');
        if (end < 0)
        {
            end = text.Length;
        }

        WriteNewlines();
        _sink.Content(text[..end]);
        return text[end..];
    }

    private void WriteNewlines()
    {
        if (_newlines == 0)
        {
            return;
        }

        Span<byte> chunk = stackalloc byte[64];
        chunk.Fill((byte)'\n');
        while (_newlines > 0)
        {
            int take = Math.Min(_newlines, chunk.Length);
            _sink.Content(chunk[..take]);
            _newlines -= take;
        }
    }

    private void AddWaiting(ReadOnlySpan<byte> bytes)
    {
        if (_waitingLength + bytes.Length > MaxWaitingBytes)
        {
            // Too much white space to wait for: it is content from here on.
            if (!_started)
            {
                _waiting.AsSpan(_entryStart, _waitingLength - _entryStart).CopyTo(_waiting);
                _waitingLength -= _entryStart;
                _started = true;
            }

            _entryHasText = true;
            _entryStart = 0;
            WriteNewlines();
            if (_waitingLength > 0)
            {
                int length = _waitingLength;
                _waitingLength = 0;
                _sink.Content(_waiting.AsSpan(0, length));
            }

            _sink.Content(bytes);
            return;
        }

        bytes.CopyTo(_waiting.AsSpan(_waitingLength));
        _waitingLength += bytes.Length;
    }
}
