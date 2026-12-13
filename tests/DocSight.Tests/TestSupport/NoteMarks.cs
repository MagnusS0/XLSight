using System.Text.RegularExpressions;

namespace DocSight.Tests.TestSupport;

/// <summary>Finds the note references <c>[^n]</c> and the definitions <c>[^n]:</c> in Markdown that DocSight wrote.</summary>
internal static partial class NoteMarks
{
    [GeneratedRegex(@"\[\^(?<n>\d+)\](?!:)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex ReferenceMark();

    [GeneratedRegex(@"^\[\^(?<n>\d+)\]:", RegexOptions.Multiline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex DefinitionMark();

    /// <summary>The numbers of the references, in order, one for each reference.</summary>
    public static string[] References(string markdown) => [.. ReferenceMark().Matches(markdown).Select(static m => m.Groups["n"].Value)];

    /// <summary>The numbers of the definitions, in order.</summary>
    public static string[] Definitions(string markdown) => [.. DefinitionMark().Matches(markdown).Select(static m => m.Groups["n"].Value)];

    /// <summary>The position of the first definition, or -1.</summary>
    public static int FirstDefinition(string markdown)
    {
        Match match = DefinitionMark().Match(markdown);
        return match.Success ? match.Index : -1;
    }
}
