using System.Globalization;
using System.Text;

namespace DocSight.Internal.Diagnostics;

/// <summary>
/// Tracks the characters that DocSight writes and anydoc does not (a no-break hyphen, a symbol), so the
/// deviation sidecar can describe them as words. A written character changes the words around it: it
/// splits <c>wellknown</c> into <c>well-known</c>, and a letter fuses with its neighbours. The report
/// therefore names the whole whitespace-delimited word around the insertion, as anydoc and DocSight write it.
/// A no-break hyphen that does not join two word characters changes no word, so it gets no entry.
/// </summary>
/// <remarks>Only the diagnostics path uses this type. It allocates freely.</remarks>
internal sealed class TextInsertions
{
    private const string HyphenRule = "MD-INL-06";

    private readonly List<(int Start, int Length, string Rule)> _insertions = [];

    /// <summary>Records an insertion at a position of the paragraph text.</summary>
    /// <param name="start">The byte offset of the inserted text in the paragraph buffer.</param>
    /// <param name="length">The length of the inserted text in bytes.</param>
    /// <param name="rule">The contract rule that causes the difference.</param>
    public void Add(int start, int length, string rule) => _insertions.Add((start, length, rule));

    /// <summary>Forgets all insertions.</summary>
    public void Clear() => _insertions.Clear();

    /// <summary>Writes one entry for each run of word characters that contains an insertion, then forgets the insertions.</summary>
    /// <param name="text">The paragraph text that the insertions refer to.</param>
    /// <param name="recorder">The recorder that receives the entries.</param>
    public void Report(ReadOnlySpan<byte> text, DeviationRecorder recorder)
    {
        var inserted = new bool[text.Length];
        foreach ((int start, int length, _) in _insertions)
        {
            if (start + length <= text.Length)
            {
                Array.Fill(inserted, true, start, length);
            }
        }

        var reported = new bool[text.Length];
        foreach ((int start, int length, string rule) in _insertions)
        {
            if (start + length > text.Length || reported[start])
            {
                continue;
            }

            // A no-break hyphen at a word edge leaves the same word on both sides of the comparison.
            if (string.Equals(rule, HyphenRule, StringComparison.Ordinal) && !JoinsWords(text, inserted, start, length))
            {
                continue;
            }

            (int runStart, int runEnd) = WordAround(text, inserted, start, length);
            Array.Fill(reported, true, runStart, runEnd - runStart);
            Describe(text[runStart..runEnd], inserted.AsSpan(runStart, runEnd - runStart), rule, recorder);
        }

        _insertions.Clear();
    }

    // The report names the whole whitespace-delimited word, with its punctuation and marks,
    // because the parity comparison removes and adds whole words.
    private static (int Start, int End) WordAround(ReadOnlySpan<byte> text, ReadOnlySpan<bool> inserted, int start, int length)
    {
        int runStart = start;
        while (runStart > 0)
        {
            if (inserted[runStart - 1])
            {
                runStart--;
                continue;
            }

            Rune.DecodeLastFromUtf8(text[..runStart], out Rune previous, out int previousWidth);
            if (Rune.IsWhiteSpace(previous))
            {
                break;
            }

            runStart -= previousWidth;
        }

        int runEnd = start + length;
        while (runEnd < text.Length)
        {
            if (inserted[runEnd])
            {
                runEnd++;
                continue;
            }

            Rune.DecodeFromUtf8(text[runEnd..], out Rune next, out int nextWidth);
            if (Rune.IsWhiteSpace(next))
            {
                break;
            }

            runEnd += nextWidth;
        }

        return (runStart, runEnd);
    }

    private static void Describe(ReadOnlySpan<byte> run, ReadOnlySpan<bool> inserted, string rule, DeviationRecorder recorder)
    {
        var anydoc = new List<byte>(run.Length);
        for (int i = 0; i < run.Length; i++)
        {
            if (!inserted[i])
            {
                anydoc.Add(run[i]);
            }
        }

        string ours = Encoding.UTF8.GetString(run);
        string theirs = Encoding.UTF8.GetString([.. anydoc]);
        if (theirs.Length == 0)
        {
            if (ours.Any(char.IsLetterOrDigit))
            {
                recorder.Added(rule, run);
            }
        }
        else if (ours.Any(char.IsLetterOrDigit))
        {
            recorder.Replaced(rule, theirs, ours);
        }
    }

    private static bool JoinsWords(ReadOnlySpan<byte> text, ReadOnlySpan<bool> inserted, int start, int length)
    {
        int end = start + length;
        if (start == 0 || end >= text.Length)
        {
            return false;
        }

        if (!inserted[start - 1])
        {
            Rune.DecodeLastFromUtf8(text[..start], out Rune previous, out _);
            if (!IsWord(previous))
            {
                return false;
            }
        }

        if (!inserted[end])
        {
            Rune.DecodeFromUtf8(text[end..], out Rune next, out _);
            if (!IsWord(next))
            {
                return false;
            }
        }

        return true;
    }

    // Combining marks belong to the word: a decomposed accent must not end it.
    private static bool IsWord(Rune rune) =>
        Rune.IsLetterOrDigit(rune)
        || rune.Value == '_'
        || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
}
