using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Triangulates Folia's flat two-dimensional rings in the order used by its bundled Earcut.</summary>
/// <remarks>Port of Mapbox Earcut (ISC), as included in Folia's native-layout.js. See External/Folia/Earcut-LICENSE.txt.</remarks>
internal static class FoliaEarcut
{
    internal static int[] Triangulate(ReadOnlySpan<double> points, ReadOnlySpan<int> holes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if ((points.Length & 1) != 0)
            throw new ArgumentException("Vertices must contain pairs of coordinates.", nameof(points));
        int vertexCount = points.Length / 2;
        int previous = 0;
        foreach (int hole in holes)
        {
            if (hole <= previous || hole >= vertexCount)
                throw new ArgumentException("Hole offsets must identify successive nonempty rings.", nameof(holes));
            previous = hole;
        }
        if (vertexCount < 3)
            return [];
        return new Triangulation(token).Run(points, holes);
    }

    private sealed class Node(int index, double x, double y)
    {
        internal readonly int Index = index;
        internal readonly double X = x, Y = y;
        internal Node Previous = null!, Next = null!;
        internal Node? PreviousZ, NextZ;
        internal int Z;
        internal bool Steiner;
    }

    private readonly record struct Hole(Node Leftmost, int Order);

    private struct Block
    {
        internal Node Head, Stop;
        internal double MinX, MinY, MaxX, MaxY;

        internal void Include(Node point)
        {
            if (point.X < MinX) MinX = point.X;
            if (point.Y < MinY) MinY = point.Y;
            if (point.X > MaxX) MaxX = point.X;
            if (point.Y > MaxY) MaxY = point.Y;
        }
    }

    private sealed class Triangulation(CancellationToken token)
    {
        private const int BlockLength = 16;
        private readonly List<int> _triangles = [];
        private Block[]? _blocks;
        private int _blockCount;
        private int _iterations;
        private bool _filteredOut;

        internal int[] Run(ReadOnlySpan<double> points, ReadOnlySpan<int> holes)
        {
            int outerEnd = holes.IsEmpty ? points.Length : holes[0] * 2;
            var outer = LinkedList(points, 0, outerEnd, clockwise: true);
            if (outer == null || outer.Next == outer.Previous)
                return [];
            if (!holes.IsEmpty)
                outer = EliminateHoles(points, holes, outer);

            double minX = 0, minY = 0, inverseSize = 0;
            if (points.Length > 80 * 2)
            {
                minX = points[0];
                minY = points[1];
                double maxX = minX, maxY = minY;
                for (int i = 2; i < outerEnd; i += 2)
                {
                    CheckCancellation();
                    double x = points[i], y = points[i + 1];
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
                double size = Math.Max(maxX - minX, maxY - minY);
                if (size != 0) inverseSize = 32767 / size;
            }
            Cut(outer, minX, minY, inverseSize);
            token.ThrowIfCancellationRequested();
            return _triangles.ToArray();
        }

        private void CheckCancellation()
        {
            if ((++_iterations & 255) == 0)
                token.ThrowIfCancellationRequested();
        }

        private Node? LinkedList(ReadOnlySpan<double> points, int start, int end, bool clockwise)
        {
            Node? last = null;
            if (clockwise == (SignedArea(points, start, end) > 0))
                for (int i = start; i < end; i += 2)
                {
                    CheckCancellation();
                    last = InsertNode(i / 2, points[i], points[i + 1], last);
                }
            else
                for (int i = end - 2; i >= start; i -= 2)
                {
                    CheckCancellation();
                    last = InsertNode(i / 2, points[i], points[i + 1], last);
                }
            if (last != null && SamePoint(last, last.Next))
            {
                RemoveNode(last);
                last = last.Next;
            }
            return last;
        }

        private double SignedArea(ReadOnlySpan<double> points, int start, int end)
        {
            double sum = 0;
            int previous = end - 2;
            for (int i = start; i < end; i += 2)
            {
                CheckCancellation();
                sum += (points[previous] - points[i]) * (points[i + 1] + points[previous + 1]);
                previous = i;
            }
            return sum;
        }

        private Node FilterPoints(Node start, Node? end = null)
        {
            end ??= start;
            bool full = end == start;
            Node point = start;
            bool again;
            do
            {
                CheckCancellation();
                again = false;
                if (point != point.Next && !point.Steiner
                    && (SamePoint(point, point.Next) || Area(point.Previous, point, point.Next) == 0))
                {
                    if (full || point == end) end = point.Previous;
                    _filteredOut = true;
                    RemoveNode(point);
                    point = point.Previous;
                    again = true;
                }
                else if (full || point != end)
                {
                    point = point.Next;
                    again = !full;
                }
            } while (again || point != end);
            return end;
        }

        private void Cut(Node ear, double minX, double minY, double inverseSize)
        {
            if (inverseSize != 0) IndexCurve(ear, minX, minY, inverseSize);
            Node stop = ear;
            bool cured = false;
            while (ear.Previous != ear.Next)
            {
                CheckCancellation();
                Node previous = ear.Previous, next = ear.Next;
                if (Area(previous, ear, next) < 0
                    && (inverseSize != 0 ? IsEarHashed(ear, minX, minY, inverseSize) : IsEar(ear)))
                {
                    AddTriangle(previous, ear, next);
                    RemoveNode(ear);
                    ear = stop = next;
                    continue;
                }
                ear = next;
                if (ear != stop) continue;
                _filteredOut = false;
                ear = FilterPoints(ear);
                if (_filteredOut)
                {
                    stop = ear;
                    continue;
                }
                if (!cured)
                {
                    ear = stop = CureLocalIntersections(ear);
                    cured = true;
                    continue;
                }
                SplitAndCut(ear, minX, minY, inverseSize);
                break;
            }
        }

        private bool IsEar(Node ear)
        {
            Node a = ear.Previous, c = ear.Next;
            double minX = Math.Min(a.X, Math.Min(ear.X, c.X));
            double minY = Math.Min(a.Y, Math.Min(ear.Y, c.Y));
            double maxX = Math.Max(a.X, Math.Max(ear.X, c.X));
            double maxY = Math.Max(a.Y, Math.Max(ear.Y, c.Y));
            for (Node point = c.Next; point != a; point = point.Next)
            {
                CheckCancellation();
                if (BlocksEar(point, a, ear, c, minX, minY, maxX, maxY))
                    return false;
            }
            return true;
        }

        private bool IsEarHashed(Node ear, double originX, double originY, double inverseSize)
        {
            Node a = ear.Previous, c = ear.Next;
            double minX = Math.Min(a.X, Math.Min(ear.X, c.X));
            double minY = Math.Min(a.Y, Math.Min(ear.Y, c.Y));
            double maxX = Math.Max(a.X, Math.Max(ear.X, c.X));
            double maxY = Math.Max(a.Y, Math.Max(ear.Y, c.Y));
            int minZ = ZOrder(minX, minY, originX, originY, inverseSize);
            int maxZ = ZOrder(maxX, maxY, originX, originY, inverseSize);
            for (Node? point = ear.PreviousZ; point != null && point.Z >= minZ; point = point.PreviousZ)
            {
                CheckCancellation();
                if (point != c && BlocksEar(point, a, ear, c, minX, minY, maxX, maxY))
                    return false;
            }
            for (Node? point = ear.NextZ; point != null && point.Z <= maxZ; point = point.NextZ)
            {
                CheckCancellation();
                if (point != c && BlocksEar(point, a, ear, c, minX, minY, maxX, maxY))
                    return false;
            }
            return true;
        }

        private static bool BlocksEar(Node point, Node a, Node b, Node c, double minX, double minY, double maxX, double maxY)
            => point.X >= minX && point.X <= maxX && point.Y >= minY && point.Y <= maxY && !SamePoint(a, point)
                && PointInTriangle(a.X, a.Y, b.X, b.Y, c.X, c.Y, point.X, point.Y)
                && Area(point.Previous, point, point.Next) >= 0;

        private void AddTriangle(Node a, Node b, Node c)
        {
            _triangles.Add(a.Index);
            _triangles.Add(b.Index);
            _triangles.Add(c.Index);
        }

        private Node CureLocalIntersections(Node start)
        {
            Node point = start;
            bool cured = false;
            do
            {
                CheckCancellation();
                Node a = point.Previous, b = point.Next.Next;
                if (Intersects(a, point, point.Next, b, includeBoundary: false) && LocallyInside(a, b) && LocallyInside(b, a))
                {
                    AddTriangle(a, point, b);
                    RemoveNode(point);
                    RemoveNode(point.Next);
                    point = start = b;
                    cured = true;
                }
                point = point.Next;
            } while (point != start);
            return cured ? FilterPoints(point) : point;
        }

        private void SplitAndCut(Node start, double minX, double minY, double inverseSize)
        {
            Node a = start;
            do
            {
                for (Node b = a.Next.Next; b != a.Previous; b = b.Next)
                {
                    CheckCancellation();
                    if (a.Index == b.Index || !IsValidDiagonal(a, b))
                        continue;
                    Node c = SplitPolygon(a, b);
                    a = FilterPoints(a, a.Next);
                    c = FilterPoints(c, c.Next);
                    Cut(a, minX, minY, inverseSize);
                    Cut(c, minX, minY, inverseSize);
                    return;
                }
                a = a.Next;
            } while (a != start);
        }

        private Node EliminateHoles(ReadOnlySpan<double> points, ReadOnlySpan<int> offsets, Node outer)
        {
            var queue = ArrayPool<Hole>.Shared.Rent(offsets.Length);
            try
            {
                for (int i = 0; i < offsets.Length; i++)
                {
                    int end = i + 1 < offsets.Length ? offsets[i + 1] * 2 : points.Length;
                    var ring = LinkedList(points, offsets[i] * 2, end, clockwise: false)!;
                    if (ring == ring.Next) ring.Steiner = true;
                    queue[i] = new(GetLeftmost(ring), i);
                }
                Array.Sort(queue, 0, offsets.Length, HoleOrder.Instance);
                int maxBlocks = (points.Length / 2 + 2 * offsets.Length + BlockLength - 1) / BlockLength + offsets.Length + 2;
                var blocks = ArrayPool<Block>.Shared.Rent(maxBlocks);
                try
                {
                    IndexSegment(blocks, outer, outer);
                    _blocks = blocks;
                    foreach (ref readonly Hole hole in queue.AsSpan(0, offsets.Length))
                    {
                        CheckCancellation();
                        var bridge = FindHoleBridge(hole.Leftmost, outer);
                        if (bridge == null) continue;
                        Node reverse = SplitPolygon(bridge, hole.Leftmost);
                        IndexSegment(blocks, bridge, reverse.Next.Next);
                        FilterPoints(reverse, reverse.Next);
                        outer = FilterPoints(bridge, bridge.Next);
                    }
                }
                finally
                {
                    _blocks = null;
                    ArrayPool<Block>.Shared.Return(blocks, clearArray: true);
                }
                return FilterPoints(outer);
            }
            finally { ArrayPool<Hole>.Shared.Return(queue, clearArray: true); }
        }

        private sealed class HoleOrder : IComparer<Hole>
        {
            internal static readonly HoleOrder Instance = new();

            public int Compare(Hole first, Hole second)
            {
                Node a = first.Leftmost, b = second.Leftmost;
                double delta = a.X - b.X;
                if (delta == 0 || double.IsNaN(delta)) delta = a.Y - b.Y;
                if (delta == 0 || double.IsNaN(delta))
                    delta = (a.Next.Y - a.Y) / (a.Next.X - a.X) - (b.Next.Y - b.Y) / (b.Next.X - b.X);
                // JS sort is stable even if the slope difference compares as NaN.
                return delta < 0 ? -1 : delta > 0 ? 1 : first.Order.CompareTo(second.Order);
            }
        }

        private void IndexSegment(Span<Block> blocks, Node head, Node stop)
        {
            Node point = head;
            do
            {
                CheckCancellation();
                int index = _blockCount++;
                var block = new Block
                {
                    Head = point,
                    MinX = double.PositiveInfinity,
                    MinY = double.PositiveInfinity,
                    MaxX = double.NegativeInfinity,
                    MaxY = double.NegativeInfinity
                };
                int count = 0;
                do
                {
                    Node next = point.Next;
                    point.Z = index;
                    block.Include(point);
                    block.Include(next);
                    point = next;
                } while (++count < BlockLength && point != stop);
                block.Stop = point;
                blocks[index] = block;
            } while (point != stop);
        }

        private static Node LiveNode(Node point)
        {
            while (point.Previous.Next != point)
                point = point.Next;
            return point;
        }

        private Node? FindHoleBridge(Node hole, Node outer)
        {
            double hx = hole.X, hy = hole.Y;
            double qx = double.NegativeInfinity;
            Node? candidate = null;
            if (SamePoint(hole, outer)) return outer;

            // Search the first visible outer edge to the left of the hole.
            var blocks = _blocks!.AsSpan(0, _blockCount);
            foreach (ref Block block in blocks)
            {
                CheckCancellation();
                if (hy < block.MinY || hy > block.MaxY || block.MinX > hx || block.MaxX <= qx)
                    continue;
                Node stop = block.Stop = LiveNode(block.Stop);
                Node point = block.Head = LiveNode(block.Head);
                do
                {
                    if (point.Previous.Next == point)
                    {
                        Node next = point.Next;
                        if (SamePoint(hole, next)) return next;
                        if (hy <= point.Y && hy >= next.Y && next.Y != point.Y)
                        {
                            double x = point.X + (hy - point.Y) * (next.X - point.X) / (next.Y - point.Y);
                            if (x <= hx && x > qx)
                            {
                                qx = x;
                                candidate = point.X < next.X ? point : next;
                                if (x == hx) return candidate;
                            }
                        }
                    }
                    point = point.Next;
                } while (point != stop);
            }
            if (candidate == null) return null;

            // Prefer the visible point with the shallowest slope inside that bridge triangle.
            double mx = candidate.X, my = candidate.Y;
            double minY = Math.Min(hy, my), maxY = Math.Max(hy, my);
            double tanMin = double.PositiveInfinity;
            foreach (ref Block block in blocks)
            {
                CheckCancellation();
                if (block.MaxX < mx || block.MinX > hx || block.MaxY < minY || block.MinY > maxY)
                    continue;
                Node stop = block.Stop = LiveNode(block.Stop);
                Node point = block.Head = LiveNode(block.Head);
                do
                {
                    if (point.Previous.Next == point && hx >= point.X && point.X >= mx && hx != point.X
                        && PointInTriangle(hy < my ? hx : qx, hy, mx, my, hy < my ? qx : hx, hy, point.X, point.Y))
                    {
                        double tangent = Math.Abs(hy - point.Y) / (hx - point.X);
                        bool visible = LocallyInside(point, hole) || point.Y == hy && point.Next.Y == hy && point.Next.X > hx;
                        if (visible && (tangent < tanMin || tangent == tanMin
                            && (point.X > candidate.X || point.X == candidate.X && SectorContainsSector(candidate, point))))
                        {
                            candidate = point;
                            tanMin = tangent;
                        }
                    }
                    point = point.Next;
                } while (point != stop);
            }
            return candidate;
        }

        private Node GetLeftmost(Node start)
        {
            Node point = start, leftmost = start;
            do
            {
                CheckCancellation();
                if (point.X < leftmost.X || point.X == leftmost.X && point.Y < leftmost.Y)
                    leftmost = point;
                point = point.Next;
            } while (point != start);
            return leftmost;
        }

        private void IndexCurve(Node start, double minX, double minY, double inverseSize)
        {
            int count = 0;
            Node point = start;
            do
            {
                CheckCancellation();
                point.Z = ZOrder(point.X, point.Y, minX, minY, inverseSize);
                count++;
                point = point.Next;
            } while (point != start);
            Node[] rented = ArrayPool<Node>.Shared.Rent(count);
            try
            {
                var nodes = rented.AsSpan(0, count);
                for (int i = 0; i < count; i++)
                {
                    CheckCancellation();
                    nodes[i] = point;
                    point = point.Next;
                }
                SortNodes(nodes);
                Node? previous = null;
                foreach (Node node in nodes)
                {
                    CheckCancellation();
                    node.PreviousZ = previous;
                    if (previous != null) previous.NextZ = node;
                    previous = node;
                }
                previous!.NextZ = null;
            }
            finally { ArrayPool<Node>.Shared.Return(rented, clearArray: true); }
        }

        private void SortNodes(Span<Node> nodes)
        {
            if (nodes.Length <= 32)
            {
                for (int i = 1; i < nodes.Length; i++)
                {
                    Node node = nodes[i];
                    int j = i - 1;
                    while (j >= 0 && nodes[j].Z > node.Z)
                    {
                        nodes[j + 1] = nodes[j];
                        j--;
                    }
                    nodes[j + 1] = node;
                }
                return;
            }
            Node[] rented = ArrayPool<Node>.Shared.Rent(nodes.Length);
            try
            {
                var buffer = rented.AsSpan(0, nodes.Length);
                Span<int> counts = stackalloc int[256];
                RadixPass(nodes, buffer, 0, counts);
                RadixPass(buffer, nodes, 8, counts);
                RadixPass(nodes, buffer, 16, counts);
                RadixPass(buffer, nodes, 24, counts);
            }
            finally { ArrayPool<Node>.Shared.Return(rented, clearArray: true); }
        }

        private void RadixPass(ReadOnlySpan<Node> source, Span<Node> destination, int shift, Span<int> counts)
        {
            counts.Clear();
            foreach (Node node in source)
            {
                CheckCancellation();
                counts[(node.Z >>> shift) & 255]++;
            }
            int sum = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                int count = counts[i];
                counts[i] = sum;
                sum += count;
            }
            foreach (Node node in source)
            {
                CheckCancellation();
                destination[counts[(node.Z >>> shift) & 255]++] = node;
            }
        }

        private bool IsValidDiagonal(Node a, Node b)
        {
            bool zeroLength = SamePoint(a, b) && Area(a.Previous, a, a.Next) > 0 && Area(b.Previous, b, b.Next) > 0;
            return a.Next.Index != b.Index
                && (zeroLength || LocallyInside(a, b) && LocallyInside(b, a)
                    && (Area(a.Previous, a, b.Previous) != 0 || Area(a, b.Previous, b) != 0))
                && !IntersectsPolygon(a, b) && (zeroLength || MiddleInside(a, b));
        }

        private bool IntersectsPolygon(Node a, Node b)
        {
            double minX = Math.Min(a.X, b.X), maxX = Math.Max(a.X, b.X);
            double minY = Math.Min(a.Y, b.Y), maxY = Math.Max(a.Y, b.Y);
            Node point = a;
            do
            {
                CheckCancellation();
                Node next = point.Next;
                bool outside = point.X > maxX && next.X > maxX || point.X < minX && next.X < minX
                    || point.Y > maxY && next.Y > maxY || point.Y < minY && next.Y < minY;
                if (!outside && point.Index != a.Index && next.Index != a.Index
                    && point.Index != b.Index && next.Index != b.Index && Intersects(point, next, a, b))
                    return true;
                point = next;
            } while (point != a);
            return false;
        }

        private bool MiddleInside(Node a, Node b)
        {
            Node point = a;
            bool inside = false;
            double x = (a.X + b.X) / 2, y = (a.Y + b.Y) / 2;
            do
            {
                CheckCancellation();
                Node next = point.Next;
                if ((point.Y > y) != (next.Y > y) && x < (next.X - point.X) * (y - point.Y) / (next.Y - point.Y) + point.X)
                    inside = !inside;
                point = next;
            } while (point != a);
            return inside;
        }

        private void RemoveNode(Node point)
        {
            point.Next.Previous = point.Previous;
            point.Previous.Next = point.Next;
            if (point.PreviousZ != null) point.PreviousZ.NextZ = point.NextZ;
            if (point.NextZ != null) point.NextZ.PreviousZ = point.PreviousZ;
            if (_blocks != null) _blocks[point.Previous.Z].Include(point.Next);
        }
    }

    private static int ZOrder(double x, double y, double minX, double minY, double inverseSize)
        => SpreadBits((x - minX) * inverseSize) | SpreadBits((y - minY) * inverseSize) << 1;

    private static int SpreadBits(double coordinate)
    {
        // This is JS ToInt32 followed by the same four interleaving masks.
        int bits = double.IsFinite(coordinate)
            ? unchecked((int)(long)(Math.Truncate(coordinate) % 4294967296d))
            : 0;
        bits = (bits | bits << 8) & 0x00FF00FF;
        bits = (bits | bits << 4) & 0x0F0F0F0F;
        bits = (bits | bits << 2) & 0x33333333;
        return (bits | bits << 1) & 0x55555555;
    }

    private static bool SectorContainsSector(Node a, Node b)
        => Area(a.Previous, a, b.Previous) < 0 && Area(b.Next, a, a.Next) < 0;

    private static double Area(Node p, Node q, Node r)
        => (q.Y - p.Y) * (r.X - q.X) - (q.X - p.X) * (r.Y - q.Y);

    private static bool SamePoint(Node a, Node b) => a.X == b.X && a.Y == b.Y;

    private static bool PointInTriangle(double ax, double ay, double bx, double by, double cx, double cy, double px, double py)
        => (cx - px) * (ay - py) >= (ax - px) * (cy - py)
            && (ax - px) * (by - py) >= (bx - px) * (ay - py)
            && (bx - px) * (cy - py) >= (cx - px) * (by - py);

    private static bool LocallyInside(Node a, Node b)
        => Area(a.Previous, a, a.Next) < 0
            ? Area(a, b, a.Next) >= 0 && Area(a, a.Previous, b) >= 0
            : Area(a, b, a.Previous) < 0 || Area(a, a.Next, b) < 0;

    private static bool Intersects(Node p1, Node q1, Node p2, Node q2, bool includeBoundary = true)
    {
        double o1 = Area(p1, q1, p2), o2 = Area(p1, q1, q2);
        double o3 = Area(p2, q2, p1), o4 = Area(p2, q2, q1);
        if ((o1 > 0 && o2 < 0 || o1 < 0 && o2 > 0) && (o3 > 0 && o4 < 0 || o3 < 0 && o4 > 0))
            return true;
        return includeBoundary && (o1 == 0 && OnSegment(p1, p2, q1) || o2 == 0 && OnSegment(p1, q2, q1)
            || o3 == 0 && OnSegment(p2, p1, q2) || o4 == 0 && OnSegment(p2, q1, q2));
    }

    private static bool OnSegment(Node p, Node q, Node r)
        => q.X <= Math.Max(p.X, r.X) && q.X >= Math.Min(p.X, r.X)
            && q.Y <= Math.Max(p.Y, r.Y) && q.Y >= Math.Min(p.Y, r.Y);

    private static Node SplitPolygon(Node a, Node b)
    {
        var a2 = new Node(a.Index, a.X, a.Y);
        var b2 = new Node(b.Index, b.X, b.Y);
        Node next = a.Next, previous = b.Previous;
        a.Next = b;
        b.Previous = a;
        a2.Next = next;
        next.Previous = a2;
        b2.Next = a2;
        a2.Previous = b2;
        previous.Next = b2;
        b2.Previous = previous;
        return b2;
    }

    private static Node InsertNode(int index, double x, double y, Node? last)
    {
        var point = new Node(index, x, y);
        if (last == null)
        {
            point.Previous = point;
            point.Next = point;
        }
        else
        {
            point.Next = last.Next;
            point.Previous = last;
            last.Next.Previous = point;
            last.Next = point;
        }
        return point;
    }
}
