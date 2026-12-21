using System.Text;
using PptSight.Internal;
using PptSight.Internal.Package;
using PptSight.Internal.Slides;

namespace PptSight;

public sealed partial class PptxDocument
{
    /// <summary>Reads the number, title, hidden flag and section of every slide, without converting the slides.</summary>
    /// <param name="cancellationToken">
    /// A token that cancels the read. PptSight checks it before each slide. It does not interrupt the synchronous read of one slide part.
    /// </param>
    /// <returns>One entry for each slide, in slide order, hidden slides included.</returns>
    /// <remarks>
    /// The titles come from the scan that the conversion uses for the slide headings, so they are the same text. The scan reads a slide
    /// part up to its title, or to its end when the slide has no title of its own type. It does not check the content after the title, so a
    /// conversion of a slide can still fail or report damage where the outline did not. A damaged slide part keeps a title read before the
    /// damage, without an error. The outline holds at most 1000 titles of at most 1 KiB each.
    /// </remarks>
    /// <exception cref="PptSightException">The presentation cannot be read. See <see cref="PptSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The package cannot be read, or the file of a file-backed presentation changed after it was opened.</exception>
    /// <exception cref="InvalidOperationException">The presentation is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The presentation is disposed, or was disposed while the operation ran.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public IReadOnlyList<PptxSlideOutline> ReadOutline(CancellationToken cancellationToken = default)
    {
        using ArchiveLease lease = Rent();
        try
        {
            return ScanSlides(lease.Package, cancellationToken);
        }
        catch (Exception ex) when (IsTranslated(ex))
        {
            throw Translate(ex);
        }
        catch (Exception ex) when (Defects.IsDefect(ex, null))
        {
            throw Defects.Wrap(ex, "read the outline");
        }
    }

    private static PptxSlideOutline[] ScanSlides(PptxPackage package, CancellationToken cancellationToken)
    {
        PresentationIndex presentation = package.Presentation;
        var budget = new InflateBudget(package.Limits.MaxInflateBytes);
        using var scanner = new HeadingScanner(package, budget, new LayoutCache(package, budget));
        var outline = new PptxSlideOutline[presentation.Slides.Length];
        for (int i = 0; i < outline.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SlideEntry slide = presentation.Slides[i];
            HeadingScan scan = scanner.Scan(slide, stopIfHidden: false);
            string? title = scan.HasTitle ? Encoding.UTF8.GetString(scanner.Title) : null;
            // A section without a name that remains after cleaning writes no section in the heading, so the outline has none either.
            string? section = slide.Section >= 0 && presentation.SectionNames[slide.Section].Length > 0
                ? Encoding.UTF8.GetString(presentation.SectionNames[slide.Section])
                : null;
            outline[i] = new PptxSlideOutline(i + 1, title, scan.IsHidden, section);
        }

        return outline;
    }
}
