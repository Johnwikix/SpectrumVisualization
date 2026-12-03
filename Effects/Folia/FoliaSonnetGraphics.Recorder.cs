using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    internal readonly record struct Point(double X, double Y)
    {
        internal Vector2 ToVector() => new(FoliaPlanNumber.ToSingle(X), FoliaPlanNumber.ToSingle(Y));
        internal static Point Lerp(Point from, Point to, double t) => new(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t);
    }

    private readonly record struct Transform(double A, double B, double C, double D, double X, double Y)
    {
        internal static Transform Identity => new(1, 0, 0, 1, 0, 0);

        internal Transform Append(Shape node)
        {
            double c = Math.Cos(node.Rotation), s = Math.Sin(node.Rotation);
            double a = c * node.ScaleX, b = s * node.ScaleX, cc = -s * node.ScaleY, d = c * node.ScaleY;
            return new(A * a + C * b, B * a + D * b, A * cc + C * d, B * cc + D * d,
                A * node.X + C * node.Y + X, B * node.X + D * node.Y + Y);
        }

        internal Point Apply(Point point) => new(point.X * A + point.Y * C + X, point.X * B + point.Y * D + Y);
        internal double Scale => Math.Sqrt(Math.Abs(A * D - B * C));
    }

    internal readonly record struct Rectangle(double X, double Y, double Width, double Height)
    {
        internal bool Clip(Point a, Point b, out double start, out double end)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            ReadOnlySpan<Point> edges = [new(-dx, a.X - X), new(dx, X + Width - a.X),
                new(-dy, a.Y - Y), new(dy, Y + Height - a.Y)];
            start = 0;
            end = 1;
            foreach (Point edge in edges)
            {
                if (Math.Abs(edge.X) < 1e-9)
                {
                    if (edge.Y < 0) return false;
                }
                else if (edge.X < 0) start = Math.Max(start, edge.Y / edge.X);
                else end = Math.Min(end, edge.Y / edge.X);
            }
            return start <= end;
        }
    }

    internal readonly record struct PathCommand(bool Fill, int Color, double Alpha, double Width,
        List<List<Point>> Paths, Rectangle? Rectangle);

    /// <summary>Records the frozen Folia drawing commands before tessellation.</summary>
    internal sealed class Shape(bool animated = false)
    {
        internal readonly bool Animated = animated;
        internal readonly List<Shape> Children = [];
        internal readonly List<PathCommand> Commands = [];
        internal Shape? Mask;
        internal double X, Y, Rotation;
        internal double ScaleX = 1, ScaleY = 1;
        private List<List<Point>> _paths = [];
        private List<Point>? _path;
        private Point _last;
        private Rectangle? _rectangle;

        internal void SetPosition(double x, double y)
        {
            X = x;
            Y = y;
        }

        internal void SetScale(double x, double y)
        {
            ScaleX = x;
            ScaleY = y;
        }

        internal void Add(Shape shape) => Children.Add(shape);

        internal Shape MoveTo(double x, double y)
        {
            _last = new(x, y);
            _path = [_last];
            _paths.Add(_path);
            return this;
        }

        internal Shape LineTo(double x, double y)
        {
            if (_path == null) MoveTo(_last.X, _last.Y);
            _last = new(x, y);
            _path!.Add(_last);
            return this;
        }

        internal Shape Quadratic(double cx, double cy, double x, double y)
        {
            FlattenCurve([_last, new(cx, cy), new(x, y)], 0);
            return this;
        }

        internal Shape Bezier(double ax, double ay, double bx, double by, double x, double y)
        {
            FlattenCurve([_last, new(ax, ay), new(bx, by), new(x, y)], 0);
            return this;
        }

        private void FlattenCurve(ReadOnlySpan<Point> points, int depth)
        {
            Point a = points[0], b = points[^1];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double length = Distance(dx, dy), error = 0;
            foreach (Point point in points[1..^1])
                error = Math.Max(error, length > 1e-5 ? Math.Abs(dy * (point.X - a.X) - dx * (point.Y - a.Y)) / length
                    : Distance(point.X - a.X, point.Y - a.Y));
            if (error <= .4 || depth >= 12)
            {
                LineTo(b.X, b.Y);
                return;
            }
            Span<Point> row = stackalloc Point[points.Length];
            Span<Point> left = stackalloc Point[points.Length];
            Span<Point> right = stackalloc Point[points.Length];
            points.CopyTo(row);
            left[0] = a;
            right[^1] = b;
            for (int n = points.Length - 1; n > 0; n--)
            {
                for (int i = 0; i < n; i++)
                    row[i] = new((row[i].X + row[i + 1].X) / 2, (row[i].Y + row[i + 1].Y) / 2);
                left[points.Length - n] = row[0];
                right[n - 1] = row[n - 1];
            }
            FlattenCurve(left, depth + 1);
            FlattenCurve(right, depth + 1);
        }

        internal Shape Arc(double cx, double cy, double radius, double start, double end, bool anticlockwise = false)
        {
            double sweep = end - start;
            if (anticlockwise && sweep > 0) sweep -= Math.Tau;
            else if (!anticlockwise && sweep < 0) sweep += Math.Tau;
            int count = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / Math.Max(.025,
                2 * Math.Acos(Math.Max(-1, 1 - .4 / Math.Max(radius, .4))))));
            if (_path == null) MoveTo(cx + Math.Cos(start) * radius, cy + Math.Sin(start) * radius);
            for (int i = 0; i <= count; i++)
            {
                double angle = start + sweep * i / count;
                LineTo(cx + Math.Cos(angle) * radius, cy + Math.Sin(angle) * radius);
            }
            return this;
        }

        internal Shape Circle(double x, double y, double radius)
        {
            // Match the stable starting angle in Spectrum's original recorder.
            double start = Commands.Count * 2.399963229728653 % Math.Tau;
            MoveTo(x + Math.Cos(start) * radius, y + Math.Sin(start) * radius);
            return Arc(x, y, radius, start, start + Math.Tau);
        }

        internal Shape Rect(double x, double y, double width, double height)
        {
            _rectangle = new(x, y, width, height);
            return MoveTo(x, y).LineTo(x + width, y).LineTo(x + width, y + height).LineTo(x, y + height).LineTo(x, y);
        }

        internal Shape Poly(ReadOnlySpan<double> points)
        {
            if (points.IsEmpty) return this;
            MoveTo(points[0], points[1]);
            for (int i = 2; i < points.Length; i += 2)
                LineTo(points[i], points[i + 1]);
            return LineTo(points[0], points[1]);
        }

        internal Shape Stroke(int color = 1, double width = 1, double alpha = 1) => Record(false, color, width, alpha);
        internal Shape Fill(int color = 1, double alpha = 1) => Record(true, color, 1, alpha);

        private Shape Record(bool fill, int color, double width, double alpha)
        {
            if (_paths.Count != 0) Commands.Add(new(fill, color, alpha, width, _paths, _rectangle));
            _paths = [];
            _path = null;
            _rectangle = null;
            return this;
        }
    }

    internal readonly record struct Layer(Shape Shape, int Index, Vector3 Icon);

    private FoliaSonnetGraphics(Command[] commands) => _commands = commands;

    internal static FoliaSonnetGraphics Record(ReadOnlySpan<Layer> layers, CancellationToken token)
    {
        var commands = new List<Command>();
        foreach (ref readonly var layer in layers)
            RecordShape(layer.Shape, layer.Index, commands, Transform.Identity, layer.Icon, token);
        return new(commands.ToArray());
    }

    private static void RecordShape(Shape shape, int layer, List<Command> output, Transform parent, Vector3 icon, CancellationToken token)
    {
        var matrix = parent.Append(shape);
        Vector2 center = matrix.Apply(default).ToVector();
        int fills = 0, strokes = 0;
        foreach (var command in shape.Commands)
        {
            token.ThrowIfCancellationRequested();
            int index = command.Fill ? fills++ : strokes++;
            double delay = shape.Animated ? (index * .6180339887498949 % 1) * (command.Fill ? .45 : .5) : 0;
            uint phase = (uint)((index * 2654435761d) % 4294967296d);
            double span = shape.Animated ? Math.Min((command.Fill ? .4 : .32)
                + phase / 4294967296d * (command.Fill ? .25 : .26), 1 - delay) : 0;
            var properties = new Command(layer, command.Color, FoliaPlanNumber.ToSingle(command.Alpha),
                FoliaPlanNumber.ToSingle(command.Width * matrix.Scale), FoliaPlanNumber.ToSingle(delay),
                FoliaPlanNumber.ToSingle(span), center, icon, false, [], [], []);
            if (command.Fill)
            {
                foreach (var path in command.Paths)
                {
                    if (path.Count < 3) continue;
                    var points = new double[path.Count * 2];
                    var corners = new Vector2[path.Count];
                    for (int i = 0; i < path.Count; i++)
                    {
                        var point = matrix.Apply(path[i]);
                        points[i * 2] = point.X;
                        points[i * 2 + 1] = point.Y;
                        corners[i] = point.ToVector();
                    }
                    int[] indices = FoliaEarcut.Triangulate(points, [], token);
                    var triangles = new Triangle[indices.Length / 3];
                    for (int i = 0; i < triangles.Length; i++)
                        triangles[i] = new(corners[indices[i * 3]], corners[indices[i * 3 + 1]], corners[indices[i * 3 + 2]]);
                    output.Add(properties with
                    {
                        Rectangle = command.Rectangle.HasValue && command.Paths.Count == 1 && path.Count == 5,
                        Corners = corners,
                        Triangles = triangles
                    });
                }
            }
            else if (RecordStroke(command.Paths, shape.Mask?.Commands[0].Rectangle, matrix, token) is { Length: > 0 } segments)
                output.Add(properties with { Segments = segments });
        }
        foreach (var child in shape.Children)
        {
            if (!shape.Children.Exists(node => node.Mask == child))
                RecordShape(child, layer, output, matrix, icon, token);
        }
    }

    private static Segment[] RecordStroke(List<List<Point>> paths, Rectangle? mask, Transform matrix, CancellationToken token)
    {
        double length = 0;
        var segments = new List<(Point A, Point B, double Start, double End)>();
        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();
            for (int i = 1; i < path.Count; i++)
            {
                Point a = path[i - 1], b = path[i];
                double distance = Distance(b.X - a.X, b.Y - a.Y);
                double start = 0, end = 1;
                if ((mask == null || mask.Value.Clip(a, b, out start, out end)) && distance > 1e-6)
                    segments.Add((matrix.Apply(Point.Lerp(a, b, start)), matrix.Apply(Point.Lerp(a, b, end)),
                        length + distance * start, length + distance * end));
                length += distance;
            }
        }
        var result = new Segment[segments.Count];
        for (int i = 0; i < result.Length; i++)
        {
            var (a, b, start, end) = segments[i];
            result[i] = new(a.ToVector(), b.ToVector(), FoliaPlanNumber.ToSingle(start / length), FoliaPlanNumber.ToSingle(end / length));
        }
        return result;
    }

    private static double Distance(double dx, double dy) => Math.Sqrt(dx * dx + dy * dy);
}
