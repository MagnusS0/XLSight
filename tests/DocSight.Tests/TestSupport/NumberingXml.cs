using System.Globalization;
using System.Text;

namespace DocSight.Tests.TestSupport;

/// <summary>Builds numbering parts and the paragraph properties that use them.</summary>
internal static class NumberingXml
{
    /// <summary>Wraps definitions and instances in <c>w:numbering</c>.</summary>
    public static string Part(string body) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:numbering xmlns:w="{DocxBuilder.TransitionalWordNamespace}">{body}</w:numbering>""";

    /// <summary>A <c>w:lvl</c>. Child order follows the schema: start, numFmt, lvlRestart, pStyle, isLgl, lvlText.</summary>
    public static string Level(
        int ilvl,
        string format = "decimal",
        string? text = null,
        int? start = null,
        string? pStyle = null,
        int? restart = null,
        bool legal = false)
    {
        var xml = new StringBuilder();
        xml.Append(CultureInfo.InvariantCulture, $"""<w:lvl w:ilvl="{ilvl}">""");
        if (start is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<w:start w:val="{start}"/>""");
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<w:numFmt w:val="{format}"/>""");
        if (restart is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<w:lvlRestart w:val="{restart}"/>""");
        }

        if (pStyle is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<w:pStyle w:val="{pStyle}"/>""");
        }

        if (legal)
        {
            xml.Append("<w:isLgl/>");
        }

        string defaultText = string.Equals(format, "bullet", StringComparison.Ordinal) ? "•" : $"%{ilvl + 1}.";
        xml.Append(CultureInfo.InvariantCulture, $"""<w:lvlText w:val="{text ?? defaultText}"/>""");
        return xml.Append("</w:lvl>").ToString();
    }

    /// <summary>Nine levels of one format, each with the default text for its level.</summary>
    public static string Levels(string format = "decimal") => string.Concat(Enumerable.Range(0, 9).Select(i => Level(i, format)));

    /// <summary>A <c>w:abstractNum</c> with the given level elements and extra children before the levels.</summary>
    public static string Abstract(int id, string levels, string links = "") =>
        $"""<w:abstractNum w:abstractNumId="{id}">{links}{levels}</w:abstractNum>""";

    /// <summary>A <c>w:num</c> with the given override elements.</summary>
    public static string Num(int numId, int abstractId, string overrides = "") =>
        $"""<w:num w:numId="{numId}"><w:abstractNumId w:val="{abstractId}"/>{overrides}</w:num>""";

    /// <summary>A <c>w:lvlOverride</c> with a start override, a replacement level, or both.</summary>
    public static string Override(int ilvl, int? startOverride = null, string? replacement = null) =>
        $"""<w:lvlOverride w:ilvl="{ilvl}">{(startOverride is null ? "" : $"""<w:startOverride w:val="{startOverride}"/>""")}{replacement}</w:lvlOverride>""";

    /// <summary>A numbering part with a bullet list as <c>numId</c> 1 and a decimal list as <c>numId</c> 2.</summary>
    public static string BulletAndDecimal() =>
        Part(Abstract(0, Levels("bullet")) + Abstract(1, Levels()) + Num(1, 0) + Num(2, 1));

    /// <summary>The <c>w:numPr</c> of a paragraph. Pass <see langword="null"/> to leave out an element.</summary>
    public static string NumPr(int? numId, int? ilvl = null) =>
        "<w:numPr>" + (ilvl is null ? "" : $"""<w:ilvl w:val="{ilvl}"/>""") + (numId is null ? "" : $"""<w:numId w:val="{numId}"/>""") + "</w:numPr>";
}
