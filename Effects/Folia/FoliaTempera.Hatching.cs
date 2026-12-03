using System;
using System.Collections.Generic;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private static Hatch BuildHatchSpec(double seed, double salt, double scale = 1)
        {
            ReadOnlySpan<double> angles = [-Math.PI / 4, Math.PI / 4, -Math.PI / 3, Math.PI / 6];
            ReadOnlySpan<double> spacings = [9, 13, 18];
            double spacing = spacings[(int)(Hash01(seed, 2, salt) * 3)] * scale;
            return new(angles[(int)(Hash01(seed, 1, salt) * 4)], spacing, Math.Max(.8, spacing * (.16 + Hash01(seed, 3, salt) * .14)));
        }

        private static Line? ClipToConvex(double[] polygon, double cx, double cy, double ax, double ay, double dx, double dy, double span)
        {
            double lo = -span, hi = span;
            for (int i = 0; i < polygon.Length; i += 2)
            {
                int next = (i + 2) % polygon.Length;
                double x = polygon[i], y = polygon[i + 1];
                double nx = polygon[next + 1] - y, ny = -(polygon[next] - x);
                if (nx * (cx - x) + ny * (cy - y) > 0) { nx = -nx; ny = -ny; }
                double denominator = nx * dx + ny * dy, numerator = nx * (ax - x) + ny * (ay - y);
                if (Math.Abs(denominator) < 1e-9)
                {
                    if (numerator > 0) return null;
                    continue;
                }
                double t = -numerator / denominator;
                if (denominator > 0) hi = Math.Min(hi, t);
                else lo = Math.Max(lo, t);
                if (lo > hi) return null;
            }
            return hi - lo < .5 ? null : new(ax + dx * lo, ay + dy * lo, ax + dx * hi, ay + dy * hi);
        }

        private static Shape DrawHatchFill(double[] polygon, Hatch spec, int color, double alpha = 1)
        {
            double x0 = double.PositiveInfinity, y0 = x0, x1 = double.NegativeInfinity, y1 = x1, sumX = 0, sumY = 0;
            for (int i = 0; i < polygon.Length; i += 2)
            {
                double x = polygon[i], y = polygon[i + 1];
                sumX += x;
                sumY += y;
                x0 = Math.Min(x, x0); x1 = Math.Max(x, x1);
                y0 = Math.Min(y, y0); y1 = Math.Max(y, y1);
            }
            double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2, diagonal = Length(x1 - x0, y1 - y0);
            var shape = new Shape { Pivot = new(cx, cy) };
            if (polygon.Length < 6 || spec.Spacing <= 0 || diagonal <= 0) return shape;
            double dx = Math.Cos(spec.Angle), dy = Math.Sin(spec.Angle);
            int steps = (int)Math.Min(160, Math.Ceiling(diagonal / (spec.Spacing * 2)) + 2);
            int count = polygon.Length / 2;
            for (int i = -steps; i <= steps; i++)
            {
                double offset = i * spec.Spacing;
                if (ClipToConvex(polygon, sumX / count, sumY / count, cx - dy * offset, cy + dx * offset, dx, dy, diagonal) is { } line)
                    shape.Paths.Add(new([line.X1, line.Y1, line.X2, line.Y2], false, true, color, spec.Width, alpha));
            }
            return shape;
        }

        private static double[] BuildScribblePath(double seed, double salt, double cx, double cy, double radius, double turns = 2)
        {
            int n = (int)Math.Max(13, Round(13 * Math.Max(1, turns)));
            var coords = new double[(n + 1) * 2];
            for (int i = 0; i <= n; i++)
            {
                double p = (double)i / n, a = p * (Math.PI * 2) * Math.Max(1, turns);
                double r = radius * (.52 + .48 * p) + (Hash01(seed, i, salt) - .5) * radius * .26;
                a += (Hash01(seed, i, salt + 7) - .5) * .22;
                coords[i * 2] = cx + Math.Cos(a) * r;
                coords[i * 2 + 1] = cy + Math.Sin(a) * r * .82;
            }
            return coords;
        }

        private static double[] BuildWavyPath(double seed, double salt, double x0, double x1, double y, double amplitude, double steps = 24)
        {
            int n = (int)Math.Max(2, Round(steps));
            var coords = new double[(n + 1) * 2];
            double phase = Hash01(seed, 0, salt) * (Math.PI * 2);
            for (int i = 0; i <= n; i++)
            {
                double p = (double)i / n, wave = Math.Sin(p * (Math.PI * 2) * 1.5 + phase);
                coords[i * 2] = x0 + (x1 - x0) * p;
                coords[i * 2 + 1] = y + wave * amplitude + (Hash01(seed, i, salt) - .5) * amplitude * .5;
            }
            return coords;
        }

        private static Mark[] BuildMarkRow(double seed, double salt, double x, double y, double count, double spacing, double size, double angle)
        {
            var marks = new Mark[(int)Math.Max(0, Round(count))];
            double dx = Math.Cos(angle), dy = Math.Sin(angle);
            for (int i = 0; i < marks.Length; i++)
            {
                double distance = i * spacing + (Hash01(seed, i, salt) - .5) * spacing * .16;
                marks[i] = new(x + dx * distance, y + dy * distance, size * (.82 + Hash01(seed, i, salt + 3) * .36), (Hash01(seed, i, salt + 11) - .5) * .3);
            }
            return marks;
        }
        private static Mark[] BuildCrossRow(double seed, double salt, double x, double y, double n, double spacing, double size = 9, double angle = 0) =>
            BuildMarkRow(seed, salt, x, y, n, spacing, size, angle);
        private static Mark[] BuildDotRow(double seed, double salt, double x, double y, double n, double spacing, double size = 4, double angle = Math.PI / 2) =>
            BuildMarkRow(seed, salt, x, y, n, spacing, size, angle);
        private static Mark[] BuildDotGrid(double width, double height, double spacing, double size = 1.6)
        {
            if (spacing <= 0 || width <= 0 || height <= 0) return [];
            int cols = (int)Math.Min(200, Math.Ceiling(width / spacing) + 1), rows = (int)Math.Min(200, Math.Ceiling(height / spacing) + 1);
            var marks = new Mark[cols * rows];
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                    marks[y * cols + x] = new(x * spacing + (y % 2 == 0 ? 0 : spacing / 2), y * spacing, size, 0);
            return marks;
        }
        private static Line[] BuildCrossingLines(double seed, double salt, double width, double height, double count)
        {
            var lines = new Line[(int)Math.Clamp(Round(count), 0, 3)];
            for (int i = 0; i < lines.Length; i++)
            {
                double y = height * (.18 + Hash01(seed, i, salt) * .64);
                double a = (Hash01(seed, i, salt + 5) > .5 ? 1 : -1) * (.07 + Hash01(seed, i, salt + 9) * .11);
                double travel = Math.Tan(a) * (width * .9);
                lines[i] = new(-width * .3, y - travel, width * 1.3, y + travel);
            }
            return lines;
        }
    }
}
