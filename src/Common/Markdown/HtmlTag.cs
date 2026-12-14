namespace Sight.Common.Markdown;

/// <summary>An inline HTML tag that the renderer writes as it is, around the text that a caller appends between two tags.</summary>
internal enum HtmlTag : byte
{
    /// <summary><c>&lt;sup&gt;</c>.</summary>
    SuperscriptStart,

    /// <summary><c>&lt;/sup&gt;</c>.</summary>
    SuperscriptEnd,

    /// <summary><c>&lt;sub&gt;</c>.</summary>
    SubscriptStart,

    /// <summary><c>&lt;/sub&gt;</c>.</summary>
    SubscriptEnd,
}
