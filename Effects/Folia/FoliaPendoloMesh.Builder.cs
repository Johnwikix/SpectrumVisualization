using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaPendoloMesh
{
    private readonly record struct Point(double X, double Y)
    {
        // Preserve the planner's binary64 sum of squares at nearly collinear joins.
        internal double Length => Math.Sqrt(X * X + Y * Y);
        internal static Point Polar(double radius, double angle) => new(radius * Math.Cos(angle), radius * Math.Sin(angle));
        public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y);
        public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);
        public static Point operator *(Point a, double scale) => new(a.X * scale, a.Y * scale);
    }

    private sealed class Builder(CancellationToken token)
    {
        private readonly ArrayBufferWriter<float> _vertices = new();
        internal ReadOnlySpan<float> Vertices => _vertices.WrittenSpan;
        internal List<Part> Parts { get; } = new(21);

        internal void StartPart(Point origin, float angle = 0, Vector4 coefficients = default,
            Vector3 orbit = default, bool orbiting = false)
        {
            token.ThrowIfCancellationRequested();
            Parts.Add(new(new((float)origin.X, (float)origin.Y), orbit, orbiting, angle, coefficients));
        }

        internal void Triangle(Point a, Point b, Point c, Vector4 color, bool jewel = false)
        {
            Span<float> output = _vertices.GetSpan(21);
            float part = Parts.Count - 1 + (jewel ? .25f : 0);
            WriteVertex(output, a, color, part);
            WriteVertex(output[7..], b, color, part);
            WriteVertex(output[14..], c, color, part);
            _vertices.Advance(21);
        }

        private static void WriteVertex(Span<float> output, Point point, Vector4 color, float part)
        {
            output[0] = (float)point.X;
            output[1] = (float)point.Y;
            output[2] = color.X;
            output[3] = color.Y;
            output[4] = color.Z;
            output[5] = color.W;
            // The integral part selects the transform. The fractional part marks jewel facets.
            output[6] = part;
        }

        internal void Line(Point a, Point b, double width, Vector4 color)
        {
            Point delta = b - a;
            double length = delta.Length;
            if (length < 1e-6) return;
            var normal = new Point(-delta.Y / length, delta.X / length) * (width * .5);
            Triangle(a + normal, a - normal, b + normal, color);
            Triangle(a - normal, b - normal, b + normal, color);
        }

        internal void Circle(Point center, double radius, double width, Vector4 color, int minimumSegments = 64, bool jewel = false)
        {
            if (radius <= 0 || width <= 0) return;
            int segments = Math.Max(minimumSegments, checked((int)Math.Ceiling(radius * 1.25)));
            double inner = Math.Max(0, radius - width * .5), outer = radius + width * .5;
            Point direction = new(1, 0);
            for (int i = 0; i < segments; i++)
            {
                if ((i & 255) == 0) token.ThrowIfCancellationRequested();
                var next = Point.Polar(1, (i + 1) * Math.PI * 2 / segments);
                Point innerA = center + direction * inner, outerA = center + direction * outer;
                Point innerB = center + next * inner, outerB = center + next * outer;
                Triangle(outerA, innerA, outerB, color, jewel);
                Triangle(innerA, innerB, outerB, color, jewel);
                direction = next;
            }
        }

        internal void Jewel(double outer, double inner, Vector4 stroke, Vector4 fill, double outerWidth, double innerWidth)
        {
            Circle(default, outer, outerWidth, stroke, 28, jewel: true);
            Circle(default, inner, innerWidth, fill, 20);
        }

        internal void Wheel(double hub, double rim, int spokes, Vector4 color, double width)
        {
            Circle(default, hub, width, color);
            Circle(default, rim, width, color);
            double step = Math.Tau / spokes;
            for (int i = 0; i < spokes; i++)
                Line(Point.Polar(hub, i * step), Point.Polar(rim, i * step), width, color);
            double middle = (hub + rim) * .5, hole = (rim - hub) * .22;
            for (int i = 0; i < spokes; i++)
                Circle(Point.Polar(middle, i * step + step * .5), hole, width, color, 24);
        }

        internal void Gear(double radius, int teeth, double depth, Vector4 stroke, double width, Vector4? fill = null)
        {
            Span<Point> points = stackalloc Point[4 * teeth];
            double step = Math.Tau / teeth;
            for (int i = 0; i < teeth; i++)
            {
                double angle = i * step;
                points[i * 4] = Point.Polar(radius - depth, angle - step * .22);
                points[i * 4 + 1] = Point.Polar(radius, angle - step * .12);
                points[i * 4 + 2] = Point.Polar(radius, angle + step * .12);
                points[i * 4 + 3] = Point.Polar(radius - depth, angle + step * .22);
            }
            if (fill is { } color)
                for (int i = 0; i < points.Length; i++)
                    Triangle(default, points[i], points[(i + 1) % points.Length], color);
            Polyline(points, width, stroke, closed: true);
        }

        internal void Spring(double start, double end, Vector4 color, double width)
        {
            const int steps = 210;
            const double total = 3.5 * Math.PI * 2;
            Span<Point> points = stackalloc Point[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                double progress = (double)i / steps;
                points[i] = Point.Polar(start + (end - start) * Math.Pow(progress, .9), progress * total);
            }
            Polyline(points, width, color, closed: false);
        }

        // Canvas miter joins share the two strip ends. Emit bevels after all strip triangles
        // to preserve the ordering of translucent pixels in the original clockwork mesh.
        private void Polyline(Span<Point> points, double width, Vector4 color, bool closed)
        {
            int count = 1;
            Point previous = points[0];
            for (int i = 1; i < points.Length; i++)
            {
                Point current = points[i];
                if ((current - previous).Length > 1e-6) points[count++] = current;
                previous = current;
            }
            if (closed && count > 2 && (points[0] - points[count - 1]).Length <= 1e-6) count--;
            if (count < 2) return;
            int segments = closed ? count : count - 1;
            Span<Point> normals = stackalloc Point[segments];
            Span<Point> starts = stackalloc Point[segments];
            Span<Point> ends = stackalloc Point[segments];
            Span<(Point At, Point From, Point To)> bevels = stackalloc (Point, Point, Point)[segments];
            double half = width * .5;
            for (int i = 0; i < segments; i++)
            {
                Point delta = points[(i + 1) % count] - points[i];
                double length = delta.Length;
                normals[i] = new(-delta.Y / length, delta.X / length);
                starts[i] = ends[i] = normals[i] * half;
            }
            int bevelCount = 0, joinCount = closed ? count : count - 2;
            for (int j = 0; j < joinCount; j++)
            {
                int incoming = closed ? (j + segments - 1) % segments : j;
                int outgoing = closed ? j : j + 1;
                Point a = normals[incoming], b = normals[outgoing], sum = a + b;
                double length = sum.Length, cosHalf = length / 2;
                if (length > 1e-6 && 1 / cosHalf <= 10)
                    ends[incoming] = starts[outgoing] = sum * (half / cosHalf / length);
                else
                {
                    double side = a.X * b.Y - a.Y * b.X > 0 ? -1 : 1;
                    Point at = points[outgoing];
                    bevels[bevelCount++] = (at, at + a * half * side, at + b * half * side);
                }
            }
            for (int i = 0; i < segments; i++)
            {
                Point a = points[i], b = points[(i + 1) % count], s = starts[i], e = ends[i];
                Triangle(a + s, a - s, b + e, color);
                Triangle(a - s, b - e, b + e, color);
            }
            foreach (var bevel in bevels[..bevelCount])
                Triangle(bevel.At, bevel.From, bevel.To, color);
        }
    }
}
