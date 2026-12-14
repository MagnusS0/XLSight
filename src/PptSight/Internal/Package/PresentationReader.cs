using System.Text;
using PptSight.Internal.Slides;
using PptSight.Internal.Xml;
using Sight.Common.Office;

namespace PptSight.Internal.Package;

/// <summary>
/// The pre-pass of the presentation part. One pass over <c>presentation.xml</c> reads the slide list, the section lists and
/// <c>firstSlideNum</c> and the bullets of <c>defaultTextStyle</c>; the relationships of the part give each slide its zip entry.
/// </summary>
/// <remarks>
/// <para>
/// The slide list is the <c>p:sldIdLst</c> that is a direct child of the root. <c>p14:sldIdLst</c> has the same local
/// name and lives inside a section, so the reader matches the namespace as well as the name. Sections are the
/// <c>p14:sectionLst</c> inside the <c>p:ext</c> whose <c>uri</c> is <c>{521415D9-36F7-43E2-AB2F-B90AF26B5E84}</c>. A
/// section gives membership only: it names the slide ids that belong to it, and the order of the slide list stays. A
/// slide that two sections list belongs to the first. The slide list sits before the extension list in the file, so every
/// id that a section names is known when the section is read.
/// </para>
/// <para>The relationships must fit the relationship limits, else the open fails: a dropped relationship would leave its slide without a part. An extension list that precedes the slide list has no sections, because a section names slide ids that must be known first.</para>
/// <para>The part is small by definition. A start tag that is larger than the tag limit fails the open.</para>
/// </remarks>
internal static class PresentationReader
{
    private static ReadOnlySpan<byte> SectionExtensionUri => "{521415D9-36F7-43E2-AB2F-B90AF26B5E84}"u8;

    /// <summary>Reads the presentation part and the relationships that name its slides.</summary>
    /// <param name="package">The package. Its main part is the presentation part.</param>
    /// <param name="budget">The inflate budget that the open charges.</param>
    /// <returns>The index.</returns>
    /// <exception cref="PptSightException">
    /// The part is not a presentation or is damaged (<see cref="PptSightErrorKind.InvalidPackage"/>), or it passes a limit
    /// (<see cref="PptSightErrorKind.LimitExceeded"/>).
    /// </exception>
    public static PresentationIndex Read(PptxPackage package, InflateBudget budget)
    {
        PptxLimits limits = package.Limits;
        string mainPath = package.MainPartPath;
        RelationshipTable relationships = package.ReadRelationships(mainPath, budget);
        if (relationships.DroppedByLimit)
        {
            throw new PptSightException(
                PptSightErrorKind.LimitExceeded,
                $"The relationships of the presentation part '{mainPath}' pass the limit of {limits.MaxRelationships} relationships or {limits.MaxRelationshipArenaBytes} bytes.");
        }

        using XmlPart part = package.OpenPart(mainPath, limits.MaxAuxiliaryPartBytes, budget)
            ?? throw new PptSightException(PptSightErrorKind.InvalidPackage, "The package has no presentation part.");
        var reader = new OoxmlReader(limits.MaxElementDepth);
        reader.Rebind(part);

        using var pass = new Pass(package, relationships);
        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.Start)
            {
                pass.Visit(reader);
            }
        }

        // A start tag over the tag limit has no readable namespaces. The reader hides an element whose prefix it cannot resolve, so the
        // root of an oversized tag never arrives, and the limit is the better report than "not a presentation".
        if (reader.OversizedStartTagCount > 0)
        {
            throw new PptSightException(
                PptSightErrorKind.LimitExceeded,
                $"A start tag of the presentation part '{mainPath}' is larger than the limit of {limits.MaxTagBytes} bytes.");
        }

        if (!pass.SawRoot)
        {
            throw new PptSightException(
                PptSightErrorKind.InvalidPackage,
                $"The main part '{mainPath}' is not a PresentationML presentation. This is not a PowerPoint file.");
        }

        if (reader.IsTruncated)
        {
            throw new PptSightException(PptSightErrorKind.InvalidPackage, $"The presentation part '{mainPath}' is damaged.");
        }

        return pass.ToIndex();
    }

    private static bool IsP(OoxmlReader reader, ReadOnlySpan<byte> name) => reader.Namespace == NsClass.P && reader.LocalName.SequenceEqual(name);

    private static bool IsP14(OoxmlReader reader, ReadOnlySpan<byte> name) => reader.Namespace == NsClass.P14 && reader.LocalName.SequenceEqual(name);

    private enum Level1 : byte
    {
        Other,
        SlideList,
        ExtensionList,
    }

    private sealed class Pass(PptxPackage package, RelationshipTable relationships) : IDisposable
    {
        private readonly List<SlideEntry> _slides = [];
        private readonly Dictionary<string, int> _numbers = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<uint, int> _idToSlide = [];
        private readonly List<byte[]> _sectionNames = [];
        private readonly TextCleaner _cleaner = new();
        private Level1 _level1 = Level1.Other;
        private bool _sawSlideList;
        private int _firstSlideNumber = 1;
        private readonly ListLevel[] _defaultStyle = new ListLevel[ListLevel.Count];
        private bool _sawDefaultStyle;
        private int _section = -1;

        public bool SawRoot { get; private set; }

        public void Dispose() => _cleaner.Dispose();

        public PresentationIndex ToIndex() => new([.. _slides], [.. _sectionNames], _firstSlideNumber, _defaultStyle, _numbers);

        // Handles a start event. Every element that is not on the way to a slide or a section is skipped with its children, so the chain
        // of matches is the only way to reach a deeper level.
        public void Visit(OoxmlReader reader)
        {
            if (reader.Depth == 0)
            {
                VisitRoot(reader);
                return;
            }

            if (reader.Depth == 1 && !_sawDefaultStyle && IsP(reader, "defaultTextStyle"u8))
            {
                // The style is read to its end, so the reader goes on with the next element.
                _sawDefaultStyle = true;
                ListStyleReader.ReadListStyle(reader, _defaultStyle);
                return;
            }

            bool accepted = reader.Depth switch
            {
                1 => ClassifyTopLevel(reader),
                2 when _level1 == Level1.SlideList => IsP(reader, "sldId"u8) && AddSlide(reader),
                2 => IsP(reader, "ext"u8) && reader.TryGetAttribute(NsClass.Unbound, "uri"u8, out ReadOnlySpan<byte> uri) && OoxmlValues.IsToken(uri, SectionExtensionUri),
                3 => IsP14(reader, "sectionLst"u8),
                4 => IsP14(reader, "section"u8) && AddSection(reader),
                5 => IsP14(reader, "sldIdLst"u8),
                6 => IsP14(reader, "sldId"u8) && AssignSection(reader),
                _ => false,
            };
            if (!accepted)
            {
                reader.SkipChildren();
            }
        }

        private void VisitRoot(OoxmlReader reader)
        {
            if (SawRoot)
            {
                reader.SkipChildren();
                return;
            }

            if (!IsP(reader, "presentation"u8))
            {
                throw new PptSightException(
                    PptSightErrorKind.InvalidPackage,
                    $"The main part '{package.MainPartPath}' is not a PresentationML presentation. This is not a PowerPoint file.");
            }

            SawRoot = true;
            if (reader.TryGetAttribute(NsClass.Unbound, "firstSlideNum"u8, out ReadOnlySpan<byte> first)
                && OoxmlValues.TryParseNonNegative(first, out int number))
            {
                _firstSlideNumber = number;
            }
        }

        private bool ClassifyTopLevel(OoxmlReader reader)
        {
            if (IsP(reader, "sldIdLst"u8) && !_sawSlideList)
            {
                _sawSlideList = true;
                _level1 = Level1.SlideList;
            }
            else
            {
                _level1 = IsP(reader, "extLst"u8) ? Level1.ExtensionList : Level1.Other;
            }

            return _level1 != Level1.Other;
        }

        private bool AddSlide(OoxmlReader reader)
        {
            PptxLimits limits = package.Limits;
            if (_slides.Count >= limits.MaxSlides)
            {
                throw new PptSightException(PptSightErrorKind.LimitExceeded, $"The presentation has more than {limits.MaxSlides} slides.");
            }

            uint id = reader.TryGetAttribute(NsClass.Unbound, "id"u8, out ReadOnlySpan<byte> rawSlideId) && OoxmlValues.TryParseUInt32(rawSlideId, out uint parsed)
                ? parsed
                : 0;
            int entryIndex = -1;
            if (reader.TryGetAttribute(NsClass.R, "id"u8, out ReadOnlySpan<byte> rawRelationshipId)
                && relationships.TryGet(OoxmlValues.Decoded(rawRelationshipId), out Relationship relationship)
                && relationship is { Kind: RelationshipKind.Slide, IsExternal: false }
                && PartPath.Resolve(package.MainPartPath, Encoding.UTF8.GetString(relationship.Target)) is { } path)
            {
                entryIndex = package.IndexOfEntry(path);
                _numbers.TryAdd(path, _slides.Count + 1);
            }

            _idToSlide.TryAdd(id, _slides.Count);
            _slides.Add(new SlideEntry(entryIndex, id, -1));

            // A slide id has no children that PptSight reads.
            return false;
        }

        private bool AddSection(OoxmlReader reader)
        {
            PptxLimits limits = package.Limits;
            if (_sectionNames.Count >= limits.MaxSections)
            {
                _section = -1;
                return false;
            }

            _section = _sectionNames.Count;
            _sectionNames.Add(
                reader.TryGetAttribute(NsClass.Unbound, "name"u8, out ReadOnlySpan<byte> raw)
                    ? FlagText.SanitizeSectionName(raw, _cleaner, limits.MaxSectionNameBytes)
                    : []);
            return true;
        }

        private bool AssignSection(OoxmlReader reader)
        {
            if (_section >= 0
                && reader.TryGetAttribute(NsClass.Unbound, "id"u8, out ReadOnlySpan<byte> raw)
                && OoxmlValues.TryParseUInt32(raw, out uint id)
                && _idToSlide.TryGetValue(id, out int position)
                && _slides[position].Section < 0)
            {
                _slides[position] = _slides[position] with { Section = _section };
            }

            return false;
        }
    }
}
