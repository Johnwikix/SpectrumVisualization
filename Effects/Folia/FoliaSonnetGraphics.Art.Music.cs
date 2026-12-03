using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawSoundWave(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bleed = ResolveBleed(width, height, radius);
        var steps = 72d;
        double envelope(double t) => Math.Sin(t * Math.PI) * (0.4 + 0.6 * Hash01(seed, Round(t * 12d), 401d));
        foreach (var mirror in new double[] { -1d, 1d })
        {
            target.MoveTo(-bleed.X, 0d);
            for (double i = 1d; i <= steps; i += 1d)
            {
                var t = i / steps;
                var x = -bleed.X + t * bleed.X * 2d;
                var y = mirror * Math.Sin(t * Math.Tau * 5d + seed * 0.13) * radius * 0.22 * envelope(t);
                target.LineTo(x, y);
            }
            target.Stroke(color: (int)(mirror < 0d ? primary : secondary), width: mirror < 0d ? 2d : 1d, alpha: 0.55);
        }
        target.MoveTo(-bleed.X, 0d).LineTo(bleed.X, 0d).Stroke(color: (int)(primary), width: 1d, alpha: 0.18);
    }

    private static void DrawVinylGrooves(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double groove = 0d; groove < 7d; groove += 1d)
        {
            var r = radius * (0.2 + groove * 0.08);
            var gapAt = Hash01(seed, groove, 409d) * Math.Tau;
            target.Arc(0d, 0d, r, gapAt, gapAt + Math.Tau * 0.86).Stroke(color: (int)(groove % 3d == 0d ? secondary : primary), width: groove % 3d == 0d ? 2d : 1d, alpha: 0.3 + groove * 0.05);
        }
        target.Circle(0d, 0d, radius * 0.12).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        target.Circle(0d, 0d, radius * 0.03).Fill(color: (int)(secondary), alpha: 0.8);
        var pivotX = radius * 0.62;
        var pivotY = -radius * 0.52;
        target.Circle(pivotX, pivotY, radius * 0.035).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        target.MoveTo(pivotX, pivotY).LineTo(radius * 0.18, -radius * 0.1).Stroke(color: (int)(primary), width: 3d, alpha: 0.5);
        target.Circle(radius * 0.18, -radius * 0.1, 3d).Fill(color: (int)(secondary), alpha: 0.8);
    }

    private static void DrawEqualizerBloom(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bars = 17d;
        for (double i = 0d; i < bars; i += 1d)
        {
            var t = i / (bars - 1d);
            var x = -radius * 0.66 + t * radius * 1.32;
            var arcY = radius * 0.5 - Math.Sin(t * Math.PI) * radius * 0.12;
            var h = radius * (0.08 + Math.Sin(t * Math.PI) * 0.3 * (0.5 + Hash01(seed, i, 419d) * 0.8));
            target.MoveTo(x, arcY).LineTo(x, arcY - h).Stroke(color: (int)(i % 4d == 0d ? secondary : primary), width: 3d, alpha: 0.5 + Math.Sin(t * Math.PI) * 0.25);
            target.Circle(x, arcY - h - 4d, 1.6).Fill(color: (int)(secondary), alpha: 0.55);
        }
    }

    private static void DrawNoteArc(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var headR = radius * 0.045;
        var points = new List<Point>();
        for (double i = 0d; i < 5d; i += 1d)
        {
            var t = i / 4d;
            var x = -radius * 0.55 + t * radius * 1.1;
            var y = radius * 0.22 - Math.Sin(t * Math.PI * 0.9) * radius * 0.34;
            points.Add(new Point(x, y));
            target.Circle(x, y, headR).Fill(color: (int)(i == 2d ? secondary : primary), alpha: 0.8);
            target.MoveTo(x + headR, y).LineTo(x + headR, y - radius * 0.16).Stroke(color: (int)(i == 2d ? secondary : primary), width: 2d, alpha: 0.65);
        }
        target.MoveTo(points[0].X + headR, points[0].Y - radius * 0.16);
        for (double i = 1d; i < (double)points.Count; i += 1d)
        {
            target.LineTo(points[(int)(i)].X + headR, points[(int)(i)].Y - radius * 0.16);
        }
        target.LineTo(points[4].X + radius * 0.12, points[4].Y - radius * 0.13);
        target.Stroke(color: (int)(primary), width: 3d, alpha: 0.5);
        target.MoveTo(points[0].X + headR, points[0].Y - radius * 0.16).Quadratic(points[0].X + radius * 0.1, points[0].Y - radius * 0.1, points[0].X + radius * 0.06, points[0].Y - radius * 0.02).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.5);
    }

    private static void DrawTuningFork(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var fx = (seed % 2d == 0d ? -1d : 1d) * radius * 0.08;
        var topY = -radius * 0.4;
        var prongW = radius * 0.05;
        var prongGap = radius * 0.1;
        var uY = radius * 0.02;
        target.MoveTo(fx - prongGap / 2d - prongW, topY).LineTo(fx - prongGap / 2d - prongW, uY).Stroke(color: (int)(primary), width: 2.5, alpha: 0.65);
        target.MoveTo(fx + prongGap / 2d + prongW, topY).LineTo(fx + prongGap / 2d + prongW, uY).Stroke(color: (int)(primary), width: 2.5, alpha: 0.65);
        target.Arc(fx, uY, prongGap / 2d + prongW, 0d, Math.PI).Stroke(color: (int)(primary), width: 2.5, alpha: 0.65);
        target.MoveTo(fx, uY + prongGap / 2d + prongW).LineTo(fx, radius * 0.42).Stroke(color: (int)(primary), width: 3d, alpha: 0.6);
        target.Circle(fx, radius * 0.46, radius * 0.035).Stroke(color: (int)(secondary), width: 2d, alpha: 0.6);
        for (double side = -1d; side <= 1d; side += 2d)
        {
            for (double ring = 0d; ring < 3d; ring += 1d)
            {
                var r = radius * (0.14 + ring * 0.1);
                var cx = fx + side * radius * 0.06;
                var cy = topY + radius * 0.1;
                target.Arc(cx, cy, r, side < 0d ? Math.PI * 0.6 : -Math.PI * 0.4, side < 0d ? Math.PI * 1.4 : Math.PI * 0.4).Stroke(color: (int)(ring == 1d ? secondary : primary), width: 1.5, alpha: 0.42 - ring * 0.1);
            }
        }
    }

    private static void DrawPianoRibbon(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bleed = ResolveBleed(width, height, radius);
        target.MoveTo(-bleed.X, radius * 0.18).Bezier(-radius * 0.3, -radius * 0.05, radius * 0.3, radius * 0.3, bleed.X, radius * 0.05).Stroke(color: (int)(primary), width: 1d, alpha: 0.25);
        var keys = 12d;
        for (double i = 0d; i < keys; i += 1d)
        {
            var t = i / (keys - 1d);
            var x = -radius * 0.6 + t * radius * 1.2;
            var baseY = radius * 0.18 + Math.Sin(t * Math.PI) * -radius * 0.1 + t * -radius * 0.06;
            var black = new double[] { 1d, 3d, 6d, 8d, 10d }.Contains(i % 12d);
            var len = radius * (black ? 0.14 : 0.24);
            target.MoveTo(x, baseY).LineTo(x, baseY - len).Stroke(color: (int)(black ? secondary : primary), width: black ? 4d : 3d, alpha: black ? 0.7 : 0.45);
        }
    }

    private static void DrawMetronome(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var cx = 0d;
        var baseY = radius * 0.4;
        var topY = -radius * 0.36;
        target.MoveTo(cx - radius * 0.2, baseY).LineTo(cx - radius * 0.06, topY).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        target.MoveTo(cx + radius * 0.2, baseY).LineTo(cx + radius * 0.06, topY).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        target.MoveTo(cx - radius * 0.06, topY).LineTo(cx + radius * 0.06, topY).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        var tilt = (Hash01(seed, 0d, 431d) - 0.5) * 0.9;
        var pivotY = radius * 0.16;
        var tipX = cx + Math.Sin(tilt) * radius * 0.5;
        var tipY = pivotY - Math.Cos(tilt) * radius * 0.5;
        target.Circle(cx, pivotY, radius * 0.03).Fill(color: (int)(secondary), alpha: 0.85);
        target.MoveTo(cx, pivotY).LineTo(tipX, tipY).Stroke(color: (int)(secondary), width: 2d, alpha: 0.7);
        target.Rect(tipX - 4d, tipY - 4d, 8d, 8d).Fill(color: (int)(secondary), alpha: 0.7);
        for (double i = 0d; i < 3d; i += 1d)
        {
            var r = radius * (0.24 + i * 0.12);
            target.Arc(cx, pivotY, r, -Math.PI / 2d - 0.5 - i * 0.1, -Math.PI / 2d + 0.5 + i * 0.1).Stroke(color: (int)(primary), width: 1d, alpha: 0.3 - i * 0.06);
        }
    }

    private static void DrawStaffWave(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bleed = ResolveBleed(width, height, radius);
        for (double line = 0d; line < 5d; line += 1d)
        {
            var y0 = -radius * 0.16 + line * radius * 0.08;
            var lift = (line % 2d == 0d ? 1d : -1d) * radius * 0.05;
            target.MoveTo(-bleed.X, y0).Bezier(-radius * 0.3, y0 + lift, radius * 0.3, y0 - lift, bleed.X, y0).Stroke(color: (int)(primary), width: 1d, alpha: 0.3 + (line == 2d ? 0.15 : 0d));
        }
        for (double i = 0d; i < 4d; i += 1d)
        {
            var x = -radius * 0.45 + i * radius * 0.3 + (Hash01(seed, i, 439d) - 0.5) * radius * 0.08;
            var y = -radius * 0.16 + Math.Floor(Hash01(seed, i, 443d) * 5d) * radius * 0.08;
            target.Circle(x, y, radius * 0.032).Fill(color: (int)(i % 2d == 0d ? secondary : primary), alpha: 0.85);
            target.MoveTo(x + radius * 0.032, y).LineTo(x + radius * 0.032, y - radius * 0.14).Stroke(color: (int)(i % 2d == 0d ? secondary : primary), width: 1.5, alpha: 0.6);
        }
    }
}
