using DocSight.Internal.Markdown;

namespace DocSight.Internal.Tables;

/// <summary>Writes code as an inline code span inside a table cell (MD-TBL-05, MD-TBL-07).</summary>
/// <remarks>
/// This is a port of <c>push_code_span</c> and <c>escape_cell_code_span</c> in <c>src/render/markdown/inline.rs</c> and
/// <c>escape.rs</c> of anydoc (https://github.com/firecrawl/anydoc, MIT).
/// </remarks>
internal static class CellCodeSpan
{
    /// <summary>Appends a code span.</summary>
    /// <param name="code">The code as UTF-8. Line ends become spaces.</param>
    /// <param name="unit">The buffer to append to.</param>
    public static void Write(ReadOnlySpan<byte> code, UnitBuffer unit)
    {
        int longestRun = 0;
        int run = 0;
        foreach (byte b in code)
        {
            run = b == (byte)'`' ? run + 1 : 0;
            longestRun = Math.Max(longestRun, run);
        }

        // The delimiter is the shortest run of backticks that is longer than every run in the code.
        int fence = longestRun + 1;
        unit.Tally?.CodeSpan();
        bool pad = code.Length > 0 && (code[0] == (byte)'`' || code[^1] == (byte)'`');
        WriteFence(unit, fence);
        if (pad)
        {
            unit.WriteByte((byte)' ');
        }

        // A row is split into cells before a code span is parsed, so a pipe ends the cell even inside the span. The escape
        // for the pipe is one backslash more than the run of backslashes before it, so that the run keeps its meaning.
        int backslashes = 0;
        foreach (byte b in code)
        {
            switch (b)
            {
                case (byte)'|':
                    for (int i = 0; i <= backslashes; i++)
                    {
                        unit.WriteByte((byte)'\\');
                    }

                    backslashes = 0;
                    unit.WriteByte(b);
                    break;
                case (byte)'\\':
                    backslashes++;
                    unit.WriteByte(b);
                    break;
                case (byte)'\n' or (byte)'\r':
                    backslashes = 0;
                    unit.WriteByte((byte)' ');
                    break;
                default:
                    backslashes = 0;
                    unit.WriteByte(b);
                    break;
            }
        }

        if (pad)
        {
            unit.WriteByte((byte)' ');
        }

        WriteFence(unit, fence);
    }

    private static void WriteFence(UnitBuffer unit, int length)
    {
        for (int i = 0; i < length; i++)
        {
            unit.WriteByte((byte)'`');
        }
    }
}
