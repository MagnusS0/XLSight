using System.Runtime.InteropServices;

namespace DocSight.Internal.Markdown;

/// <summary>
/// Walks the anchors of a paragraph buffer in order and writes each one as <c>&lt;a id="name"&gt;&lt;/a&gt;</c>
/// when the renderer reaches its position (MD-LNK-04).
/// </summary>
/// <remarks>
/// The renderer writes an anchor before the item it sits in front of. An anchor between two items
/// that the renderer merged into one run of text goes into that run by text offset, which is
/// why the escaper takes the cursor: the escaper decides each character as if the anchor were absent,
/// and writes the anchor between two characters.
/// </remarks>
[StructLayout(LayoutKind.Auto)]
internal ref struct AnchorCursor
{
    private readonly ReadOnlySpan<AnchorMark> _marks;
    private readonly ReadOnlySpan<byte> _aux;
    private int _next;
    private int _insideLimit;

    /// <summary>Creates a cursor over the anchors of a buffer.</summary>
    /// <param name="marks">The anchors, in order.</param>
    /// <param name="aux">The auxiliary area that holds the names.</param>
    public AnchorCursor(ReadOnlySpan<AnchorMark> marks, ReadOnlySpan<byte> aux)
    {
        _marks = marks;
        _aux = aux;
        _next = 0;
        _insideLimit = 0;
    }

    /// <summary>Gets the number of anchors that the cursor has written or passed.</summary>
    public readonly int Passed => _next;

    /// <summary>Gets or sets a value indicating whether the output is a table cell, where <c>|</c> in a name is written as an entity.</summary>
    public bool InTableCell { get; set; }

    /// <summary>Writes the anchors that sit before the item with the given index.</summary>
    public void WriteBeforeItem(int itemIndex, UnitBuffer unit)
    {
        while (_next < _marks.Length && _marks[_next].ItemIndex <= itemIndex)
        {
            WriteMark(_marks[_next++], unit);
        }
    }

    /// <summary>Sets the end of the run of text that the escaper is about to write. Anchors from this item on are not inside the run.</summary>
    public void SetRunEnd(int endItemIndex) => _insideLimit = endItemIndex;

    /// <summary>Writes the anchors inside the current run of text whose text offset is at or before <paramref name="offset"/>.</summary>
    public void WriteInsideUpTo(int offset, UnitBuffer unit)
    {
        while (_next < _marks.Length && _marks[_next].ItemIndex < _insideLimit && _marks[_next].Offset <= offset)
        {
            WriteMark(_marks[_next++], unit);
        }
    }

    /// <summary>Writes the anchors that are left inside the current run of text.</summary>
    public void WriteInsideRest(UnitBuffer unit)
    {
        while (_next < _marks.Length && _marks[_next].ItemIndex < _insideLimit)
        {
            WriteMark(_marks[_next++], unit);
        }
    }

    /// <summary>Writes all anchors that are left.</summary>
    public void WriteAll(UnitBuffer unit)
    {
        while (_next < _marks.Length)
        {
            WriteMark(_marks[_next++], unit);
        }
    }

    private readonly void WriteMark(AnchorMark mark, UnitBuffer unit)
    {
        unit.Write("<a id=\""u8);
        ReadOnlySpan<byte> name = _aux.Slice(mark.AuxStart, mark.AuxLength);
        foreach (byte b in name)
        {
            switch (b)
            {
                case (byte)'&':
                    unit.Write("&amp;"u8);
                    break;
                case (byte)'<':
                    unit.Write("&lt;"u8);
                    break;
                case (byte)'>':
                    unit.Write("&gt;"u8);
                    break;
                case (byte)'"':
                    unit.Write("&quot;"u8);
                    break;
                case (byte)'|' when InTableCell:
                    unit.Write("&#124;"u8);
                    break;
                default:
                    unit.WriteByte(b);
                    break;
            }
        }

        unit.Write("\"></a>"u8);
    }
}
