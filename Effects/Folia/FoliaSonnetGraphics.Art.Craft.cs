using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawOrigamiCrane(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        var s = radius * 0.34;
        target.MoveTo(0d, -s * 0.3).LineTo(direction * s * 0.5, 0d).LineTo(0d, s * 0.35).LineTo(-direction * s * 0.5, 0d).LineTo(0d, -s * 0.3).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        target.MoveTo(0d, -s * 0.3).LineTo(-direction * s * 0.15, -s * 0.95).LineTo(direction * s * 0.28, -s * 0.1).Stroke(color: (int)(primary), width: 1.5, alpha: 0.5);
        target.MoveTo(0d, -s * 0.3).LineTo(-direction * s * 0.15, -s * 0.95).LineTo(-direction * s * 0.42, s * 0.02).Fill(color: (int)(primary), alpha: 0.07);
        target.MoveTo(direction * s * 0.5, 0d).LineTo(direction * s * 0.78, -s * 0.62).LineTo(direction * s * 0.98, -s * 0.5).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.6);
        target.MoveTo(-direction * s * 0.5, 0d).LineTo(-direction * s * 0.85, -s * 0.5).Stroke(color: (int)(primary), width: 1.5, alpha: 0.5);
        target.MoveTo(0d, -s * 0.3).LineTo(0d, s * 0.35).Stroke(color: (int)(secondary), width: 1d, alpha: 0.3);
        target.MoveTo(-direction * s * 0.5, 0d).LineTo(direction * s * 0.5, 0d).Stroke(color: (int)(secondary), width: 1d, alpha: 0.3);
    }

    private static void DrawPaperPlaneTrail(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        var px = radius * 0.4 * direction;
        var py = -radius * 0.28;
        var s = radius * 0.16;
        target.MoveTo(px + direction * s, py).LineTo(px - direction * s * 0.8, py - s * 0.55).LineTo(px - direction * s * 0.35, py).LineTo(px + direction * s, py).Stroke(color: (int)(primary), width: 2d, alpha: 0.65);
        target.MoveTo(px + direction * s, py).LineTo(px - direction * s * 0.35, py).LineTo(px - direction * s * 0.8, py + s * 0.4).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.5);
        for (double seg = 0d; seg < 3d; seg += 1d)
        {
            var start = Math.PI * (0.1 + seg * 0.55);
            target.Arc(px - direction * radius * 0.35, py + radius * 0.3, radius * (0.34 + seg * 0.06), start, start + Math.PI * 0.4).Stroke(color: (int)(seg == 1d ? secondary : primary), width: 1.5, alpha: 0.45 - seg * 0.08);
        }
    }

    private static void DrawWeaveBand(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bandY = new double[] { -radius * 0.12, radius * 0.12 };
        var strips = 7d;
        var items1 = bandY;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double row = itemIndex1;
            var y = items1[itemIndex1];
            for (double i = 0d; i < strips; i += 1d)
            {
                var x0 = -radius * 0.63 + i * radius * 0.18;
                if ((i + row) % 2d == 0d)
                {
                    target.MoveTo(x0 + radius * 0.02, y).LineTo(x0 + radius * 0.16, y).Stroke(color: (int)(row == 0d ? primary : secondary), width: 5d, alpha: 0.4);
                }
                else
                {
                    target.MoveTo(x0 - radius * 0.05, y).LineTo(x0 + radius * 0.02, y).Stroke(color: (int)(row == 0d ? primary : secondary), width: 5d, alpha: 0.4);
                    target.MoveTo(x0 + radius * 0.16, y).LineTo(x0 + radius * 0.23, y).Stroke(color: (int)(row == 0d ? primary : secondary), width: 5d, alpha: 0.4);
                }
            }
        }
        for (double i = 0d; i < strips; i += 1d)
        {
            var x = -radius * 0.54 + i * radius * 0.18;
            var overRow = i % 2d;
            var y = bandY[(int)(overRow)];
            target.MoveTo(x, y - radius * 0.05).LineTo(x, y + radius * 0.05).Stroke(color: (int)(primary), width: 6d, alpha: 0.6);
            target.MoveTo(x, bandY[(int)(1d - overRow)] - radius * 0.03).LineTo(x, bandY[(int)(1d - overRow)] + radius * 0.03).Stroke(color: (int)(secondary), width: 2d, alpha: 0.3);
        }
    }

    private static void DrawKnotLoop(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var s = radius * 0.34;
        target.MoveTo(0d, 0d);
        target.Bezier(-s * 0.9, -s * 0.9, -s * 1.5, -s * 0.2, -s * 0.8, s * 0.28);
        target.Stroke(color: (int)(primary), width: 3d, alpha: 0.6);
        target.MoveTo(-s * 0.62, s * 0.34);
        target.Bezier(-s * 0.3, s * 0.44, -s * 0.12, s * 0.2, 0d, 0d);
        target.Stroke(color: (int)(primary), width: 3d, alpha: 0.6);
        target.MoveTo(s * 0.12, -s * 0.08);
        target.Bezier(s * 0.6, -s * 0.6, s * 1.4, -s * 0.3, s * 0.9, s * 0.2);
        target.Stroke(color: (int)(secondary), width: 3d, alpha: 0.6);
        target.MoveTo(s * 0.72, s * 0.26);
        target.Bezier(s * 0.4, s * 0.4, s * 0.05, s * 0.14, -s * 0.06, s * 0.04);
        target.Stroke(color: (int)(secondary), width: 3d, alpha: 0.6);
        target.MoveTo(0d, 0d).Bezier(-s * 0.2, s * 0.5, -s * 0.4, s * 0.8, -s * 0.3, s * 1.1).Stroke(color: (int)(primary), width: 2d, alpha: 0.4);
        target.MoveTo(s * 0.06, -s * 0.02).Bezier(s * 0.3, -s * 0.5, s * 0.5, -s * 0.8, s * 0.42, -s * 1.05).Stroke(color: (int)(secondary), width: 2d, alpha: 0.4);
    }

    private static void DrawStitchSampler(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var primary = context.Primary;
        var secondary = context.Secondary;
        void stitch(double x, double y, double size, double color, double alpha)
        {
            target.MoveTo(x - size, y - size).LineTo(x + size, y + size).Stroke(color: (int)(color), width: 1.5, alpha: alpha);
            target.MoveTo(x + size, y - size).LineTo(x - size, y + size).Stroke(color: (int)(color), width: 1.5, alpha: alpha);
        }
        for (double row = 0d; row < 4d; row += 1d)
        {
            var y = -radius * 0.36 + row * radius * 0.24;
            var count = 7d - Math.Abs(row - 1.5);
            for (double i = 0d; i < count; i += 1d)
            {
                var x = (i - (count - 1d) / 2d) * radius * 0.16 + row % 2d * radius * 0.08;
                var edgeFade = 1d - Math.Abs(i - (count - 1d) / 2d) / (count / 2d + 0.5);
                stitch(x, y, 4d + row % 2d, (i + row) % 3d == 0d ? secondary : primary, 0.25 + edgeFade * 0.4);
            }
        }
    }

    private static void DrawFoldedFan(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var pivotY = radius * 0.42;
        var ribs = 11d;
        var spread = Math.PI * 0.9;
        for (double i = 0d; i < ribs; i += 1d)
        {
            var angle = -Math.PI / 2d - spread / 2d + i / (ribs - 1d) * spread;
            var len = radius * (0.5 + Math.Sin(i / (ribs - 1d) * Math.PI) * 0.12);
            target.MoveTo(0d, pivotY).LineTo(Math.Cos(angle) * len, pivotY + Math.Sin(angle) * len).Stroke(color: (int)(i % 2d == 0d ? primary : secondary), width: i == 5d ? 2.5 : 1.5, alpha: 0.5);
        }
        target.Arc(0d, pivotY, radius * 0.5, -Math.PI / 2d - spread / 2d, -Math.PI / 2d + spread / 2d).Stroke(color: (int)(primary), width: 2d, alpha: 0.45);
        target.Arc(0d, pivotY, radius * 0.58, -Math.PI / 2d - spread / 2d + 0.06, -Math.PI / 2d + spread / 2d - 0.06).Stroke(color: (int)(secondary), width: 1d, alpha: 0.3);
        target.Circle(0d, pivotY, radius * 0.03).Fill(color: (int)(secondary), alpha: 0.8);
    }

    private static void DrawRibbonCurl(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var cx = radius * 0.15 * (seed % 2d == 0d ? 1d : -1d);
        var start = Hash01(seed, 0d, 449d) * Math.Tau;
        foreach (var echo in new double[] { 0d, 1d })
        {
            var offset = echo * radius * 0.035;
            target.MoveTo(cx + Math.Cos(start) * radius * 0.06, -radius * 0.1 + Math.Sin(start) * radius * 0.06 + offset);
            var steps = 64d;
            for (double i = 1d; i <= steps; i += 1d)
            {
                var t = i / steps;
                var angle = start + t * Math.Tau * 2.4;
                var r = radius * (0.06 + t * 0.42);
                target.LineTo(cx + Math.Cos(angle) * r, -radius * 0.1 + Math.Sin(angle) * r * 0.8 + offset);
            }
            target.Stroke(color: (int)(echo == 0d ? primary : secondary), width: echo == 0d ? 3d : 1d, alpha: echo == 0d ? 0.55 : 0.3);
        }
        var endAngle = start + Math.Tau * 2.4;
        var ex = cx + Math.Cos(endAngle) * radius * 0.48;
        var ey = -radius * 0.1 + Math.Sin(endAngle) * radius * 0.38;
        target.MoveTo(ex, ey).Quadratic(ex + radius * 0.1, ey - radius * 0.12, ex + radius * 0.16, ey - radius * 0.04).Stroke(color: (int)(primary), width: 2d, alpha: 0.5);
    }

    private static void DrawPatchworkTrio(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var configs = new Fold[] { new Fold(-radius * 0.22, -radius * 0.05, radius * 0.3, true), new Fold(radius * 0.18, -radius * 0.12, radius * 0.24, false), new Fold(radius * 0.05, radius * 0.2, radius * 0.2, true) };
        var items1 = configs;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double index = itemIndex1;
            var x = items1[itemIndex1].X;
            var y = items1[itemIndex1].Y;
            var s = items1[itemIndex1].S;
            var up = items1[itemIndex1].Up;
            var topY = up ? y - s * 0.6 : y;
            var baseY = up ? y + s * 0.4 : y + s;
            target.MoveTo(x, topY).LineTo(x + s * 0.55, baseY).LineTo(x - s * 0.55, baseY).LineTo(x, topY).Stroke(color: (int)(index == 1d ? secondary : primary), width: 2d, alpha: 0.55);
            for (double stripe = 1d; stripe <= 3d; stripe += 1d)
            {
                var t = stripe / 4d;
                var sy = topY + (baseY - topY) * t;
                var half = s * 0.55 * (up ? t : 1d - t);
                target.MoveTo(x - half, sy).LineTo(x + half, sy).Stroke(color: (int)(index == 1d ? primary : secondary), width: 1d, alpha: 0.35);
            }
        }
    }

    private static void DrawDreamcatcher(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var ringR = radius * 0.32;
        var cy = -radius * 0.12;
        target.Circle(0d, cy, ringR).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        var hubX = radius * 0.05;
        var hubY = cy - radius * 0.03;
        for (double i = 0d; i < 8d; i += 1d)
        {
            var angle = i / 8d * Math.Tau + 0.2;
            var rimX = Math.Cos(angle) * ringR * 0.92;
            var rimY = cy + Math.Sin(angle) * ringR * 0.92;
            target.MoveTo(rimX, rimY).LineTo(hubX, hubY).Stroke(color: (int)(i % 2d == 0d ? primary : secondary), width: 1d, alpha: 0.4);
        }
        target.Circle(hubX, hubY, radius * 0.035).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.6);
        for (double i = -1d; i <= 1d; i += 1d)
        {
            var sx = i * ringR * 0.55;
            var topY = cy + Math.Sqrt(Math.Max(0d, ringR * ringR - sx * sx));
            var len = radius * (0.22 + (1d - Math.Abs(i)) * 0.12 + Hash01(seed, i + 1d, 457d) * 0.06);
            target.MoveTo(sx, topY).LineTo(sx, topY + len).Stroke(color: (int)(primary), width: 1d, alpha: 0.45);
            var featherY = topY + len;
            target.MoveTo(sx, featherY).LineTo(sx, featherY + radius * 0.12).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.55);
            for (double barb = 1d; barb <= 3d; barb += 1d)
            {
                var by = featherY + barb * radius * 0.03;
                var bl = radius * 0.04 * (1d - barb * 0.18);
                target.MoveTo(sx, by).LineTo(sx - bl, by + radius * 0.02).Stroke(color: (int)(secondary), width: 1d, alpha: 0.4);
                target.MoveTo(sx, by).LineTo(sx + bl, by + radius * 0.02).Stroke(color: (int)(secondary), width: 1d, alpha: 0.4);
            }
        }
    }

    private static void DrawTasselDrop(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var barY = -radius * 0.4;
        target.MoveTo(-radius * 0.3, barY).LineTo(radius * 0.3, barY).Stroke(color: (int)(primary), width: 2d, alpha: 0.4);
        var threads = 7d;
        for (double i = 0d; i < threads; i += 1d)
        {
            var x = -radius * 0.27 + i * radius * 0.09;
            var len = radius * (0.3 + Hash01(seed, i, 461d) * 0.35);
            var sway = (Hash01(seed, i, 463d) - 0.5) * radius * 0.08;
            target.MoveTo(x, barY).Quadratic(x + sway, barY + len * 0.6, x + sway * 0.6, barY + len).Stroke(color: (int)(i % 2d == 0d ? primary : secondary), width: 1.5, alpha: 0.45);
            target.Circle(x + sway * 0.6, barY + len + 3d, 2.5).Fill(color: (int)(i % 3d == 0d ? secondary : primary), alpha: 0.6);
        }
    }
}
