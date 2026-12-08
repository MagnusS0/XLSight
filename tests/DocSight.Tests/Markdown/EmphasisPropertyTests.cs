using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;

namespace DocSight.Tests.Markdown;

// MD-INL-10: whatever the styles, punctuation and neighbours of the runs are, the markers that DocSight writes pair, and no literal character pairs
// with them. A renderer check outside the repository pairs the written markers with markdown-it and cmark-gfm. These tests make the cases, assert what no renderer is needed for (the text
// changes only by markers and backslashes), and write the cases to the file that DOCSIGHT_EMPHASIS_CASES names:
//
//   F=$(mktemp); DOCSIGHT_EMPHASIS_CASES=$F DOCSIGHT_EMPHASIS_COUNT=100000 dotnet test --project tests/DocSight.Tests/DocSight.Tests.csproj \
//       --filter-method "*MD_INL_10_GeneratedRunsKeepTheTextAndWriteMarkersThatThePythonCheckPairs"
public sealed partial class EmphasisPropertyTests
{
    private const string Heading = "<w:pStyle w:val=\"Heading1\"/>";
    private const string Break = "<w:r><w:br/></w:r>";

    private static readonly string[] s_styles = ["", "<w:b/>", "<w:i/>", "<w:strike/>", "<w:b/><w:i/>", "<w:b/><w:strike/>", "<w:i/><w:strike/>", "<w:b/><w:i/><w:strike/>"];

    private static readonly string[] s_words = ["a", "bc", "word", "x1", "7", "É", "я", "Ab"];

    private static readonly string[] s_marks =
    [
        ".", ",", ":", ";", "!", "?", "(", ")", "[", "]", "{", "}", "\"", "'", "“", "”", "‘", "’", "-", "–", "/", "\\", "@", "#", "%", "&", "+", "=", "<", ">", "|", "^", "~", "*", "_", "`", "$", "…", "**", "~~",
    ];

    private static readonly string[] s_symbols = ["€", "©", "→", "×", "¢"];

    private static readonly string s_styleDefinitions = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

    [GeneratedRegex(@"<a id=""[^""]*""></a>|<br>|\[\^1\]", RegexOptions.None, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex Markup();

    [GeneratedRegex(@"\s+", RegexOptions.None, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex WhiteSpace();

    private sealed record Case(string Container, string Body, string Expected, bool HasAnchor, List<(string Text, string Style)> Runs);

    private static readonly char[] s_runCharacters = ['*', '_', '~', '`', '$'];

    private static string Token(Random random)
    {
        int pick = random.Next(100);
        if (pick < 6)
        {
            // A long run of one delimiter, which a small paragraph buffer splits across pieces.
            return new string(s_runCharacters[random.Next(s_runCharacters.Length)], random.Next(3, 301));
        }

        if (pick < 42)
        {
            return s_words[random.Next(s_words.Length)];
        }

        if (pick < 78)
        {
            return s_marks[random.Next(s_marks.Length)];
        }

        if (pick < 88)
        {
            return s_symbols[random.Next(s_symbols.Length)];
        }

        return pick < 96 ? " " : " ";
    }

    private static string RunText(Random random)
    {
        var text = new StringBuilder();
        int count = random.Next(1, 4);
        for (int i = 0; i < count; i++)
        {
            text.Append(Token(random));
        }

        return text.ToString();
    }

    private const string Equation = "<m:oMath><m:r><m:t>x</m:t></m:r></m:oMath>";

    // Between two runs: a break, an anchor, a note reference, a check box or an equation, or nothing. Returns whether it added an anchor.
    private static bool AppendMarkup(Random random, StringBuilder body, List<(string Text, string Style)> written)
    {
        switch (random.Next(100))
        {
            case < 8:
                body.Append(Break);
                written.Add((" ", ""));
                break;
            case < 16:
                body.Append(BookmarkStart("x"));
                return true;
            case < 22:
                body.Append(FootnoteRef(1));
                break;
            case < 26:
                body.Append(Sdt("<w14:checkbox><w14:checked w14:val=\"0\"/></w14:checkbox>", R("☐")));
                written.Add(("[ ]", ""));
                break;
            case < 34:
                body.Append(Equation);
                written.Add(("$x$", ""));
                break;
            default:
                break;
        }

        return false;
    }

    // A paragraph (or heading) of runs with styles, and between them breaks, anchors, note references, check boxes and links. Returns the XML and the text that it holds.
    private static Case MakeCase(Random random)
    {
        var body = new StringBuilder();
        var written = new List<(string Text, string Style)>();
        int runs = random.Next(1, 7);
        bool anchor = false;
        int linkLeft = 0;
        for (int i = 0; i < runs; i++)
        {
            anchor |= AppendMarkup(random, body, written);

            if (linkLeft == 0 && random.Next(100) < 14)
            {
                linkLeft = random.Next(1, 3);
                body.Append("<w:hyperlink r:id=\"rId1\">");
            }

            string text = RunText(random);
            if (linkLeft > 0 && string.IsNullOrWhiteSpace(text))
            {
                // Link text that is only white space writes the destination as text (MD-LNK-03), which is no text of the document.
                text += "a";
            }

            string style = s_styles[random.Next(s_styles.Length)];
            body.Append(R(text, style));
            written.Add((text, style));
            if (linkLeft > 0 && --linkLeft == 0)
            {
                body.Append("</w:hyperlink>");
            }
        }

        if (linkLeft > 0)
        {
            body.Append("</w:hyperlink>");
        }

        bool heading = random.Next(5) == 0;
        string paragraph = heading ? PWith(Heading, body.ToString()) : P(body.ToString());
        return new Case(heading ? "heading" : "paragraph", paragraph, string.Concat(written.Select(static w => w.Text)), anchor, written);
    }

    // Every fourth case runs with a paragraph buffer of 160 bytes, which ends a piece inside a long run of delimiters.
    private static (string Markdown, JsonElement Stats) Render(Case made, DocxLimits? limits = null)
    {
        string body = (made.HasAnchor ? P(BookmarkLink("x", R("ref"))) : "") + made.Body;
        byte[] docx = DocxWithNotes(
            body,
            footnotes: NotesXml.Footnotes(Separators() + TextNote(1, "n")),
            styles: s_styleDefinitions,
            links: [("rId1", "http://x/")]);
        (string markdown, string[] sidecar) = ConvertWithStats(docx, limits);
        JsonElement stats = default;
        foreach (string line in sidecar)
        {
            if (line.Contains("\"stats\"", StringComparison.Ordinal))
            {
                stats = JsonDocument.Parse(line).RootElement.Clone();
            }
        }

        return (markdown, stats);
    }

    private static string Unescape(string markdown)
    {
        var text = new StringBuilder();
        for (int i = 0; i < markdown.Length; i++)
        {
            if (markdown[i] == '\\' && i + 1 < markdown.Length && !char.IsAsciiLetterOrDigit(markdown[i + 1]) && markdown[i + 1] != '\n')
            {
                text.Append(markdown[++i]);
            }
            else if (string.CompareOrdinal(markdown, i, "&amp;", 0, 5) == 0)
            {
                text.Append('&');
                i += 4;
            }
            else
            {
                text.Append(markdown[i]);
            }
        }

        return text.ToString();
    }

    // The text of the paragraph that the case made: without the paragraph that holds the link to the anchor and without the note definitions.
    private static string Paragraph(string markdown, bool hasAnchor)
    {
        string text = markdown;
        if (hasAnchor)
        {
            text = text[(text.IndexOf("\n\n", StringComparison.Ordinal) + 2)..];
        }

        if (text.StartsWith("[^1]: ", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        int definitions = text.IndexOf("\n\n[^1]: ", StringComparison.Ordinal);
        return definitions >= 0 ? text[..definitions] : text.TrimEnd('\n');
    }

    // Link text and destination are Markdown, not text: the destination http://x/ of a link goes, so that only the words stay.
    private static string Words(string markdown) =>
        WhiteSpace().Replace(Markup().Replace(Unescape(markdown).Replace("](http://x/)", "]", StringComparison.Ordinal).Replace("\\\n", " ", StringComparison.Ordinal), " "), " ").Trim();

    // Markers, link brackets and white space are what the conversion may add, move or drop. Everything else must stay.
    private static string Squash(string text) =>
        string.Concat(text.Where(static c => !char.IsWhiteSpace(c) && c is not ('*' or '~' or '[' or ']')));

    [Fact]
    public void MD_INL_10_GeneratedRunsKeepTheTextAndWriteMarkersThatThePythonCheckPairs()
    {
        int count = int.TryParse(Environment.GetEnvironmentVariable("DOCSIGHT_EMPHASIS_COUNT"), CultureInfo.InvariantCulture, out int n) ? n : 3000;
        string? path = Environment.GetEnvironmentVariable("DOCSIGHT_EMPHASIS_CASES");
        using StreamWriter? dump = string.IsNullOrEmpty(path) ? null : new StreamWriter(path, append: false, new UTF8Encoding(false));
        var failures = new List<string>();
        for (int seed = 0; seed < count; seed++)
        {
            var random = new Random(seed);
            Case made = MakeCase(random);
            (string markdown, JsonElement stats) = Render(made, seed % 4 == 0 ? new DocxLimits { ParagraphBufferBytes = 160 } : null);
            string paragraph = Paragraph(markdown, made.HasAnchor);
            string actual = Words(paragraph.StartsWith("# ", StringComparison.Ordinal) ? paragraph[2..] : paragraph);
            string want = WhiteSpace().Replace(made.Expected, " ").Trim();

            // The text of the paragraph changes only by the markers (and the backslashes, and white space).
            string bare = Squash(actual);
            string wantBare = Squash(want);
            if (!string.Equals(bare, wantBare, StringComparison.Ordinal))
            {
                failures.Add($"seed {seed}: {markdown.Replace("\n", "\\n", StringComparison.Ordinal)} holds {bare} and not {wantBare}");
            }

            if (dump is not null)
            {
                dump.WriteLine(JsonSerializer.Serialize(new
                {
                    seed,
                    container = made.Container,
                    anchor = made.HasAnchor,
                    expected = want,
                    markdown,
                    strong = stats.GetProperty("strong").GetInt32(),
                    em = stats.GetProperty("em").GetInt32(),
                    strike = stats.GetProperty("strike").GetInt32(),
                    dropped = stats.GetProperty("emphasis_dropped").GetInt32(),
                    runs = made.Runs.Select(static r => new { text = r.Text, bold = r.Style.Contains("<w:b/>", StringComparison.Ordinal), italic = r.Style.Contains("<w:i/>", StringComparison.Ordinal), strike = r.Style.Contains("<w:strike/>", StringComparison.Ordinal) }),
                }));
            }
        }

        Assert.True(failures.Count == 0, string.Join('\n', failures.Take(10)));
    }
}
