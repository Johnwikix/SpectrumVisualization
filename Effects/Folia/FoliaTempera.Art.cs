using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    /// <summary>Builds the immutable geometry of one Tempera composition on the scene worker.</summary>
    private sealed partial class Composition(double width, double height, long seed, double flowAngle,
        ArtPalette palette, ArtDecor decor, bool showDecor, CancellationToken token)
    {
        private readonly double _width = width, _height = height, _flowAngle = flowAngle;
        private readonly double _bleed = Math.Max(width, height) * .17;
        private readonly long _seed = seed;
        private readonly ArtPalette _palette = palette;
        private readonly ArtDecor _decor = decor;
        private readonly bool _showDecor = showDecor;
        private readonly List<Node> _nodes = [];

        internal readonly record struct ArtOptions(double? Delay = null, double? Span = null, double? EnterDX = null,
            double? EnterDY = null, bool Grow = false, bool Drift = false, double? Alpha = null,
            bool? Edge = null, double? EdgeWidth = null);
        private readonly record struct Point(double X, double Y);
        private readonly record struct Line(double X1, double Y1, double X2, double Y2);
        private readonly record struct Disc(double X, double Y, double Radius);
        private readonly record struct Mark(double X, double Y, double Size, double Rotation);
        private readonly record struct Hatch(double Angle, double Spacing, double Width);
        private readonly record struct Panel(double[] Polygon, int Tone, double EnterDX, double EnterDY);
        private readonly record struct Rect(double X, double Y, double Width, double Height);
        private readonly record struct Slot(double[] Polygon, double EnterDX, double EnterDY);
        private readonly record struct Group(double Rotation, double X, double Y);
        private sealed record Path(double[] Points, bool Closed, bool Stroke, int Color, double Width, double Alpha, double[][]? Holes = null);
        private sealed class Shape
        {
            internal Point Pivot;
            internal readonly List<Path> Paths = [];
        }

        internal Node[] Draw(string kind, bool sharedDecor)
        {
            token.ThrowIfCancellationRequested();
            DrawComposition(kind);
            if (sharedDecor)
            {
                AddCrossingLines();
                if (_showDecor) AddMotif();
            }
            return _nodes.ToArray();
        }

        private static double Hash01(double seed, double index, double salt) =>
            ArtHash(seed, index, salt);
        private static double Length(double x, double y) => Math.Sqrt(x * x + y * y);
        private static double Round(double n) => Math.Floor(n + .5);
        private static Group CreateGroup(double rotation, double x, double y) => new(rotation, x, y);

        private void Add(Shape shape, ArtOptions? options = null, Group group = default)
        {
            token.ThrowIfCancellationRequested();
            var o = options.GetValueOrDefault();
            var primitives = new List<Primitive>();
            var pivot = shape.Pivot;
            double c = Math.Cos(group.Rotation), s = Math.Sin(group.Rotation);
            Vector2 Transform(double x, double y)
            {
                // The reference subtracts the local pivot before restoring it and applying the group.
                double localX = (x - pivot.X) + pivot.X, localY = (y - pivot.Y) + pivot.Y;
                return new(FoliaPlanNumber.ToSingle(localX * c - localY * s + group.X),
                    FoliaPlanNumber.ToSingle(localX * s + localY * c + group.Y));
            }
            foreach (Path path in shape.Paths)
            {
                token.ThrowIfCancellationRequested();
                var rgb = new Vector3((path.Color >> 16 & 255) / 255f, (path.Color >> 8 & 255) / 255f, (path.Color & 255) / 255f);
                var points = path.Points;
                if (path.Stroke)
                {
                    int n = points.Length / 2;
                    for (int i = 1; i < n + (path.Closed ? 1 : 0); i++)
                    {
                        int a = (i - 1) * 2, b = (i % n) * 2;
                        primitives.Add(new(1, rgb, FoliaPlanNumber.ToSingle(path.Alpha), FoliaPlanNumber.ToSingle(path.Width),
                            Transform(points[a], points[a + 1]), Transform(points[b], points[b + 1]), default));
                    }
                    continue;
                }
                if (points.Length < 6) continue;
                int[] starts = [];
                if (path.Holes is { Length: > 0 } holes)
                {
                    var flat = new List<double>(points);
                    var offsets = new List<int>(holes.Length);
                    foreach (var hole in holes)
                    {
                        if (hole.Length < 6) continue;
                        offsets.Add(flat.Count / 2);
                        flat.AddRange(hole);
                    }
                    points = flat.ToArray();
                    starts = offsets.ToArray();
                }
                var indices = FoliaEarcut.Triangulate(points, starts, token);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = indices[i] * 2, b = indices[i + 1] * 2, d = indices[i + 2] * 2;
                    primitives.Add(new(2, rgb, FoliaPlanNumber.ToSingle(path.Alpha), 0, Transform(points[a], points[a + 1]),
                        Transform(points[b], points[b + 1]), Transform(points[d], points[d + 1])));
                }
            }
            _nodes.Add(new(Transform(pivot.X, pivot.Y), FoliaPlanNumber.ToSingle(group.Rotation),
                FoliaPlanNumber.ToSingle(o.Alpha ?? 1), new(FoliaPlanNumber.ToSingle(o.EnterDX ?? 0), FoliaPlanNumber.ToSingle(o.EnterDY ?? 0)),
                FoliaPlanNumber.ToSingle(o.Delay ?? 0), FoliaPlanNumber.ToSingle(o.Span ?? .45), o.Drift, o.Grow,
                FoliaPlanNumber.ToSingle(Hash01(_seed, _nodes.Count + 1, 173) * Math.PI * 2), primitives.ToArray()));
        }

        private static double[] RectPolygon(double x, double y, double w, double h) =>
            [x, y, x + w, y, x + w, y + h, x, y + h];
        private static double[] DiamondPolygon(double x, double y, double rx, double ry) =>
            [x, y - ry, x + rx, y, x, y + ry, x - rx, y];
        private static double[] CirclePolygon(double cx, double cy, double radius, double segments = 28)
        {
            int n = (int)Math.Max(6, Round(segments));
            var coords = new double[n * 2];
            for (int i = 0; i < n; i++)
            {
                double angle = (double)i / n * (Math.PI * 2);
                coords[i * 2] = cx + Math.Cos(angle) * radius;
                coords[i * 2 + 1] = cy + Math.Sin(angle) * radius;
            }
            return coords;
        }

        private static Shape DrawPolygonFill(double[] polygon, int color, double alpha = 1) =>
            new() { Paths = { new(polygon, true, false, color, 0, alpha) } };
        private static Shape DrawPolygonFillWithHoles(double[] polygon, double[][] holes, int color, double alpha = 1) =>
            new() { Paths = { new(polygon, true, false, color, 0, alpha, holes) } };
        private static Shape DrawPolygonOutline(double[] polygon, int color, double width, double alpha = 1) =>
            new() { Paths = { new(polygon, true, true, color, width, alpha) } };
        private static Shape DrawPolyline(double[] points, int color, double width, double alpha = 1)
        {
            var shape = new Shape();
            if (points.Length >= 4) shape.Paths.Add(new(points, false, true, color, width, alpha));
            return shape;
        }

        private static Shape DrawLines(Line[] lines, int color, double width, double alpha = 1)
        {
            var shape = new Shape();
            foreach (var line in lines)
                shape.Paths.Add(new([line.X1, line.Y1, line.X2, line.Y2], false, true, color, width, alpha));
            return shape;
        }

        private static Shape DiscShape(Disc[] discs, int color, double alpha, bool stroke, double width)
        {
            var shape = new Shape();
            if (discs.Length == 0) return shape;
            double x0 = double.PositiveInfinity, y0 = x0, x1 = double.NegativeInfinity, y1 = x1;
            foreach (Disc d in discs)
            {
                // The recorder's circle uses 64 vertices and multiplies PI and 2 separately.
                var coords = new double[128];
                double radius = Math.Max(.5, d.Radius);
                for (int i = 0; i < 64; i++)
                {
                    double a = i / 64d * Math.PI * 2;
                    coords[i * 2] = d.X + Math.Cos(a) * radius;
                    coords[i * 2 + 1] = d.Y + Math.Sin(a) * radius;
                }
                shape.Paths.Add(new(coords, true, stroke, color, width, alpha));
                x0 = Math.Min(x0, d.X - d.Radius);
                x1 = Math.Max(x1, d.X + d.Radius);
                y0 = Math.Min(y0, d.Y - d.Radius);
                y1 = Math.Max(y1, d.Y + d.Radius);
            }
            shape.Pivot = new((x0 + x1) / 2, (y0 + y1) / 2);
            return shape;
        }
        private static Shape DrawDiscs(Disc[] discs, int color, double alpha = 1) => DiscShape(discs, color, alpha, false, 0);
        private static Shape DrawRings(Disc[] discs, int color, double width, double alpha = 1) => DiscShape(discs, color, alpha, true, width);
        private static Shape DrawConcentricDiamonds(double cx, double cy, double rx, double ry, double rings, int color, double alpha = 1)
        {
            var shape = new Shape { Pivot = new(cx, cy) };
            for (int i = 0; i < Math.Max(1, rings); i++)
            {
                double factor = 1 - i * .22;
                shape.Paths.Add(new(DiamondPolygon(cx, cy, rx * factor, ry * factor), true, true, color, i % 2 == 0 ? 3.5 : 1.4, alpha));
            }
            return shape;
        }
        private static Shape DrawSquareMarks(Mark[] marks, int color, double alpha = 1)
        {
            var shape = new Shape();
            foreach (var m in marks) shape.Paths.Add(new(RectPolygon(m.X - m.Size / 2, m.Y - m.Size / 2, m.Size, m.Size), true, false, color, 0, alpha));
            return shape;
        }
        private static Shape DrawCrossMarks(Mark[] marks, int color, double width, double alpha = 1)
        {
            var shape = new Shape();
            foreach (var m in marks)
            {
                double c = Math.Cos(m.Rotation + Math.PI / 4) * m.Size, s = Math.Sin(m.Rotation + Math.PI / 4) * m.Size;
                shape.Paths.Add(new([m.X - c, m.Y - s, m.X + c, m.Y + s], false, true, color, width, alpha));
                shape.Paths.Add(new([m.X - s, m.Y + c, m.X + s, m.Y - c], false, true, color, width, alpha));
            }
            return shape;
        }
    }

    private readonly record struct ArtPalette(int Paper, int Ink, int Tone1, int Tone2, int Tone3, int Tone4, int Accent, int Line);
    private readonly record struct ArtDecor(string Motif, double HatchAngle, int CrossCount, uint ScribbleSeed);
    private static double ArtHash(double seed, double index, double salt) =>
        unchecked(((uint)((long)seed + ((long)index + 1) * 97) ^ (uint)(long)salt) * 2654435761u) / 4294967296d;
}
