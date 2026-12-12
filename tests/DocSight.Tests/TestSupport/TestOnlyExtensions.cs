using DocSight.Internal.Styles;

namespace DocSight.Tests.TestSupport;

/// <summary>Read-outs that only tests need, kept out of the library.</summary>
internal static class TestOnlyExtensions
{
    extension(ResolvedRunProperties run)
    {
        public bool IsBold => (run.Effective & RunToggles.Bold) != RunToggles.None;

        public bool IsItalic => (run.Effective & RunToggles.Italic) != RunToggles.None;

        /// <summary>Gets a value indicating whether the run is struck through (<c>w:strike</c> or <c>w:dstrike</c>).</summary>
        public bool IsStrike => (run.Effective & RunToggles.Strike) != RunToggles.None;

        public bool IsCaps => (run.Effective & RunToggles.Caps) != RunToggles.None;

        /// <summary>Gets a value indicating whether the run is bold because the paragraph style or <c>docDefaults</c> make it bold.</summary>
        public bool IsBoldFromParagraphStyle => (run.Effective & run.ParagraphBase & RunToggles.Bold) != RunToggles.None;
    }
}
