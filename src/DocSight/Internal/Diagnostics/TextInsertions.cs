using System.Text;

namespace DocSight.Internal.Diagnostics;

/// <summary>
/// Tracks the characters that DocSight writes and anydoc does not (a no-break hyphen, a symbol), so the
/// deviation sidecar can describe them as words. A written character changes the words around it: it
/// splits <c>wellknown</c> into <c>well-known</c>, and a letter fuses with its neighbours. The report
/// therefore names the whole run of word characters around the insertion, as anydoc and DocSight write it.
/// </summary>
/// <remarks>Only the diagnostics path uses this type. It allocates freely.</remarks>
internal sealed class TextInsertions
{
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

            int runStart = start;
            while (runStart > 0)
            {
                if (inserted[runStart - 1])
                {
                    runStart--;
                    continue;
                }

                Rune.DecodeLastFromUtf8(text[..runStart], out Rune previous, out int previousWidth);
                if (!IsWord(previous))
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
                if (!IsWord(next))
                {
                    break;
                }

                runEnd += nextWidth;
            }

            Array.Fill(reported, true, runStart, runEnd - runStart);
            Describe(text[runStart..runEnd], inserted.AsSpan(runStart, runEnd - runStart), rule, recorder);
        }

        _insertions.Clear();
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

    private static bool IsWord(Rune rune) => Rune.IsLetterOrDigit(rune) || rune.Value == '_';
}
