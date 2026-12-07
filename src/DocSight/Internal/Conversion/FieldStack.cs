using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;

namespace DocSight.Internal.Conversion;

/// <summary>
/// The stack of open fields of one story (MD-SPC-05). A field has an instruction state, from its
/// <c>begin</c> to its <c>separate</c>, and a result state, from its <c>separate</c> to its <c>end</c>.
/// </summary>
/// <remarks>
/// <para>
/// A field in the result state stays on the stack across paragraphs, because the result of a table of
/// contents covers many paragraphs. A field in the instruction state does not: when its paragraph ends,
/// <see cref="Abandon"/> removes it and counts it on the field below it, so that the <c>separate</c> and
/// <c>end</c> that belong to the removed field cannot act on the wrong field. Without this, a
/// <c>begin</c> whose <c>separate</c> is missing would hide every later paragraph.
/// </para>
/// <para>
/// The instruction text of all open fields shares one arena of <see cref="InstructionBytes"/> bytes.
/// A nested field takes the space after the instruction of the field it is in, and gives it back when it
/// ends. An instruction that does not fit is cut. A cut instruction makes no link.
/// </para>
/// <para>
/// A story that starts inside a paragraph, such as a text box, sees an empty stack. <see cref="PushStory"/> sets a floor
/// at the fields that are open. The fields of the story are above the floor, and every operation stops at the floor, so a
/// field that is broken in the story cannot close, abandon or change a field of the paragraph around it.
/// <see cref="PopStory"/> removes the fields of the story and restores the outer view. The cap of <see cref="MaxFields"/> and
/// the arena are shared by all open stories.
/// </para>
/// </remarks>
internal sealed class FieldStack : IDisposable
{
    /// <summary>The most fields that are open at the same time. A deeper nesting stops the conversion (MD-LIM-05).</summary>
    public const int MaxFields = 64;

    /// <summary>The bytes that the instructions of all open fields share.</summary>
    public const int InstructionBytes = 4096;

    private readonly Frame[] _frames = new Frame[MaxFields];
    private byte[] _arena = ArrayPool<byte>.Shared.Rent(InstructionBytes);
    private int _count;
    private int _instructionFrames;
    private int _rootAbandoned;

    // The story view: the fields below _floor belong to an outer story. _arenaFloor is where the instruction bytes of
    // the fields of this story start when the story has no field yet.
    private int _floor;
    private int _arenaFloor;

    /// <summary>Gets the number of open fields.</summary>
    public int Count => _count;

    /// <summary>The state of the outer story that <see cref="PushStory"/> hides, and that <see cref="PopStory"/> restores.</summary>
    /// <param name="Floor">The number of fields below the floor of the outer story.</param>
    /// <param name="InstructionFrames">The number of fields of the outer story that are in the instruction state.</param>
    /// <param name="RootAbandoned">The removed fields that the outer story counts below its first field.</param>
    /// <param name="ArenaFloor">Where the instruction bytes of the outer story start.</param>
    [StructLayout(LayoutKind.Auto)]
    internal readonly record struct Mark(int Floor, int InstructionFrames, int RootAbandoned, int ArenaFloor);

    /// <summary>Gets a value indicating whether any open field is in the instruction state. Text is then not shown.</summary>
    public bool InInstruction => _instructionFrames > 0;

    /// <summary>Gets a value indicating whether an open field below the top field is in the instruction state.</summary>
    public bool InInstructionBelowTop => _instructionFrames - (_count > _floor && !_frames[_count - 1].InResult ? 1 : 0) > 0;

    /// <summary>Gets the instruction of the top field.</summary>
    public ReadOnlySpan<byte> TopInstruction => _count == _floor ? default : _arena.AsSpan(_frames[_count - 1].InstructionStart, _frames[_count - 1].InstructionLength);

    /// <summary>Gets a value indicating whether the instruction of the top field did not fit the arena.</summary>
    public bool TopInstructionIsCut => _count > _floor && _frames[_count - 1].IsCut;

    /// <summary>Forgets every open field, so that the stack starts a new part.</summary>
    public void Reset()
    {
        _count = 0;
        _instructionFrames = 0;
        _rootAbandoned = 0;
        _floor = 0;
        _arenaFloor = 0;
    }

    /// <summary>
    /// Starts the view of a story that begins inside the open fields. The story sees no field, and its first field takes the
    /// instruction bytes after those of the top field of the outer story, so an instruction that is still collecting is not overwritten.
    /// </summary>
    /// <returns>The outer view, for <see cref="PopStory"/>.</returns>
    public Mark PushStory()
    {
        var mark = new Mark(_floor, _instructionFrames, _rootAbandoned, _arenaFloor);
        _arenaFloor = ArenaEnd;
        _floor = _count;
        _instructionFrames = 0;
        _rootAbandoned = 0;
        return mark;
    }

    /// <summary>Removes the fields of the story and restores the outer view. The fields of the outer story stay as they were.</summary>
    /// <param name="mark">The value that <see cref="PushStory"/> returned.</param>
    public void PopStory(Mark mark)
    {
        _count = _floor;
        _floor = mark.Floor;
        _instructionFrames = mark.InstructionFrames;
        _rootAbandoned = mark.RootAbandoned;
        _arenaFloor = mark.ArenaFloor;
    }

    /// <summary>Opens a field in the instruction state.</summary>
    /// <param name="paragraphSerial">The serial number of the current paragraph.</param>
    /// <exception cref="DocSightException">The field stack is full.</exception>
    public void Begin(int paragraphSerial)
    {
        if (_count == MaxFields)
        {
            throw new DocSightException(DocSightErrorKind.LimitExceeded, "Fields nest deeper than the field limit.");
        }

        int start = ArenaEnd;
        _frames[_count++] = new Frame { InstructionStart = start, BeginParagraph = paragraphSerial };
        _instructionFrames++;
    }

    /// <summary>Adds instruction text to the top field. Text for a field in the result state, or for a removed field, is ignored.</summary>
    public void AppendInstruction(ReadOnlySpan<byte> text)
    {
        if (_count == _floor || CurrentAbandoned > 0)
        {
            return;
        }

        ref Frame top = ref _frames[_count - 1];
        if (top.InResult)
        {
            return;
        }

        int room = InstructionBytes - (top.InstructionStart + top.InstructionLength);
        if (text.Length > room)
        {
            top.IsCut = true;
            text = text[..room];
        }

        text.CopyTo(_arena.AsSpan(top.InstructionStart + top.InstructionLength));
        top.InstructionLength += text.Length;
    }

    /// <summary>Moves the top field to the result state and classifies it by the first word of its instruction.</summary>
    /// <returns>The kind of the field, or <see langword="null"/> when no field takes the <c>separate</c>.</returns>
    public FieldKind? Separate()
    {
        if (_count == _floor || CurrentAbandoned > 0 || _frames[_count - 1].InResult)
        {
            return null;
        }

        ref Frame top = ref _frames[_count - 1];
        top.InResult = true;
        _instructionFrames--;
        top.Kind = Classify(_arena.AsSpan(top.InstructionStart, top.InstructionLength));
        return top.Kind;
    }

    /// <summary>Records that the top field opened a link, which its end must close.</summary>
    public void MarkLinkOpened() => _frames[_count - 1].LinkOpened = true;

    /// <summary>Records that the top field started a table of contents, which its end must close.</summary>
    public void MarkToc() => _frames[_count - 1].TocCounted = true;

    /// <summary>Records that the result of the top field is a page number that a table of contents drops.</summary>
    public void MarkPageRefSuppressed() => _frames[_count - 1].PageRefSuppressed = true;

    /// <summary>Records that the link of every open field ended with the paragraph, so the end of the field has no link to close.</summary>
    public void ClearLinkMarks()
    {
        for (int i = _floor; i < _count; i++)
        {
            _frames[i].LinkOpened = false;
        }
    }

    /// <summary>Handles an <c>end</c>: it closes the top field, or counts down a removed field that it belongs to.</summary>
    /// <returns>What the caller must undo, or <see langword="default"/> when nothing was closed.</returns>
    public FieldEnd End()
    {
        if (CurrentAbandoned > 0)
        {
            if (_count == _floor)
            {
                _rootAbandoned--;
            }
            else
            {
                _frames[_count - 1].Abandoned--;
            }

            return default;
        }

        return _count == _floor ? default : PopTo(_count - 1);
    }

    /// <summary>Closes the field at <paramref name="index"/> and every field above it. A field below the floor of the story stays open.</summary>
    /// <param name="index">The 0-based position of the field in the stack.</param>
    /// <returns>What the caller must undo.</returns>
    public FieldEnd PopTo(int index)
    {
        int links = 0;
        int tocs = 0;
        int pageRefs = 0;
        while (_count > index && _count > _floor)
        {
            ref Frame top = ref _frames[_count - 1];
            links += top.LinkOpened ? 1 : 0;
            tocs += top.TocCounted ? 1 : 0;
            pageRefs += top.PageRefSuppressed ? 1 : 0;
            if (!top.InResult)
            {
                _instructionFrames--;
            }

            _count--;
        }

        return new FieldEnd(links, tocs, pageRefs);
    }

    /// <summary>
    /// Removes the fields that began in a paragraph and are still in the instruction state. Each is
    /// counted on the field below it, so that its <c>separate</c> and <c>end</c> change nothing (MD-SPC-05).
    /// </summary>
    /// <param name="paragraphSerial">The serial number of the paragraph that ends.</param>
    public void Abandon(int paragraphSerial)
    {
        while (_count > _floor && !_frames[_count - 1].InResult && _frames[_count - 1].BeginParagraph == paragraphSerial)
        {
            int carried = 1 + _frames[_count - 1].Abandoned;
            _instructionFrames--;
            _count--;
            if (_count > _floor)
            {
                _frames[_count - 1].Abandoned += carried;
            }
            else
            {
                _rootAbandoned += carried;
            }
        }
    }

    /// <summary>Returns the pooled array.</summary>
    public void Dispose()
    {
        byte[] arena = _arena;
        _arena = [];
        _count = 0;
        if (arena.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(arena);
        }
    }

    private int CurrentAbandoned => _count == _floor ? _rootAbandoned : _frames[_count - 1].Abandoned;

    // Where the instruction bytes of the next field start: after the instruction of the top field, or at the floor of the story.
    private int ArenaEnd => ArenaEndBelow(_count);

    private int ArenaEndBelow(int count) =>
        count == _floor ? _arenaFloor : _frames[count - 1].InstructionStart + _frames[count - 1].InstructionLength;

    // The first word is the run of ASCII letters at the start of the instruction, after white space.
    private static FieldKind Classify(ReadOnlySpan<byte> instruction)
    {
        int start = 0;
        while (start < instruction.Length && instruction[start] <= (byte)' ')
        {
            start++;
        }

        int end = start;
        while (end < instruction.Length && char.IsAsciiLetter((char)instruction[end]))
        {
            end++;
        }

        ReadOnlySpan<byte> word = instruction[start..end];
        if (Ascii.EqualsIgnoreCase(word, "HYPERLINK"u8))
        {
            return FieldKind.Hyperlink;
        }

        if (Ascii.EqualsIgnoreCase(word, "TOC"u8))
        {
            return FieldKind.Toc;
        }

        return Ascii.EqualsIgnoreCase(word, "PAGEREF"u8) ? FieldKind.PageRef : FieldKind.Other;
    }

    /// <summary>What closing fields leaves for the caller to undo.</summary>
    /// <param name="Links">The number of closed fields that had a link open.</param>
    /// <param name="Tocs">The number of closed fields that started a table of contents.</param>
    /// <param name="PageRefs">The number of closed fields whose result a table of contents dropped.</param>
    [StructLayout(LayoutKind.Auto)]
    internal readonly record struct FieldEnd(int Links, int Tocs, int PageRefs);

    [StructLayout(LayoutKind.Auto)]
    private struct Frame
    {
        public FieldKind Kind;
        public bool InResult;
        public bool IsCut;
        public bool LinkOpened;
        public bool TocCounted;
        public bool PageRefSuppressed;
        public int InstructionStart;
        public int InstructionLength;
        public int BeginParagraph;
        public int Abandoned;
    }
}
