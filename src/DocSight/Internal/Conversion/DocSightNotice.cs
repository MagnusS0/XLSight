using System.Globalization;
using System.Text;
using Sight.Common.Markdown;

namespace DocSight.Internal.Conversion;

/// <summary>The truncation notice of DocSight (MD-DOC-06). Its text names the limit and nothing else.</summary>
internal static class DocSightNotice
{
    /// <summary>Creates the notice for an output limit.</summary>
    /// <param name="maxBytes">The output limit in bytes.</param>
    public static NoticeFormatter For(long maxBytes) =>
        new FixedNotice(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"> **[DocSight: output truncated at {maxBytes} bytes]**\n")));
}
