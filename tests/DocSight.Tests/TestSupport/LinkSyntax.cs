using Xunit;

namespace DocSight.Tests.TestSupport;

/// <summary>Checks the link syntax of Markdown that DocSight wrote.</summary>
internal static class LinkSyntax
{
    /// <summary>
    /// Asserts that every <c>[</c> that opens link text is closed by <c>](destination)</c> before the next one opens,
    /// so that the output ends with no open link. Escaped brackets and the anchors <c>&lt;a id="x"&gt;&lt;/a&gt;</c> do not count.
    /// </summary>
    /// <returns>The destinations of the links, in order.</returns>
    public static List<string> AssertBalanced(string markdown)
    {
        var destinations = new List<string>();
        bool inLabel = false;
        int i = 0;
        while (i < markdown.Length)
        {
            char c = markdown[i];
            if (c == '\\' && i + 1 < markdown.Length)
            {
                i += 2;
                continue;
            }

            if (c == '<' && markdown.AsSpan(i).StartsWith("<a id=\"", StringComparison.Ordinal))
            {
                i = markdown.IndexOf("</a>", i, StringComparison.Ordinal) + 4;
                continue;
            }

            if (c == '[')
            {
                Assert.False(inLabel, $"link text opens inside link text at {i}");
                inLabel = true;
            }
            else if (c == ']' && i + 1 < markdown.Length && markdown[i + 1] == '(' && inLabel)
            {
                int end = markdown[i + 2] == '<' ? markdown.IndexOf(">)", i + 2, StringComparison.Ordinal) + 1 : markdown.IndexOf(')', i + 2);
                Assert.True(end > i, $"destination of the link at {i} does not end");
                destinations.Add(markdown[(i + 2)..end].Trim('<', '>'));
                inLabel = false;
                i = end + 1;
                continue;
            }

            i++;
        }

        Assert.False(inLabel, "the output ends inside link text");
        return destinations;
    }
}
