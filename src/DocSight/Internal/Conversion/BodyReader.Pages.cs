using DocSight.Internal.Markdown;

namespace DocSight.Internal.Conversion;

// Page markers (MD-DOC-10). Word writes w:lastRenderedPageBreak where a page started in its last layout. The reader counts them in the main
// body and writes <!-- page N --> at each one. It keeps one counter and at most one waiting marker, so the memory does not depend on the document.
internal sealed partial class BodyReader
{
    private readonly bool _pageMarkers;

    // The physical page that the reader has reached. The first page is 1 and writes no marker.
    private int _page = 1;

    // A page marker that waits for the next block, or 0. It is set when a break comes before any text of a block, so the marker goes on a line
    // before the block. Text that is dropped or empty does not start a block, so a marker can wait over empty paragraphs.
    private int _pendingPage;

    private void ResetPages()
    {
        _page = 1;
        _pendingPage = 0;
    }

    // The break is counted in the body of the main part only: not in a note, a text box, or a row that is deleted. A deleted run is never read
    // (MD-SPC-04), so its breaks are not counted. A break in hidden text is counted, because it says where a page started.
    private void ApplyRenderedPageBreak()
    {
        if (!_pageMarkers || _root != StoryRoot.Document || _storyTop > 0 || _deletedRows > 0 || _probe)
        {
            return;
        }

        _page++;

        // In a table the marker goes into the text of the cell, so it never splits a row. In other text it is inline when text comes before it.
        bool startsBlock = _tables.Depth == 0 && !_writer.BlockOpen && !_buffer.HasVisibleContent();
        if (startsBlock)
        {
            _pendingPage = _page;
        }
        else
        {
            _buffer.AppendMarker(AnchorKind.Page, _page);
        }
    }

    // Writes the waiting page marker on a line before the block that the caller is about to write. A paragraph that goes into a table cell
    // is no block, and a break in a cell is never waiting, so the call does nothing there.
    private void FlushPageMarker()
    {
        int page = _pendingPage;
        if (page == 0 || _tables.RoutesToCell)
        {
            return;
        }

        _pendingPage = 0;
        if (_root == StoryRoot.Document && !_writer.NoteOpen && !_writer.WritePageMarker(page))
        {
            Stopped = true;
        }
    }
}
