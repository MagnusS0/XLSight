using DocSight.Internal.Styles;
using DocSight.Internal.Xml;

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

    extension(OoxmlReader reader)
    {
        /// <summary>Gets the number of repairs made to damaged nesting: the sum of the four repair counters.</summary>
        public int RepairCount => reader.StrayEndTagCount + reader.MismatchedEndTagCount + reader.AutoClosedElementCount + reader.UnclosedAtEndCount;
    }
}
