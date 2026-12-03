// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private double[] EllipsePolygon(double cx, double cy, double rx, double ry, double segments = 32d)
        {
            var count = Math.Max(8d, Round(segments));
            List<double> points = [];
            for (double index = 0d; index < count; index += 1d)
            {
                var angle = index / count * Math.Tau;
                points.Add(cx + Math.Cos(angle) * rx);
                points.Add(cy + Math.Sin(angle) * ry);
            }
            return points.ToArray();
        }

        private double[] RoundedRectPolygon(double x, double y, double width, double height, double radius, double cornerSegments = 6d)
        {
            var limit = Math.Max(0d, Math.Min(radius, Math.Min(width, height) / 2d));
            var steps = Math.Max(1d, Round(cornerSegments));
            var corners = new double[][] { new double[] { x + width - limit, y + limit, -Math.PI / 2d },
                new double[] { x + width - limit, y + height - limit, 0d }, new double[] { x + limit, y + height - limit, Math.PI / 2d },
                new double[] { x + limit, y + limit, Math.PI } };
            List<double> points = [];
            for (int itemIndex1 = 0; itemIndex1 < corners.Length; itemIndex1++)
            {
                var ccx = corners[itemIndex1][0];
                var ccy = corners[itemIndex1][1];
                var start = corners[itemIndex1][2];
                for (double step = 0d; step <= steps; step += 1d)
                {
                    var angle = start + step / steps * (Math.PI / 2d);
                    points.Add(ccx + Math.Cos(angle) * limit);
                    points.Add(ccy + Math.Sin(angle) * limit);
                }
            }
            return points.ToArray();
        }

        private double[] RotatePolygon(double[] polygon, double cx, double cy, double angle)
        {
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);
            List<double> points = [];
            for (double index = 0d; index < polygon.Length; index += 2d)
            {
                var dx = polygon[(int)(index)] - cx;
                var dy = polygon[(int)(index + 1d)] - cy;
                points.Add(cx + dx * cos - dy * sin);
                points.Add(cy + dx * sin + dy * cos);
            }
            return points.ToArray();
        }

        private double[] LobedPolygon(double cx, double cy, double rx, double ry, double lobes, double amplitude, double segments = 96d)
        {
            var count = Math.Max(24d, Round(segments));
            var petals = Math.Max(1d, Round(lobes));
            var swell = Math.Max(0d, amplitude);
            List<double> points = [];
            for (double index = 0d; index < count; index += 1d)
            {
                var angle = index / count * Math.Tau;
                var scale = (1d + Math.Cos(angle * petals) * swell) / (1d + swell);
                points.Add(cx + Math.Cos(angle) * rx * scale);
                points.Add(cy + Math.Sin(angle) * ry * scale);
            }
            return points.ToArray();
        }

        private double[] ScallopBandPolygon(double x0, double x1, double flatY, double baseY, double bumps, double segmentsPerBump = 10d)
        {
            var count = Math.Max(1d, Round(bumps));
            var steps = Math.Max(3d, Round(segmentsPerBump));
            var span = (x1 - x0) / count;
            var radius = Math.Abs(span) / 2d;
            var direction = baseY >= flatY ? 1d : -1d;
            List<double> points = [x0, flatY, x1, flatY];
            for (double bump = count - 1d; bump >= 0d; bump -= 1d)
            {
                var cx = x0 + span * (bump + .5);
                for (double step = 0d; step <= steps; step += 1d)
                {
                    var angle = step / steps * Math.PI;
                    points.Add(cx + Math.Cos(angle) * (span / 2d));
                    points.Add(baseY + direction * Math.Sin(angle) * radius);
                }
            }
            return points.ToArray();
        }

        private double[] HeartPolygon(double cx, double cy, double rx, double ry, double segments = 64d)
        {
            var count = Math.Max(16d, Round(segments));
            List<double> raw = [];
            var minX = double.PositiveInfinity;
            var maxX = double.NegativeInfinity;
            var minY = double.PositiveInfinity;
            var maxY = double.NegativeInfinity;
            for (double index = 0d; index < count; index += 1d)
            {
                var t = index / count * Math.Tau;
                var x = Math.Pow(Math.Sin(t), 3d) * 16d;
                var y = -(13d * Math.Cos(t) - 5d * Math.Cos(2d * t) - 2d * Math.Cos(3d * t) - Math.Cos(4d * t));
                raw.Add(x);
                raw.Add(y);
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
            var halfWidth = Math.Max(1e-6, (maxX - minX) / 2d);
            var halfHeight = Math.Max(1e-6, (maxY - minY) / 2d);
            var midX = (minX + maxX) / 2d;
            var midY = (minY + maxY) / 2d;
            List<double> points = [];
            for (double index = 0d; index < raw.Count; index += 2d)
            {
                points.Add(cx + (raw[(int)(index)] - midX) / halfWidth * rx);
                points.Add(cy + (raw[(int)(index + 1d)] - midY) / halfHeight * ry);
            }
            return points.ToArray();
        }

        private double[] AnnularSectorPolygon(double cx, double cy, double innerRadius, double outerRadius, double startAngle, double endAngle,
            double segments = 10d)
        {
            var steps = Math.Max(2d, Round(segments));
            List<double> points = [];
            for (double step = 0d; step <= steps; step += 1d)
            {
                var angle = startAngle + (endAngle - startAngle) * step / steps;
                points.Add(cx + Math.Cos(angle) * outerRadius);
                points.Add(cy + Math.Sin(angle) * outerRadius);
            }
            for (double step = steps; step >= 0d; step -= 1d)
            {
                var angle = startAngle + (endAngle - startAngle) * step / steps;
                points.Add(cx + Math.Cos(angle) * innerRadius);
                points.Add(cy + Math.Sin(angle) * innerRadius);
            }
            return points.ToArray();
        }

        private double[] StarPolygon(double cx, double cy, double outerRadius, double innerRadius, double points, double rotation = 0d)
        {
            var tips = Math.Max(3d, Round(points));
            List<double> polygon = [];
            for (double index = 0d; index < tips * 2d; index += 1d)
            {
                var radius = index % 2d == 0d ? outerRadius : innerRadius;
                var angle = rotation - Math.PI / 2d + index / (tips * 2d) * Math.Tau;
                polygon.Add(cx + Math.Cos(angle) * radius);
                polygon.Add(cy + Math.Sin(angle) * radius);
            }
            return polygon.ToArray();
        }

        private double[] ArcRibbonPolygon(double x0, double x1, double y, double thickness, double sag, double steps = 28d)
        {
            var count = Math.Max(4d, Round(steps));
            var half = thickness / 2d;
            List<double> top = [];
            List<double> bottom = [];
            for (double index = 0d; index <= count; index += 1d)
            {
                var progress = index / count;
                var x = x0 + (x1 - x0) * progress;
                var centre = y + Math.Sin(progress * Math.PI) * sag;
                top.Add(x);
                top.Add(centre - half);
                bottom.Add(x);
                bottom.Add(centre + half);
            }
            List<double> points = [.. top];
            for (double index = bottom.Count - 2d; index >= 0d; index -= 2d)
            {
                points.Add(bottom[(int)(index)]);
                points.Add(bottom[(int)(index + 1d)]);
            }
            return points.ToArray();
        }

        private Disc[] BuildDiscField(double seed, double salt, double width, double height, double count, double radius)
        {
            var total = Math.Max(0d, Round(count));
            if (total == 0d || width <= 0d || height <= 0d)
            {
                return [];
            }
            var columns = Math.Max(1d, Round(Math.Sqrt(total * (width / height))));
            var rows = Math.Max(1d, Math.Ceiling(total / columns));
            var cellWidth = width / columns;
            var cellHeight = height / rows;
            List<Disc> discs = [];
            for (double index = 0d; index < total; index += 1d)
            {
                var column = index % columns;
                var row = Math.Floor(index / columns);
                discs.Add(new Disc(X: cellWidth * (column + .15 + Hash01(seed, index, salt) * .7),
                    Y: cellHeight * (row + .15 + Hash01(seed, index, salt + 3d) * .7),
                    Radius: radius * (.55 + Hash01(seed, index, salt + 7d) * .75)));
            }
            return discs.ToArray();
        }
    }
}
