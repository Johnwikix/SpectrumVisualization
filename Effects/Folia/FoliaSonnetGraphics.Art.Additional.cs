using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawContourAtlas(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var steps = 48d;
        for (double ring = 0d; ring < 8d; ring += 1d)
        {
            var baseRadius = radius * (0.16 + ring * 0.075);
            for (double step = 0d; step <= steps; step += 1d)
            {
                var angle = step / steps * Math.PI * 2d;
                var ripple = Math.Sin(angle * 3d + seed * 0.07 + ring) * radius * 0.018 + Math.Cos(angle * 5d - seed * 0.03 + ring * 0.7) * radius * 0.012;
                var x = Math.Cos(angle) * (baseRadius + ripple) + Math.Sin(ring * 1.7) * radius * 0.055;
                var y = Math.Sin(angle) * (baseRadius + ripple) * 0.72 + Math.Cos(ring * 1.3) * radius * 0.035;
                if (step == 0d)
                {
                    target.MoveTo(x, y);
                }
                else
                {
                    target.LineTo(x, y);
                }
            }
            target.Stroke(color: (int)(ring % 3d == 0d ? secondary : primary), width: ring % 3d == 0d ? 2d : 1d, alpha: 0.2 + ring * 0.045);
        }
        target.MoveTo(-radius * 0.78, radius * 0.52).LineTo(-radius * 0.58, radius * 0.52).LineTo(-radius * 0.58, radius * 0.46).LineTo(-radius * 0.38, radius * 0.46).Stroke(color: (int)(primary), width: 3d, alpha: 0.64);
    }

    private static void DrawRadialWave(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bars = 64d;
        for (double index = 0d; index < bars; index += 1d)
        {
            var angle = index / bars * Math.PI * 2d;
            var signal = 0.5 + 0.5 * Math.Sin(index * 1.83 + seed * 0.11);
            var inner = radius * (0.29 + signal * 0.035);
            var outer = radius * (0.43 + signal * 0.21);
            target.MoveTo(Math.Cos(angle) * inner, Math.Sin(angle) * inner).LineTo(Math.Cos(angle) * outer, Math.Sin(angle) * outer).Stroke(color: (int)(index % 8d == 0d ? secondary : primary), width: index % 8d == 0d ? 3d : 1d, alpha: index % 2d == 0d ? 0.58 : 0.32);
        }
        target.Circle(0d, 0d, radius * 0.24).Stroke(color: (int)(primary), width: 5d, alpha: 0.7);
        target.Circle(0d, 0d, radius * 0.68).Stroke(color: (int)(secondary), width: 1d, alpha: 0.18);
        target.Circle(0d, 0d, radius * 0.72).Stroke(color: (int)(primary), width: 2d, alpha: 0.12);
    }

    private static void DrawTransitBlueprint(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        var bleed = ResolveBleed(width, height, radius);
        var routes = new double[][][] { new double[][] { new double[] { -0.72, -0.38 }, new double[] { -0.38, -0.38 }, new double[] { -0.38, 0.08 }, new double[] { 0.08, 0.08 }, new double[] { 0.08, 0.52 }, new double[] { 0.68, 0.52 } }, new double[][] { new double[] { -0.62, 0.58 }, new double[] { -0.62, 0.24 }, new double[] { -0.14, 0.24 }, new double[] { -0.14, -0.52 }, new double[] { 0.5, -0.52 }, new double[] { 0.5, -0.2 }, new double[] { 0.74, -0.2 } }, new double[][] { new double[] { -0.78, -0.06 }, new double[] { -0.5, -0.06 }, new double[] { -0.5, -0.62 }, new double[] { 0.24, -0.62 }, new double[] { 0.24, 0.3 }, new double[] { 0.72, 0.3 } } };
        var items1 = routes;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double routeIndex = itemIndex1;
            var route = items1[itemIndex1];
            var first = route[0];
            var last = route[(int)((double)route.Length - 1d)];
            target.MoveTo(-bleed.X * direction, first[1] * radius);
            var items2 = route;
            for (int itemIndex2 = 0; itemIndex2 < items2.Length; itemIndex2++)
            {
                var x = items2[itemIndex2][0];
                var y = items2[itemIndex2][1];
                var px = x * radius * direction;
                var py = y * radius;
                target.LineTo(px, py);
            }
            target.LineTo(bleed.X * direction, last[1] * radius);
            target.Stroke(color: (int)(routeIndex == 1d ? secondary : primary), width: routeIndex == 0d ? 5d : 2d, alpha: 0.34 + routeIndex * 0.12);
            var items3 = route;
            for (int itemIndex3 = 0; itemIndex3 < items3.Length; itemIndex3++)
            {
                double pointIndex = itemIndex3;
                var x = items3[itemIndex3][0];
                var y = items3[itemIndex3][1];
                if ((pointIndex == 0d || pointIndex == (double)route.Length - 1d) || (pointIndex + routeIndex) % 2d == 0d)
                {
                    var px = x * radius * direction;
                    var py = y * radius;
                    target.Circle(px, py, pointIndex == 0d ? 10d : 6d).Fill(color: (int)(pointIndex % 2d == 0d ? primary : secondary), alpha: 0.72);
                    target.Circle(px, py, pointIndex == 0d ? 16d : 11d).Stroke(color: (int)(primary), width: 1d, alpha: 0.36);
                }
            }
        }
    }

    private static void DrawChronograph(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var rings = new double[] { 0.2, 0.38, 0.62 };
        var items1 = rings;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double index = itemIndex1;
            var scale = items1[itemIndex1];
            target.Circle(0d, 0d, radius * scale).Stroke(color: (int)(index == 1d ? secondary : primary), width: index == 2d ? 4d : 2d, alpha: 0.3 + index * 0.13);
        }
        for (double tick = 0d; tick < 48d; tick += 1d)
        {
            var angle = tick / 48d * Math.PI * 2d;
            var outer = radius * 0.72;
            var inner = outer - radius * (tick % 4d == 0d ? 0.11 : 0.045);
            target.MoveTo(Math.Cos(angle) * inner, Math.Sin(angle) * inner).LineTo(Math.Cos(angle) * outer, Math.Sin(angle) * outer).Stroke(color: (int)(tick % 4d == 0d ? secondary : primary), width: tick % 4d == 0d ? 3d : 1d, alpha: 0.5);
        }
        var handAngle = seed % 60d / 60d * Math.PI * 2d - Math.PI / 2d;
        var secondAngle = seed * 7d % 60d / 60d * Math.PI * 2d - Math.PI / 2d;
        target.MoveTo(-Math.Cos(handAngle) * radius * 0.12, -Math.Sin(handAngle) * radius * 0.12).LineTo(Math.Cos(handAngle) * radius * 0.55, Math.Sin(handAngle) * radius * 0.55).Stroke(color: (int)(primary), width: 6d, alpha: 0.74);
        target.MoveTo(0d, 0d).LineTo(Math.Cos(secondAngle) * radius * 0.65, Math.Sin(secondAngle) * radius * 0.65).Stroke(color: (int)(secondary), width: 2d, alpha: 0.72);
        target.Circle(0d, 0d, radius * 0.055).Fill(color: (int)(primary), alpha: 0.85);
    }

    private static void DrawFoldedRibbons(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        var bleed = ResolveBleed(width, height, radius);
        for (double band = 0d; band < 5d; band += 1d)
        {
            var y = (-0.5 + band * 0.25) * radius;
            var offset = (band % 2d == 0d ? 1d : -1d) * direction;
            target.MoveTo(-bleed.X, y).Bezier(-radius * 0.38, y - radius * 0.28 * offset, radius * 0.18, y + radius * 0.28 * offset, bleed.X, y).Stroke(color: (int)(band % 2d == 0d ? primary : secondary), width: band == 2d ? 12d : 5d, alpha: 0.24 + band * 0.08);
            target.MoveTo(-bleed.X, y + radius * 0.055).Bezier(-radius * 0.38, y - radius * 0.28 * offset + radius * 0.055, radius * 0.18, y + radius * 0.28 * offset + radius * 0.055, bleed.X, y + radius * 0.055).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        }
        target.MoveTo(-radius * 0.34, -bleed.Y).LineTo(-radius * 0.34, -radius * 0.18).Stroke(color: (int)(primary), width: 2d, alpha: 0.18);
        target.MoveTo(radius * 0.34, radius * 0.18).LineTo(radius * 0.34, bleed.Y).Stroke(color: (int)(primary), width: 2d, alpha: 0.18);
    }

    private static void DrawHalftonePoster(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var spacing = radius * 0.17;
        var bleed = ResolveBleed(width, height, radius);
        var columns = Math.Ceiling(bleed.X * 2d / spacing) + 2d;
        var rows = Math.Ceiling(bleed.Y * 2d / spacing) + 2d;
        for (double row = 0d; row < rows; row += 1d)
        {
            for (double column = 0d; column < columns; column += 1d)
            {
                var x = (column - (columns - 1d) / 2d) * spacing;
                var y = (row - (rows - 1d) / 2d) * spacing;
                var distance = Distance(x, y) / radius;
                var pulse = 0.5 + 0.5 * Math.Sin(column * 0.9 + row * 1.4 + seed * 0.08);
                var dotRadius = radius * (0.009 + Math.Max(0d, 0.72 - distance) * 0.034 + pulse * 0.012);
                target.Circle(x, y, dotRadius).Fill(color: (int)((row + column) % 5d == 0d ? secondary : primary), alpha: 0.24 + pulse * 0.5);
            }
        }
        target.MoveTo(-bleed.X, -bleed.Y * 0.72).LineTo(bleed.X, -bleed.Y * 0.72).Stroke(color: (int)(secondary), width: 2d, alpha: 0.28);
        target.MoveTo(-bleed.X * 0.58, -bleed.Y).LineTo(-bleed.X * 0.58, bleed.Y).Stroke(color: (int)(primary), width: 1d, alpha: 0.2);
    }
}
