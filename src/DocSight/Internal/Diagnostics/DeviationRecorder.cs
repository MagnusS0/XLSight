using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DocSight.Internal.Diagnostics;

/// <summary>
/// Writes the deviation sidecar: one JSON line for each place where DocSight differs from anydoc
/// as the Markdown contract allows. Only tests and the corpus tool use it, so product code paths
/// hold a <see langword="null"/> recorder and call it only on rare paths.
/// </summary>
/// <remarks>
/// <para>
/// Each line is a JSON object with the rule, the kind of deviation and the text it concerns. Consecutive dropped spans of
/// one rule join into one entry until <see cref="VisibleText"/> or <see cref="EndParagraph"/>.
/// An entry holds at most <see cref="MaxEntryTextBytes"/> bytes of text, so a longer span becomes
/// several entries. A span joins its fragments as they are, so two runs that the document splits inside a word give one word, and a
/// space appears only where the text has one.
/// </para>
/// <para>
/// A recorder created with <c>writeStats</c> also counts the markup that the writer produces and writes one <c>stats</c> line when it is
/// disposed (see <see cref="MarkupTally"/>). The line is data for the structural check of the parity tool, not a deviation.
/// </para>
/// </remarks>
internal sealed class DeviationRecorder : IDisposable
{
    /// <summary>The most bytes of text that one entry holds.</summary>
    public const int MaxEntryTextBytes = 4096;

    private readonly Stream _output;
    private readonly Utf8JsonWriter _writer;
    private readonly StringBuilder _pending = new();
    private string? _pendingRule;
    private bool _noteDropped;

    /// <summary>Creates a recorder that writes JSON lines to <paramref name="output"/>.</summary>
    /// <param name="output">The sidecar stream. The caller keeps ownership.</param>
    /// <param name="writeStats">Whether to count the markup that the writer produces and to write the <c>stats</c> line at the end.</param>
    public DeviationRecorder(Stream output, bool writeStats = false)
    {
        _output = output;
        Tally = writeStats ? new MarkupTally() : null;
        _writer = new Utf8JsonWriter(output, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>Gets the counts for the <c>stats</c> line, or <see langword="null"/> when the recorder writes none.</summary>
    public MarkupTally? Tally { get; }

    /// <summary>Reports text that anydoc writes and DocSight drops. Calls for the same rule in a row join into one span.</summary>
    /// <param name="rule">The contract rule that causes the difference.</param>
    /// <param name="text">The dropped words as UTF-8.</param>
    public void Dropped(string rule, ReadOnlySpan<byte> text)
    {
        if (_pendingRule is not null && !string.Equals(_pendingRule, rule, StringComparison.Ordinal))
        {
            FlushPending(feature: null, delta: 0);
        }

        // The fragments join as they are: the document may split a word between two runs, and white space is already in the text where the
        // source has it. White space alone only separates the words around it.
        string fragment = Encoding.UTF8.GetString(text);
        if (string.IsNullOrWhiteSpace(fragment))
        {
            Gap();
            return;
        }

        _pendingRule = rule;
        _noteDropped = true;
        _pending.Append(fragment);
    }

    /// <summary>
    /// Reports white space or a break that DocSight writes between two spans of dropped text. The words on both sides stay apart, as in the source,
    /// although the gap itself is not part of a dropped span.
    /// </summary>
    public void Gap()
    {
        if (_pending.Length > 0)
        {
            _pending.Append(' ');
        }
    }

    /// <summary>Starts to read a note that DocSight does not write, to report the words in it that anydoc writes.</summary>
    public void BeginNote()
    {
        FlushPending(feature: null, delta: 0);
        _noteDropped = false;
    }

    /// <summary>
    /// Ends the read of a note that DocSight does not write. When the read reported words, anydoc writes the note and DocSight does not, so the
    /// last entry also carries <c>footnote_defs -1</c>.
    /// </summary>
    /// <param name="rule">The contract rule that drops the note.</param>
    /// <returns><see langword="true"/> when the note had words that were reported.</returns>
    public bool EndDroppedNote(string rule)
    {
        if (!_noteDropped)
        {
            FlushPending(feature: null, delta: 0);
            return false;
        }

        _noteDropped = false;
        if (_pendingRule is not null)
        {
            FlushPending("footnote_defs", -1);
        }
        else
        {
            Structure(rule, "footnote_defs", -1);
        }

        return true;
    }

    /// <summary>Reports that DocSight appended visible text, which ends the joining of dropped spans.</summary>
    public void VisibleText() => FlushPending(feature: null, delta: 0);

    /// <summary>Ends the joining of dropped spans without reporting text. A story break calls it, so that a dropped span before the break does not join one after it.</summary>
    public void EndSpan() => FlushPending(feature: null, delta: 0);

    /// <summary>
    /// Ends a paragraph. A paragraph that lost all its text to dropped spans also changes a block count,
    /// which the last pending entry carries.
    /// </summary>
    /// <param name="hasVisibleContent">Whether the paragraph produced any output.</param>
    /// <param name="feature">The parity feature that loses one block when the paragraph vanishes, such as <c>paragraphs</c> or <c>h2</c>, or <see langword="null"/> for a paragraph in a table cell, which is no block.</param>
    public void EndParagraph(bool hasVisibleContent, string? feature)
    {
        if (hasVisibleContent || _pendingRule is null || feature is null)
        {
            FlushPending(feature: null, delta: 0);
        }
        else
        {
            FlushPending(feature, delta: -1);
        }
    }

    /// <summary>Reports text that DocSight writes and anydoc does not.</summary>
    public void Added(string rule, ReadOnlySpan<byte> text)
    {
        FlushPending(feature: null, delta: 0);
        WriteText(rule, "added-text", Encoding.UTF8.GetString(text), with: null, feature: null, delta: 0);
    }

    /// <summary>Reports text that anydoc writes and DocSight writes differently at the same place.</summary>
    /// <param name="rule">The contract rule that causes the difference.</param>
    /// <param name="anydocText">The words anydoc writes.</param>
    /// <param name="ourText">The words DocSight writes.</param>
    public void Replaced(string rule, string anydocText, string ourText)
    {
        FlushPending(feature: null, delta: 0);
        WriteText(rule, "replaced-text", anydocText, ourText, feature: null, delta: 0);
    }

    /// <summary>Reports a difference in a structure count without a text change.</summary>
    public void Structure(string rule, string feature, int delta)
    {
        FlushPending(feature: null, delta: 0);
        _writer.WriteStartObject();
        _writer.WriteString("rule", rule);
        _writer.WriteString("kind", "structure");
        _writer.WriteString("feature", feature);
        _writer.WriteNumber("delta", delta);
        _writer.WriteEndObject();
        EndLine();
    }

    /// <summary>Reports one equation that the converter met (a <c>math</c> line, for the equation diff of the parity tool).</summary>
    /// <param name="rule">The contract rule of the equation or of its case.</param>
    /// <param name="latex">The LaTeX that DocSight wrote, or empty when it wrote none.</param>
    /// <param name="caseName">What differs from a written equation: <c>hidden-run</c>, <c>dropped</c> or <c>limit</c>. <see langword="null"/> for a written equation.</param>
    /// <param name="display">Whether it is a display equation.</param>
    public void Math(string rule, ReadOnlySpan<byte> latex, string? caseName = null, bool display = false)
    {
        FlushPending(feature: null, delta: 0);
        _writer.WriteStartObject();
        _writer.WriteString("rule", rule);
        _writer.WriteString("kind", "math");
        _writer.WriteBoolean("display", display);
        if (!latex.IsEmpty)
        {
            // The parser of the output reads the source of the span: a bare '$' has a backslash and a line end is a space.
            var source = new StringBuilder();
            int backslashes = 0;
            foreach (char c in Encoding.UTF8.GetString(latex))
            {
                source.Append(c == '$' && backslashes % 2 == 0 ? "\\$" : c is '\n' or '\r' ? " " : c.ToString());
                backslashes = c == '\\' ? backslashes + 1 : 0;
            }

            _writer.WriteString("latex", source.ToString());
        }

        if (caseName is not null)
        {
            _writer.WriteString("case", caseName);
        }

        _writer.WriteEndObject();
        EndLine();
    }

    /// <summary>Writes any pending entry and flushes the stream.</summary>
    public void Dispose()
    {
        FlushPending(feature: null, delta: 0);
        if (Tally is { } tally)
        {
            tally.Write(_writer);
            EndLine();
        }

        _writer.Dispose();
        _output.Flush();
    }

    private void FlushPending(string? feature, int delta)
    {
        if (_pendingRule is null)
        {
            return;
        }

        string text = _pending.ToString().Trim();
        string rule = _pendingRule;
        _pending.Clear();
        _pendingRule = null;
        WriteText(rule, "dropped-text", text, with: null, feature, delta);
    }

    // A long span splits at a space where possible. The feature goes with the last piece.
    private void WriteText(string rule, string kind, string text, string? with, string? feature, int delta)
    {
        while (Encoding.UTF8.GetByteCount(text) > MaxEntryTextBytes)
        {
            int cut = MaxEntryTextBytes / 4;
            int space = text.LastIndexOf(' ', cut - 1);
            cut = space > 0 ? space : cut;
            if (char.IsHighSurrogate(text[cut - 1]))
            {
                cut--;
            }

            WriteEntry(rule, kind, text[..cut], with: null, feature: null, delta: 0);
            text = text[cut..].TrimStart();
        }

        WriteEntry(rule, kind, text, with, feature, delta);
    }

    private void WriteEntry(string rule, string kind, string text, string? with, string? feature, int delta)
    {
        _writer.WriteStartObject();
        _writer.WriteString("rule", rule);
        _writer.WriteString("kind", kind);
        _writer.WriteString("text", text);
        if (with is not null)
        {
            _writer.WriteString("with", with);
        }

        if (feature is not null)
        {
            _writer.WriteString("feature", feature);
            _writer.WriteNumber("delta", delta);
        }

        _writer.WriteEndObject();
        EndLine();
    }

    private void EndLine()
    {
        _writer.Flush();
        _output.WriteByte((byte)'\n');
        _writer.Reset(_output);
    }
}
