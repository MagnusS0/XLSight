using PptSight.Internal.Slides;

namespace PptSight.Internal.Package;

/// <summary>
/// What the pre-pass of the presentation part found: the slides in presentation order, their sections, the number that
/// the first slide shows, the default text style, and a map from slide part name to slide number. It costs about 100 bytes per slide.
/// </summary>
internal sealed class PresentationIndex
{
    private readonly Dictionary<string, int> _numbers;

    public PresentationIndex(SlideEntry[] slides, byte[][] sectionNames, int firstSlideNumber, ListLevel[] defaultTextStyle, Dictionary<string, int> numbers)
    {
        Slides = slides;
        SectionNames = sectionNames;
        FirstSlideNumber = firstSlideNumber;
        DefaultTextStyle = defaultTextStyle;
        _numbers = numbers;
    }

    /// <summary>Gets the slides in the order of the slide list. The slide number is the position plus one, whatever the slide shows.</summary>
    public SlideEntry[] Slides { get; }

    /// <summary>Gets the names of the sections, cleaned for the flags comment, in presentation order.</summary>
    public byte[][] SectionNames { get; }

    /// <summary>Gets the number that the first slide shows (<c>firstSlideNum</c>), 1 when the presentation does not say.</summary>
    public int FirstSlideNumber { get; }

    /// <summary>Gets the bullet properties of <c>p:defaultTextStyle</c>, the last tier of the list cascade.</summary>
    public ListLevel[] DefaultTextStyle { get; }

    /// <summary>Finds the number of the first slide that a part name belongs to.</summary>
    /// <param name="partPath">The part name, without a leading slash, as <c>PartPath.Resolve</c> returns it.</param>
    /// <param name="number">The 1-based slide number.</param>
    /// <returns><see langword="true"/> when a slide of the slide list names the part.</returns>
    public bool TryGetSlideNumber(string partPath, out int number) => _numbers.TryGetValue(partPath, out number);
}
