using System.Buffers;
using System.Buffers.Text;
using System.Runtime.InteropServices;
using Sight.Common.Diagrams;

namespace PptSight.Internal.Slides;

/// <summary>
/// Holds the nodes of one SmartArt diagram while its data part is read, and puts them in the order of the data model: a node comes before its children,
/// and the children of a node follow the order of their connections (<c>srcOrd</c>). The part lists the points before the connections, so the points wait here.
/// </summary>
/// <remarks>
/// A node is a point without a type or of the type <c>node</c> or <c>asst</c>. The document point, the transitions and the presentation points are not kept.
/// A connection of the type <c>parOf</c> makes its source the parent of its destination. The tree is built from untrusted input, so no step recurses and every node comes out
/// once: a connection to a node that has a parent, to itself or to an unknown node is ignored or makes the node a root, and a cycle is cut at its first node in the part.
/// The buffer rents its arrays once, and <see cref="Reset"/> prepares it for the next diagram.
/// </remarks>
internal sealed class DiagramTree : IDiagramSink, IDisposable
{
    // A longer model id is treated as missing: no known generator writes one that long, and the ids sit in the buffer.
    private const int MaxIdBytes = 64;

    private readonly int _maxNodes;

    [StructLayout(LayoutKind.Auto)]
    private struct Node
    {
        public int IdStart;
        public int IdLength;
        public int TextStart;
        public int TextLength;
        public int Parent;
        public int Order;
        public int Depth;
        public int ChildStart;
        public int ChildEnd;
        public bool HasParent;
        public bool Visited;
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Link(int SourceStart, int SourceLength, int DestinationStart, int DestinationLength, int Order);

    private readonly Node[] _nodes;
    private readonly Link[] _links;
    private readonly int[] _sorted;
    private readonly int[] _emit;
    private readonly int[] _stack;
    private byte[] _bytes;
    private int _used;
    private int _count;
    private int _linkCount;
    private int _current;
    private int _written;

    /// <summary>Creates a buffer for diagrams of at most <paramref name="maxNodes"/> nodes.</summary>
    /// <param name="maxNodes">The most nodes that the buffer keeps. Later nodes are counted in <see cref="NodesPast"/>.</param>
    public DiagramTree(int maxNodes)
    {
        _maxNodes = maxNodes;
        _nodes = ArrayPool<Node>.Shared.Rent(maxNodes);
        _links = ArrayPool<Link>.Shared.Rent(maxNodes);
        _sorted = ArrayPool<int>.Shared.Rent(maxNodes);
        _emit = ArrayPool<int>.Shared.Rent(maxNodes);
        _stack = ArrayPool<int>.Shared.Rent(2 * maxNodes);
        _bytes = ArrayPool<byte>.Shared.Rent(4096);
    }

    /// <summary>Gets the number of nodes after the first <c>maxNodes</c>, which are not kept.</summary>
    public int NodesPast { get; private set; }

    /// <summary>Gets the number of nodes that <see cref="Order"/> put in order: the nodes that have text.</summary>
    public int Count => _written;

    /// <inheritdoc/>
    public bool WantsStructure => true;

    /// <summary>Prepares the buffer for the next diagram.</summary>
    public void Reset()
    {
        _used = _count = _linkCount = _written = NodesPast = 0;
        _current = -1;
    }

    /// <inheritdoc/>
    public void Point(ReadOnlySpan<byte> modelId, ReadOnlySpan<byte> type)
    {
        _current = -1;
        if (!(type.IsEmpty || type.SequenceEqual("node"u8) || type.SequenceEqual("asst"u8)))
        {
            return;
        }

        if (_count == _maxNodes)
        {
            NodesPast++;
            return;
        }

        _current = _count++;
        (int start, int length) = Store(modelId);
        _nodes[_current] = new Node { IdStart = start, IdLength = length, Parent = -1, Order = int.MaxValue };
    }

    /// <inheritdoc/>
    public void Connection(ReadOnlySpan<byte> type, ReadOnlySpan<byte> sourceId, ReadOnlySpan<byte> destinationId, ReadOnlySpan<byte> sourceOrder)
    {
        if (_linkCount == _maxNodes || !(type.IsEmpty || type.SequenceEqual("parOf"u8)) || destinationId.IsEmpty)
        {
            return;
        }

        int order = Utf8Parser.TryParse(sourceOrder, out int value, out int consumed) && consumed == sourceOrder.Length && value >= 0 ? value : 0;
        (int sourceStart, int sourceLength) = Store(sourceId);
        (int destinationStart, int destinationLength) = Store(destinationId);
        _links[_linkCount++] = new Link(sourceStart, sourceLength, destinationStart, destinationLength, order);
    }

    /// <inheritdoc/>
    public void BeginItem()
    {
        if (_current >= 0)
        {
            _nodes[_current].TextStart = _used;
        }
    }

    /// <inheritdoc/>
    public void Append(ReadOnlySpan<byte> text)
    {
        if (_current >= 0)
        {
            Reserve(text.Length);
            text.CopyTo(_bytes.AsSpan(_used));
            _used += text.Length;
        }
    }

    /// <inheritdoc/>
    public void EndItem()
    {
        if (_current >= 0)
        {
            ref Node node = ref _nodes[_current];
            node.TextLength = _used - node.TextStart;
        }
    }

    /// <summary>
    /// Puts the nodes with text in the order of the data model. Call it once after the part was read. A node without text is not written, and its children
    /// stay at its level.
    /// </summary>
    public void Order()
    {
        Connect();
        int n = _count;
        Span<int> sorted = _sorted.AsSpan(0, n);
        for (int i = 0; i < n; i++)
        {
            sorted[i] = i;
        }

        sorted.Sort(new ByParent(_nodes));

        // The children of a node are one run of the sorted nodes. The roots, whose parent is -1, are the first run.
        int rootEnd = 0;
        for (int k = 0; k < n; k++)
        {
            int parent = _nodes[sorted[k]].Parent;
            if (parent < 0)
            {
                rootEnd = k + 1;
                continue;
            }

            ref Node node = ref _nodes[parent];
            if (node.ChildEnd == 0)
            {
                node.ChildStart = k;
            }

            node.ChildEnd = k + 1;
        }

        int top = 0;
        for (int k = rootEnd - 1; k >= 0; k--)
        {
            _stack[top++] = sorted[k];
        }

        Walk(sorted, ref top);

        // A node that no root reaches is in a cycle. Each one that is not seen yet starts a tree of its own, in the order of the part.
        for (int i = 0; i < n; i++)
        {
            if (!_nodes[i].Visited)
            {
                _stack[top++] = i;
                Walk(sorted, ref top);
            }
        }
    }

    // Each node leaves the stack once and puts its children on it, so the stack holds at most two entries for each node, and the walk ends for any input.
    private void Walk(ReadOnlySpan<int> sorted, ref int top)
    {
        while (top > 0)
        {
            int index = _stack[--top];
            ref Node node = ref _nodes[index];
            if (node.Visited)
            {
                continue;
            }

            node.Visited = true;
            bool hasText = node.TextLength > 0;
            if (hasText)
            {
                _emit[_written++] = index;
            }

            int depth = node.Depth + (hasText ? 1 : 0);
            for (int k = node.ChildEnd - 1; k >= node.ChildStart; k--)
            {
                ref Node child = ref _nodes[sorted[k]];
                if (!child.Visited)
                {
                    child.Depth = depth;
                    _stack[top++] = sorted[k];
                }
            }
        }
    }

    // The connections that name two nodes decide the parents. A node keeps the first parent that names it. A connection from a node to itself, or to an unknown
    // node, gives no parent; a connection from an unknown node (the document point, or a point that is not a node) makes its destination a root.
    private void Connect()
    {
        for (int i = 0; i < _linkCount; i++)
        {
            Link link = _links[i];
            int destination = Find(link.DestinationStart, link.DestinationLength);
            if (destination < 0 || _nodes[destination].HasParent)
            {
                continue;
            }

            int source = Find(link.SourceStart, link.SourceLength);
            if (source == destination)
            {
                continue;
            }

            ref Node node = ref _nodes[destination];
            node.HasParent = true;
            node.Parent = source;
            node.Order = link.Order;
        }
    }

    // The first node with the id. The search is linear: a diagram has at most the cap of nodes, and so has the list of connections.
    private int Find(int start, int length)
    {
        if (length == 0)
        {
            return -1;
        }

        ReadOnlySpan<byte> id = _bytes.AsSpan(start, length);
        for (int i = 0; i < _count; i++)
        {
            ref readonly Node node = ref _nodes[i];
            if (node.IdLength == length && id.SequenceEqual(_bytes.AsSpan(node.IdStart, length)))
            {
                return i;
            }
        }

        return -1;
    }

    private (int Start, int Length) Store(ReadOnlySpan<byte> id)
    {
        if (id.IsEmpty || id.Length > MaxIdBytes)
        {
            return (0, 0);
        }

        Reserve(id.Length);
        id.CopyTo(_bytes.AsSpan(_used));
        int start = _used;
        _used += id.Length;
        return (start, id.Length);
    }

    private void Reserve(int extra)
    {
        if (_used + extra <= _bytes.Length)
        {
            return;
        }

        byte[] larger = ArrayPool<byte>.Shared.Rent(Math.Max(_bytes.Length * 2, _used + extra));
        _bytes.AsSpan(0, _used).CopyTo(larger);
        ArrayPool<byte>.Shared.Return(_bytes);
        _bytes = larger;
    }

    // The order of the children: by parent (the roots first), then by the order of the connection, then by the place in the part.
    private readonly struct ByParent(Node[] nodes) : IComparer<int>
    {
        public int Compare(int x, int y)
        {
            ref readonly Node a = ref nodes[x];
            ref readonly Node b = ref nodes[y];
            int result = a.Parent.CompareTo(b.Parent);
            if (result == 0)
            {
                result = a.Order.CompareTo(b.Order);
            }

            return result != 0 ? result : x.CompareTo(y);
        }
    }

    /// <summary>Gets the text of the node that comes <paramref name="index"/>th in the order.</summary>
    public ReadOnlySpan<byte> Text(int index)
    {
        Node node = _nodes[_emit[index]];
        return _bytes.AsSpan(node.TextStart, node.TextLength);
    }

    /// <summary>Gets the depth of the node that comes <paramref name="index"/>th in the order, counted in the nodes with text above it.</summary>
    public int Depth(int index) => _nodes[_emit[index]].Depth;

    /// <inheritdoc/>
    public void Dispose()
    {
        ArrayPool<Node>.Shared.Return(_nodes);
        ArrayPool<Link>.Shared.Return(_links);
        ArrayPool<int>.Shared.Return(_sorted);
        ArrayPool<int>.Shared.Return(_emit);
        ArrayPool<int>.Shared.Return(_stack);
        ArrayPool<byte>.Shared.Return(_bytes);
    }
}
