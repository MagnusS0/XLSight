using System.Buffers;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DocSight.Internal.Diagnostics;

/// <summary>
/// Counts the Markdown markup and the literal delimiters that the writer produces, for the <c>stats</c> line of the deviation sidecar.
/// The parity tool compares the counts with a parse of the output (<c>emphasis_unpaired</c>, <c>markup_mismatch</c>, <c>literal_consumed</c>).
/// </summary>
/// <remarks>
/// <para>
/// Only the diagnostics path holds a tally: the unit buffers of a conversion without a recorder carry <see langword="null"/>, so the
/// product path pays one null test where the renderer writes a marker, a link or a run of text.
/// </para>
/// <para>
/// A table cell is rendered to text first, and the text may be dropped afterwards, so the counts of a cell wait in a piece until the table
/// writer says whether the text went into the table buffer (<see cref="CommitPiece"/>) or not (<see cref="DropPiece"/>).
/// </para>
/// <para>
/// The first cell of a table that may be a layout container is rendered twice, as blocks (a log of units) and as a cell of the table buffer
/// (MD-TBL-08). One of the two renderings is thrown away when the table is decided. While <see cref="BeginCapture"/> is active the counts of
/// each rendering are kept apart, and <see cref="EndCapture"/> keeps the counts of the one that stays. The cells of a table nested in that
/// first cell stay either way: their lines are blocks of the log in a layout container, and text of the cell otherwise.
/// </para>
/// </remarks>
internal sealed class MarkupTally
{
    private static readonly SearchValues<byte> s_literals = SearchValues.Create("*_~`[$"u8);

    private Counts _total;
    private Counts _blocks;
    private Counts _ownCells;
    private Counts _nestedCells;
    private Counts _piece;
    private bool _capturing;
    private bool _inCell;

    /// <summary>The counts of one rendering.</summary>
    [StructLayout(LayoutKind.Auto)]
    internal struct Counts
    {
        /// <summary>Opening markers of bold, italic and strikethrough written.</summary>
        public int Strong, Em, Strike;

        /// <summary>Links, images and code spans written.</summary>
        public int Links, Images, CodeSpans;

        /// <summary>Inline equations written as <c>$...$</c>.</summary>
        public int MathInline;

        /// <summary>Display equations written as <c>$$</c> blocks.</summary>
        public int MathDisplay;

        /// <summary>Runs that lost all their emphasis because their markers could not pair as written (MD-INL-10). Informational: the parity check does not compare it.</summary>
        public int EmphasisDropped;

        /// <summary>Literal <c>*</c>, <c>_</c>, <c>~</c>, <c>`</c>, <c>[</c> and <c>$</c> written as text, escaped or not.</summary>
        public int Star, Underscore, Tilde, Backtick, Bracket, Dollar;

        /// <summary>Adds <paramref name="other"/> to these counts.</summary>
        public void Add(in Counts other)
        {
            Strong += other.Strong;
            Em += other.Em;
            Strike += other.Strike;
            Links += other.Links;
            Images += other.Images;
            CodeSpans += other.CodeSpans;
            MathInline += other.MathInline;
            MathDisplay += other.MathDisplay;
            EmphasisDropped += other.EmphasisDropped;
            Star += other.Star;
            Underscore += other.Underscore;
            Tilde += other.Tilde;
            Backtick += other.Backtick;
            Bracket += other.Bracket;
            Dollar += other.Dollar;
        }
    }

    /// <summary>Gets the counts of everything that is part of the output.</summary>
    internal Counts Total => _total;

    private ref Counts Target => ref (_inCell ? ref _piece : ref (_capturing ? ref _blocks : ref _total));

    /// <summary>Starts to keep the two renderings of a layout candidate apart.</summary>
    public void BeginCapture()
    {
        _capturing = true;
        _blocks = default;
        _ownCells = default;
        _nestedCells = default;
    }

    /// <summary>Ends the capture and keeps the counts of one rendering: the blocks of the log when it is replayed, the cell of the table buffer when it is discarded.</summary>
    /// <param name="keepBlocks">Whether the logged blocks stay in the output.</param>
    public void EndCapture(bool keepBlocks)
    {
        if (!_capturing)
        {
            return;
        }

        _capturing = false;
        _total.Add(_nestedCells);
        _total.Add(keepBlocks ? _blocks : _ownCells);
        _blocks = default;
        _ownCells = default;
        _nestedCells = default;
    }

    /// <summary>Sets whether the text that is rendered now is the text of a table cell. Its counts wait in a piece.</summary>
    public void SetCell(bool inCell) => _inCell = inCell;

    /// <summary>Adds the counts of the cell text that went into the table buffer.</summary>
    /// <param name="nested">Whether the cell belongs to a table inside the table that is captured.</param>
    public void CommitPiece(bool nested)
    {
        if (!_capturing)
        {
            _total.Add(_piece);
        }
        else if (nested)
        {
            _nestedCells.Add(_piece);
        }
        else
        {
            _ownCells.Add(_piece);
        }

        _piece = default;
    }

    /// <summary>Forgets the counts of the cell text that the table writer dropped.</summary>
    public void DropPiece() => _piece = default;

    /// <summary>Gets the counts that the current target holds, so that a rendering that is repeated can start from them again.</summary>
    public Counts Snapshot() => Target;

    /// <summary>Sets the counts of the current target back to a snapshot that was taken while the same target was current.</summary>
    /// <param name="snapshot">The value that <see cref="Snapshot"/> returned.</param>
    public void Restore(in Counts snapshot) => Target = snapshot;

    /// <summary>Counts an opening emphasis marker.</summary>
    /// <param name="strong"><see langword="true"/> for <c>**</c>.</param>
    /// <param name="strike"><see langword="true"/> for <c>~~</c>. A marker that is neither is <c>*</c>.</param>
    public void Emphasis(bool strong, bool strike)
    {
        ref Counts counts = ref Target;
        if (strike)
        {
            counts.Strike++;
        }
        else if (strong)
        {
            counts.Strong++;
        }
        else
        {
            counts.Em++;
        }
    }

    /// <summary>Counts the runs that lost all their emphasis to a repair.</summary>
    /// <param name="runs">The number of runs.</param>
    public void EmphasisDropped(int runs) => Target.EmphasisDropped += runs;

    /// <summary>Counts a link.</summary>
    public void Link() => Target.Links++;

    /// <summary>Counts an image.</summary>
    public void Image() => Target.Images++;

    /// <summary>Counts an inline equation.</summary>
    public void MathInline() => Target.MathInline++;

    /// <summary>Counts a display equation.</summary>
    public void MathDisplay() => Target.MathDisplay++;

    /// <summary>Counts a code span.</summary>
    public void CodeSpan() => Target.CodeSpans++;

    /// <summary>Counts the literal delimiters in text that is written as text.</summary>
    /// <param name="text">The text before it is escaped.</param>
    public void Literals(ReadOnlySpan<byte> text)
    {
        int at = text.IndexOfAny(s_literals);
        if (at < 0)
        {
            return;
        }

        ref Counts counts = ref Target;
        foreach (byte b in text[at..])
        {
            Literal(ref counts, (char)b);
        }
    }

    /// <summary>Counts one literal delimiter, such as the bracket of a check box.</summary>
    public void Literal(char c) => Literal(ref Target, c);

    /// <summary>Counts the truncation notice <c>&gt; **[DocSight: output truncated at N bytes]**</c>: a bold marker and a bracket.</summary>
    public void TruncationNotice()
    {
        _total.Strong++;
        _total.Bracket++;
    }

    /// <summary>Writes the <c>stats</c> line.</summary>
    /// <param name="writer">The JSON writer. The caller ends the line.</param>
    public void Write(Utf8JsonWriter writer)
    {
        Counts c = _total;
        writer.WriteStartObject();
        writer.WriteString("kind", "stats");
        writer.WriteString("rule", "MD-INL-01");
        writer.WriteNumber("strong", c.Strong);
        writer.WriteNumber("em", c.Em);
        writer.WriteNumber("strike", c.Strike);
        writer.WriteNumber("links", c.Links);
        writer.WriteNumber("images", c.Images);
        writer.WriteNumber("code_spans", c.CodeSpans);
        writer.WriteNumber("emphasis_dropped", c.EmphasisDropped);
        writer.WriteNumber("math_inline", c.MathInline);
        writer.WriteNumber("math_display", c.MathDisplay);
        writer.WriteStartObject("literals");
        writer.WriteNumber("*", c.Star);
        writer.WriteNumber("_", c.Underscore);
        writer.WriteNumber("~", c.Tilde);
        writer.WriteNumber("`", c.Backtick);
        writer.WriteNumber("[", c.Bracket);
        writer.WriteNumber("$", c.Dollar);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void Literal(ref Counts counts, char c)
    {
        switch (c)
        {
            case '*':
                counts.Star++;
                break;
            case '_':
                counts.Underscore++;
                break;
            case '~':
                counts.Tilde++;
                break;
            case '`':
                counts.Backtick++;
                break;
            case '[':
                counts.Bracket++;
                break;
            case '$':
                counts.Dollar++;
                break;
            default:
                break;
        }
    }
}
