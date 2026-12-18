using System.Globalization;
using System.Text.Unicode;
using PptSight.Internal.Package;
using PptSight.Internal.Xml;
using Sight.Common.Diagrams;

namespace PptSight.Internal.Slides;

// The SmartArt diagrams of a slide (PS-SMA-01 to PS-SMA-05). A graphic frame names the data part of its diagram by the relationship id of a dgm:relIds element (r:dm). The part is read by a
// second reader while the slide part stays open at its place, and the nodes are written at the place of the frame, after its alt text, as a nested list. Nothing is written while the part
// is read, so a damaged part writes no part of a diagram.
internal sealed partial class SlideRenderer<TSink>
{
    // The deepest list level. The Markdown writer has nine levels, and a deeper node is written at the last one.
    private const int MaxListLevel = ListLevel.Count - 1;

    private static readonly ListLevel s_diagramBullet = new(BulletKind.Bullet, default, default, 1);

    // The nodes of the diagram that is read. It is created at the first diagram.
    private DiagramTree? _diagramTree;

    // An element of the chart or diagram namespaces in the graphic data of a frame.
    private void OnDrawingPartElementStart(ref TSink sink)
    {
        if (_reader.Namespace == NsClass.Dgm)
        {
            OnDiagramElementStart(ref sink);
        }
        else
        {
            OnChartElementStart(ref sink);
        }
    }

    // dgm:relIds in the graphic data of a diagram frame. Another element of the diagram namespace carries nothing that the slide writes.
    private void OnDiagramElementStart(ref TSink sink)
    {
        if (_kind == ShapeKind.GraphicFrame && _frameData == NsClass.Dgm && !_framePartDone && _reader.LocalName.SequenceEqual("relIds"u8))
        {
            _framePartDone = true;
            if (_reader.TryGetAttribute(NsClass.R, "dm"u8, out ReadOnlySpan<byte> id))
            {
                WriteDiagramPart(id, ref sink);
            }
        }

        _reader.SkipChildren();
    }

    // Reads the data part that the relationship names and writes its nodes. A relationship that is not internal, is not of the diagram data kind or names no part writes nothing.
    // A part that is damaged, or that the budget cannot take, writes nothing and marks the slide incomplete.
    private void WriteDiagramPart(ReadOnlySpan<byte> rawId, ref TSink sink)
    {
        if (!TryReservePart(rawId, RelationshipKind.DiagramData, ref sink, out int index))
        {
            return;
        }

        DiagramTree tree = _diagramTree ??= new DiagramTree(_limits.MaxDiagramNodes);
        tree.Reset();
        if (!ReadDiagramPart(index, tree))
        {
            _partIncomplete = true;
            return;
        }

        tree.Order();
        if (tree.Count == 0)
        {
            return;
        }

        FlushAltText(ref sink);
        for (int i = 0; i < tree.Count && !sink.Stopped; i++)
        {
            sink.BeginParagraph(new ParagraphList(s_diagramBullet, Math.Min(tree.Depth(i), MaxListLevel), _listId, 0));
            WriteNodeText(tree.Text(i), ref sink);
            sink.EndParagraph();
        }

        WriteNodeLine(tree.NodesPast, ref sink);
    }

    // The text of a node. An equation is marked in it (PS-SMA-02): the text before it is text, the bytes between the marks are LaTeX. An equation that a cap cut has no end mark and is not written.
    private static void WriteNodeText(ReadOnlySpan<byte> text, ref TSink sink)
    {
        while (!text.IsEmpty)
        {
            int start = text.IndexOf(EquationReader.StartMark);
            ReadOnlySpan<byte> plain = start < 0 ? text : text[..start];
            if (!plain.IsEmpty)
            {
                sink.Text(plain, RunFlags.None);
            }

            if (start < 0)
            {
                return;
            }

            text = text[(start + 1)..];
            int end = text.IndexOf(EquationReader.EndMark);
            if (end < 0)
            {
                return;
            }

            sink.Equation(text[..end]);
            text = text[(end + 1)..];
        }
    }

    // Reads the part to its end. A part that is damaged, or that ends inside an element, has points that can be partial: it is not a diagram.
    private bool ReadDiagramPart(int entryIndex, DiagramTree tree)
    {
        try
        {
            using XmlPart part = _package.OpenEntry(entryIndex, _limits.MaxSlidePartBytes, _budget);
            OoxmlReader reader = _partReader ??= new OoxmlReader(_limits.MaxElementDepth);
            reader.Rebind(part);
            DiagramReader.Read(new DiagramXml(reader, _partCleaner ??= new TextCleaner(), _equations ??= new EquationReader()), tree, new DiagramLimits(int.MaxValue, _limits.MaxDiagramNodeBytes));
            return !reader.IsTruncated && reader.UnclosedAtEndCount == 0 && !reader.HasDocumentTypeDeclaration;
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            return false;
        }
    }

    // "> **[PptSight: 16 more SmartArt nodes not written]**" (PS-SMA-04).
    private static void WriteNodeLine(int count, ref TSink sink)
    {
        if (count <= 0)
        {
            return;
        }

        Span<byte> line = stackalloc byte[96];
        if (Utf8.TryWrite(line, CultureInfo.InvariantCulture, $"> **[PptSight: {count} more SmartArt nodes not written]**", out int length))
        {
            sink.Statement(line[..length]);
        }
    }

    // The reader of a diagram data part, as the shared diagram reader sees it.
    // An equation (a14:m) is read where it stands and is one text event with the LaTeX between marks (PS-SMA-02), so the shared reader needs no knowledge of math.
    private readonly struct DiagramXml(OoxmlReader part, TextCleaner cleaner, EquationReader equations) : IDiagramXml
    {
        public DiagramEventKind Kind => equations.MarkedPending
            ? DiagramEventKind.Text
            : part.Kind switch
            {
                OoxmlEventKind.Start => DiagramEventKind.Start,
                OoxmlEventKind.End => DiagramEventKind.End,
                OoxmlEventKind.Text => DiagramEventKind.Text,
                _ => DiagramEventKind.Other,
            };

        public bool IsDiagramElement => part.Namespace == NsClass.Dgm;

        public int Depth => part.Depth;

        public ReadOnlySpan<byte> LocalName => part.LocalName;

        public bool IsRepaired => part.IsRepaired;

        public bool Read()
        {
            equations.MarkedPending = false;
            if (!part.Read())
            {
                return false;
            }

            if (part.Kind == OoxmlEventKind.Start && part.Namespace == NsClass.A14 && part.LocalName.SequenceEqual("m"u8))
            {
                equations.MarkedPending = equations.ReadMarked(part);
            }

            return true;
        }

        public ReadOnlySpan<byte> CleanText() => equations.MarkedPending ? equations.Marked : cleaner.Clean(part.Text, part.IsCData);

        public void ResetText() => cleaner.Reset();

        public bool TryGetAttribute(ReadOnlySpan<byte> name, out ReadOnlySpan<byte> value)
        {
            bool found = part.TryGetAttribute(NsClass.Unbound, name, out ReadOnlySpan<byte> raw);
            value = found ? OoxmlValues.Decoded(raw) : default;
            return found;
        }
    }
}
