using System.Runtime.InteropServices;
using Sight.Common.Text;

namespace Sight.Common.Diagrams;

/// <summary>
/// Reads a SmartArt data part (<c>dgm:dataModel</c>) and hands the text of its points to an <see cref="IDiagramSink"/>. The part is the same in
/// Word and in PowerPoint. The reader keeps no text: it streams, and the sink decides what to hold.
/// </summary>
/// <remarks>
/// A point is a <c>dgm:pt</c>. Its text is all text under its first <c>dgm:t</c>, and the paragraphs of the text have no separator between them.
/// A point of white space has no item. A sink that wants the structure also gets every point and every connection with its attributes, and one space between two paragraphs of the text of a point and for a line break inside a paragraph.
/// The reader throws no exception of its own. The caller decides what a damaged part is worth, and a part that is damaged after some points keeps them.
/// </remarks>
internal static class DiagramReader
{
    // Where the reader of the part is: the depths of the open dgm:pt and of its dgm:t (-1 when none is open), and the item that is being built.
    [StructLayout(LayoutKind.Auto)]
    private struct PointState
    {
        public int Items;
        public int PointDepth;
        public int TextDepth;
        public int Room;
        public bool TextSeen;
        public bool Began;
        public bool Break;
        public bool LineBreak;
        public bool LastSpace;
    }

    /// <summary>Reads the part to its end, or until <see cref="IDiagramXml.Read"/> returns <see langword="false"/> or the item limit is reached.</summary>
    /// <typeparam name="TXml">The wrapper of the reader of the part.</typeparam>
    /// <typeparam name="TSink">The receiver of the points.</typeparam>
    /// <param name="xml">The reader, positioned before the first event. The caller keeps ownership.</param>
    /// <param name="sink">The receiver.</param>
    /// <param name="limits">The sizes of the items.</param>
    public static void Read<TXml, TSink>(TXml xml, TSink sink, DiagramLimits limits)
        where TXml : IDiagramXml
        where TSink : IDiagramSink
    {
        var state = new PointState { PointDepth = -1, TextDepth = -1 };
        bool structure = sink.WantsStructure;
        while (xml.Read())
        {
            switch (xml.Kind)
            {
                case DiagramEventKind.Start when xml.IsDiagramElement:
                    Start(xml, sink, limits, structure, ref state);
                    break;
                case DiagramEventKind.Start when structure && state.TextDepth >= 0 && xml.Depth == state.TextDepth + 2 && xml.LocalName.SequenceEqual("br"u8):
                    // A line break inside a paragraph of the text is a gap, as the end of a paragraph is.
                    state.Break = true;
                    state.LineBreak = true;
                    break;
                case DiagramEventKind.Text when state.TextDepth >= 0:
                    if (!Append(xml, sink, limits, structure, ref state))
                    {
                        return;
                    }

                    break;
                case DiagramEventKind.End:
                    End(xml, sink, structure, ref state);
                    break;
            }
        }
    }

    private static void Start<TXml, TSink>(TXml xml, TSink sink, DiagramLimits limits, bool structure, ref PointState state)
        where TXml : IDiagramXml
        where TSink : IDiagramSink
    {
        ReadOnlySpan<byte> name = xml.LocalName;
        if (state.PointDepth < 0 && name.SequenceEqual("pt"u8))
        {
            state.PointDepth = xml.Depth;
            state.TextSeen = false;
            if (structure)
            {
                sink.Point(Attribute(xml, "modelId"u8), Attribute(xml, "type"u8));
            }
        }
        else if (state.TextDepth < 0 && !state.TextSeen && state.PointDepth >= 0 && xml.Depth == state.PointDepth + 1 && name.SequenceEqual("t"u8))
        {
            state.TextDepth = xml.Depth;
            state.TextSeen = true;
            state.Began = false;
            state.LineBreak = false;
            state.Break = false;
            state.Room = limits.MaxItemBytes;
            xml.ResetText();
        }
        else if (structure && state.PointDepth < 0 && name.SequenceEqual("cxn"u8))
        {
            sink.Connection(Attribute(xml, "type"u8), Attribute(xml, "srcId"u8), Attribute(xml, "destId"u8), Attribute(xml, "srcOrd"u8));
        }
    }

    private static ReadOnlySpan<byte> Attribute<TXml>(TXml xml, ReadOnlySpan<byte> name)
        where TXml : IDiagramXml => xml.TryGetAttribute(name, out ReadOnlySpan<byte> value) ? value : default;

    // The end of the text finishes the item. A text that the end of the part closed, or that a cap cut, is not a point that was read.
    private static void End<TXml, TSink>(TXml xml, TSink sink, bool structure, ref PointState state)
        where TXml : IDiagramXml
        where TSink : IDiagramSink
    {
        if (xml.Depth == state.TextDepth)
        {
            state.TextDepth = -1;
            if (state.Began && !xml.IsRepaired)
            {
                sink.EndItem();
                state.Items++;
            }
        }
        else if (xml.Depth == state.PointDepth)
        {
            state.PointDepth = -1;
        }
        else if (structure && state.TextDepth >= 0 && xml.Depth == state.TextDepth + 1)
        {
            // The end of a paragraph of the text.
            state.Break = true;
        }
    }

    // Appends a chunk of the text of the open point. The first chunk with a word starts the item, so a point of white space writes nothing.
    // Returns false when the point would be the first one over the item limit. The text is cut at the room of the item, at a code point, and the rest is dropped.
    private static bool Append<TXml, TSink>(TXml xml, TSink sink, DiagramLimits limits, bool structure, ref PointState state)
        where TXml : IDiagramXml
        where TSink : IDiagramSink
    {
        ReadOnlySpan<byte> cleaned = xml.CleanText();
        if (!state.Began)
        {
            if (!Utf8WhiteSpace.HasNonWhiteSpace(cleaned))
            {
                return true;
            }

            if (state.Items == limits.MaxItems)
            {
                return false;
            }

            sink.BeginItem();
            state.Began = true;
        }
        else if (state.Break && Utf8WhiteSpace.HasNonWhiteSpace(cleaned) && state.Room > 0)
        {
            // A sink that builds the tree gets one space between two paragraphs of a point and for a line break; a sink that writes a flat list gets none.
            // A line break adds no space where the text on either side of it has one.
            if (!(state.LineBreak && (state.LastSpace || cleaned[0] == (byte)' ')))
            {
                sink.Append(" "u8);
                state.Room--;
            }
        }

        state.Break = false;
        state.LineBreak = false;
        int length = Utf8CodePoints.Boundary(cleaned, state.Room);
        if (length > 0)
        {
            sink.Append(cleaned[..length]);
            state.Room -= length;
            state.LastSpace = cleaned[length - 1] == (byte)' ';
        }

        return true;
    }
}
