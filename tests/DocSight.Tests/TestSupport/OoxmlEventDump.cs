using System.Text;
using DocSight.Internal.Xml;

namespace DocSight.Tests.TestSupport;

/// <summary>Renders the events of an <see cref="OoxmlReader"/> as indented text, for tests.</summary>
/// <remarks>
/// One line per event, indented two spaces per nesting level: <c>&lt;W:p&gt;</c> for a start,
/// <c>&lt;/W:p&gt;</c> for an end, <c>&lt;/W:p&gt;!</c> for a repaired end, and the quoted raw text for
/// adjacent text events, which the dump joins into one line.
/// </remarks>
internal static class OoxmlEventDump
{
    /// <summary>Reads <paramref name="reader"/> to its end and returns the events, one per line.</summary>
    public static string Create(OoxmlReader reader)
    {
        var text = new StringBuilder();
        var pendingText = new List<byte>();
        int pendingDepth = 0;
        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.Text)
            {
                pendingDepth = reader.Depth;
                pendingText.AddRange(reader.Text);
                continue;
            }

            FlushText(text, pendingText, pendingDepth);
            text.Append(' ', reader.Depth * 2).Append(reader.Kind == OoxmlEventKind.Start ? "<" : "</")
                .Append(reader.Namespace).Append(':').Append(Encoding.UTF8.GetString(reader.LocalName)).Append('>');
            if (reader.Kind == OoxmlEventKind.End && reader.IsRepaired)
            {
                text.Append('!');
            }

            text.Append('\n');
        }

        FlushText(text, pendingText, pendingDepth);
        return text.ToString();
    }

    private static void FlushText(StringBuilder output, List<byte> pendingText, int depth)
    {
        if (pendingText.Count == 0)
        {
            return;
        }

        output.Append(' ', depth * 2).Append('"').Append(Encoding.UTF8.GetString(pendingText.ToArray())).Append('"').Append('\n');
        pendingText.Clear();
    }
}
