using System.Runtime.InteropServices;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

// Blocks that come from a part that a drawing names: the points of a SmartArt diagram (MD-SPC-09). The part is read when the drawing ends, by the second
// reader of the DrawingPartSource, so the main part stays open and at its place. The blocks are a story without an element (MD-SPC-01, MD-LST-06).
internal sealed partial class BodyReader
{
    // The most items that one diagram writes, and the most bytes of text that one item keeps.
    private const int MaxDiagramItems = 1024;
    private const int MaxDiagramItemBytes = 1024;

    private readonly DrawingPartSource? _drawingParts;

    // The marker of every item of a diagram. It sits in the marker slot of the story that holds the items, and the slot gets its old marker back.
    private ListItemMarker? _diagramMarker;

    // Writes the points of the data part that the drawing names, as a bullet list that follows the text before the drawing. A drawing that is not shown does not
    // open the part. A probe of a notes part does not open it either: the drawing counts as content when its relationship names a part (MD-NOTE-02).
    private void WriteDiagram(int record)
    {
        if (record < 0 || _drawingParts is null)
        {
            return;
        }

        Relationship relationship = _relationships.At(record);
        if (relationship.IsExternal || relationship.Kind != RelationshipKind.DiagramData || !AnchorShown(out _))
        {
            return;
        }

        if (_probe)
        {
            _probeContent = true;
            return;
        }

        if (_drawingParts.Open(_reader.PartPath, in relationship) is not { } part)
        {
            return;
        }

        int frame = BeginAttachedBlocks(shown: true, rule: null);
        int slot = _storyTop;
        _markers ??= new ListItemMarker?[MaxStoryDepth + 1];
        ListItemMarker? saved = _markers[slot];
        _markers[slot] = _diagramMarker ??= new ListItemMarker { Kind = MarkerKind.Bullet, NumId = ListItemMarker.SmartArtNumId };
        bool capped = false;
        try
        {
            capped = WriteDiagramPoints(part, slot);
        }
        finally
        {
            _markers[slot] = saved;
            _drawingParts.Close(capped);
        }

        EndAttachedBlocks(frame);
    }

    // Where the reader of a diagram part is: the depths of the open dgm:pt and of its dgm:t (-1 when none is open), and the item that is being built.
    [StructLayout(LayoutKind.Auto)]
    private struct PointState
    {
        public int Items;
        public int PointDepth;
        public int TextDepth;
        public int Room;
        public bool TextSeen;
        public bool Began;
    }

    // Reads the part once and writes each point with text as one item, when the text of the point ends. A point is a dgm:pt, its text is all text under
    // its first dgm:t, and the paragraphs of the text have no separator between them. Returns true when the reader stopped at the item cap.
    // A part that is damaged after some points keeps them, and the sidecar says that DocSight has these items and anydoc has none.
    private bool WriteDiagramPoints(OoxmlReader part, int slot)
    {
        var state = new PointState { PointDepth = -1, TextDepth = -1 };
        try
        {
            while (part.Read() && !Stopped)
            {
                if (part.Kind == OoxmlEventKind.Start && part.Namespace == NsClass.Dgm)
                {
                    StartDiagramElement(part, ref state);
                }
                else if (part.Kind == OoxmlEventKind.Text && state.TextDepth >= 0 && !AppendDiagramText(part, ref state, slot))
                {
                    return true;
                }
                else if (part.Kind == OoxmlEventKind.End)
                {
                    EndDiagramElement(part, ref state);
                }
            }
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            if (state.Items > 0)
            {
                _recorder?.Structure("MD-SPC-09", "list_items_unordered", state.Items);
            }
        }

        return false;
    }

    private void StartDiagramElement(OoxmlReader part, ref PointState state)
    {
        if (state.PointDepth < 0 && Is(part.LocalName, "pt"u8))
        {
            state.PointDepth = part.Depth;
            state.TextSeen = false;
        }
        else if (state.TextDepth < 0 && !state.TextSeen && state.PointDepth >= 0 && part.Depth == state.PointDepth + 1 && Is(part.LocalName, "t"u8))
        {
            state.TextDepth = part.Depth;
            state.TextSeen = true;
            state.Began = false;
            state.Room = MaxDiagramItemBytes;
            _cleaner.Reset();
        }
    }

    // The end of the text finishes the item. A text that the end of the part closed, or that the budget cut, is not a point that was read.
    private void EndDiagramElement(OoxmlReader part, ref PointState state)
    {
        if (part.Depth == state.TextDepth)
        {
            state.TextDepth = -1;
            if (state.Began && !part.IsRepaired)
            {
                FinishParagraph();
                state.Items++;
            }
        }
        else if (part.Depth == state.PointDepth)
        {
            state.PointDepth = -1;
        }
    }

    // Appends a chunk of the text of the open point. The first chunk with a word starts the item, so a point of white space writes nothing.
    // Returns false when the point would be the first one over the cap. The text is cut at the room of the item, at a code point, and the rest is dropped.
    private bool AppendDiagramText(OoxmlReader part, ref PointState state, int slot)
    {
        ReadOnlySpan<byte> cleaned = _cleaner.Clean(part.Text, part.IsCData);
        if (!state.Began)
        {
            if (!HasNonWhiteSpace(cleaned))
            {
                return true;
            }

            if (state.Items == MaxDiagramItems)
            {
                return false;
            }

            BeginDiagramItem(slot);
            state.Began = true;
        }

        int length = CodePointBoundary(cleaned, state.Room);
        if (length < cleaned.Length)
        {
            _recorder?.Dropped("MD-SPC-09", cleaned[length..]);
        }

        if (length > 0)
        {
            AppendVisible(cleaned[..length]);
            state.Room -= length;
        }

        return true;
    }

    // A new paragraph that is an item of the diagram list. It has no style, no numbering of its own and no run properties, and it is a list item in anydoc too.
    private void BeginDiagramItem(int slot)
    {
        BeginParagraph();
        _para.Resolved = true;
        _para.NumberingResolved = true;
        _para.AnydocItem = true;
        _para.HeadingLevel = 0;
        _para.Base = RunToggles.None;
        _para.MarkerSlot = (sbyte)slot;
        _run.Begin();
        EnsureRun();
    }
}
