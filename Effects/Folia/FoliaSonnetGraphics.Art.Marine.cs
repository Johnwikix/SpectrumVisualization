using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawWaveScrolls(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bleed = ResolveBleed(width, height, radius);
        for (double row = 0d; row < 4d; row += 1d)
        {
            var y = -radius * 0.3 + row * radius * 0.22;
            var crestR = radius * 0.1;
            var step = crestR * 2.1;
            var count = Math.Ceiling(bleed.X * 2d / step);
            for (double i = 0d; i < count; i += 1d)
            {
                var x = -bleed.X + i * step + row % 2d * crestR;
                target.Arc(x, y, crestR, Math.PI, Math.Tau).Stroke(color: (int)((i + row) % 3d == 0d ? secondary : primary), width: row == 1d ? 2d : 1d, alpha: 0.42 - row * 0.06);
            }
        }
        for (double i = 0d; i < 6d; i += 1d)
        {
            target.Circle((Hash01(seed, i, 263d) - 0.5) * bleed.X * 1.4, -radius * 0.55 + Hash01(seed, i, 269d) * radius * 0.25, 1.6).Fill(color: (int)(secondary), alpha: 0.4);
        }
    }

    private static void DrawNautilus(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var turns = 2.6;
        var steps = 90d;
        var startAngle = Hash01(seed, 0d, 271d) * Math.Tau;
        target.MoveTo(Math.Cos(startAngle) * radius * 0.04, Math.Sin(startAngle) * radius * 0.04);
        for (double i = 1d; i <= steps; i += 1d)
        {
            var t = i / steps;
            var angle = startAngle + t * turns * Math.Tau;
            var r = radius * (0.04 + t * 0.5);
            target.LineTo(Math.Cos(angle) * r, Math.Sin(angle) * r * 0.94);
        }
        target.Stroke(color: (int)(primary), width: 2.5, alpha: 0.65);
        for (double i = 1d; i <= 8d; i += 1d)
        {
            var t = i / 9d;
            var angle = startAngle + t * turns * Math.Tau;
            var r = radius * (0.04 + t * 0.5);
            target.MoveTo(Math.Cos(angle) * r * 0.55, Math.Sin(angle) * r * 0.52).LineTo(Math.Cos(angle) * r, Math.Sin(angle) * r * 0.94).Stroke(color: (int)(secondary), width: 1d, alpha: 0.35);
        }
        target.Circle(0d, 0d, radius * 0.05).Stroke(color: (int)(primary), width: 1.5, alpha: 0.5);
    }

    private static void DrawCoralBranch(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var baseX = (seed % 2d == 0d ? -1d : 1d) * radius * 0.12;
        void fork(double x, double y, double angle, double len, double width_, double depth, double limb)
        {
            var ex = x + Math.Cos(angle) * len;
            var ey = y + Math.Sin(angle) * len;
            target.MoveTo(x, y).Quadratic(x + Math.Cos(angle + 0.3) * len * 0.5, y + Math.Sin(angle + 0.3) * len * 0.5, ex, ey).Stroke(color: (int)(depth == 0d ? secondary : primary), width: width_, alpha: 0.6 - depth * 0.12);
            target.Circle(ex, ey, width_ * 0.9).Fill(color: (int)(secondary), alpha: 0.5);
            if (depth < 2d)
            {
                var spread = 0.55 + Hash01(seed, limb, 277d) * 0.3;
                fork(ex, ey, angle - spread, len * 0.62, Math.Max(1d, width_ - 1d), depth + 1d, limb * 2d + 1d);
                fork(ex, ey, angle + spread * 0.8, len * 0.68, Math.Max(1d, width_ - 1d), depth + 1d, limb * 2d + 2d);
            }
        }
        fork(baseX, radius * 0.62, -Math.PI / 2d, radius * 0.34, 3d, 0d, 0d);
        for (double i = 0d; i < 5d; i += 1d)
        {
            target.Circle(baseX + (Hash01(seed, i, 281d) - 0.5) * radius * 0.9, radius * (0.3 + Hash01(seed, i, 283d) * 0.3), 1.8).Fill(color: (int)(primary), alpha: 0.35);
        }
    }

    private static void DrawLighthouseBeam(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        var bx = -radius * 0.3 * direction;
        var baseY = radius * 0.42;
        target.MoveTo(bx - radius * 0.09, baseY).LineTo(bx - radius * 0.05, baseY - radius * 0.42).LineTo(bx + radius * 0.05, baseY - radius * 0.42).LineTo(bx + radius * 0.09, baseY).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        target.Rect(bx - radius * 0.07, baseY - radius * 0.52, radius * 0.14, radius * 0.1).Stroke(color: (int)(primary), width: 1.5, alpha: 0.55);
        target.Circle(bx, baseY - radius * 0.47, radius * 0.025).Fill(color: (int)(secondary), alpha: 0.9);
        for (double beam = 0d; beam < 2d; beam += 1d)
        {
            var spread = radius * (0.1 + beam * 0.12);
            target.MoveTo(bx, baseY - radius * 0.47).LineTo(bx + direction * radius * 0.85, baseY - radius * 0.47 - spread).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.4 - beam * 0.1);
            target.MoveTo(bx, baseY - radius * 0.47).LineTo(bx + direction * radius * 0.85, baseY - radius * 0.47 + spread).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.4 - beam * 0.1);
        }
        for (double i = 0d; i < 5d; i += 1d)
        {
            var x = -radius * 0.6 + i * radius * 0.3;
            target.Arc(x, radius * 0.56, radius * 0.1, Math.PI, Math.Tau).Stroke(color: (int)(primary), width: 1d, alpha: 0.35);
        }
    }

    private static void DrawCompassRose(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var roseR = radius * 0.42;
        for (double i = 0d; i < 8d; i += 1d)
        {
            var angle = i / 8d * Math.Tau - Math.PI / 2d;
            var longNeedle = i % 2d == 0d;
            var len = longNeedle ? roseR : roseR * 0.55;
            var halfWidth = longNeedle ? 0.09 : 0.06;
            var tx = Math.Cos(angle) * len;
            var ty = Math.Sin(angle) * len;
            var lx = Math.Cos(angle + halfWidth) * roseR * 0.16;
            var ly = Math.Sin(angle + halfWidth) * roseR * 0.16;
            var rx = Math.Cos(angle - halfWidth) * roseR * 0.16;
            var ry = Math.Sin(angle - halfWidth) * roseR * 0.16;
            target.MoveTo(lx, ly).LineTo(tx, ty).LineTo(rx, ry).Stroke(color: (int)(longNeedle ? primary : secondary), width: longNeedle ? 2d : 1d, alpha: longNeedle ? 0.65 : 0.45);
            if (longNeedle && i % 4d == 0d)
            {
                target.MoveTo(lx, ly).LineTo(tx, ty).LineTo(rx, ry).Fill(color: (int)(primary), alpha: 0.1);
            }
        }
        target.Circle(0d, 0d, roseR * 0.14).Stroke(color: (int)(primary), width: 1.5, alpha: 0.6);
        target.Circle(0d, 0d, roseR * 0.05).Fill(color: (int)(secondary), alpha: 0.8);
        var arcStart = Hash01(seed, 0d, 293d) * Math.Tau;
        for (double i = 0d; i <= 24d; i += 1d)
        {
            var angle = arcStart + i / 24d * Math.PI * 1.2;
            var inner = roseR * 1.12;
            var outer = inner + (i % 6d == 0d ? 10d : 5d);
            target.MoveTo(Math.Cos(angle) * inner, Math.Sin(angle) * inner).LineTo(Math.Cos(angle) * outer, Math.Sin(angle) * outer).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        }
    }

    private static void DrawSailRegatta(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double boat = 0d; boat < 3d; boat += 1d)
        {
            var scale = 1d - boat * 0.24;
            var bx = (boat - 1d) * radius * 0.44 + (Hash01(seed, boat, 307d) - 0.5) * radius * 0.08;
            var by = radius * (0.28 - boat * 0.12);
            var mastH = radius * 0.34 * scale;
            target.MoveTo(bx, by).LineTo(bx, by - mastH).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
            target.MoveTo(bx, by - mastH).Quadratic(bx + radius * 0.2 * scale, by - mastH * 0.55, bx, by - mastH * 0.08).Stroke(color: (int)(boat == 1d ? secondary : primary), width: 1.5, alpha: 0.55);
            target.MoveTo(bx, by - mastH * 0.92).LineTo(bx - radius * 0.13 * scale, by - mastH * 0.1).LineTo(bx, by - mastH * 0.1).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
            target.MoveTo(bx - radius * 0.15 * scale, by).Quadratic(bx, by + radius * 0.07 * scale, bx + radius * 0.15 * scale, by).Stroke(color: (int)(primary), width: 2d, alpha: 0.55);
        }
        for (double i = 0d; i < 7d; i += 1d)
        {
            var x = -radius * 0.66 + i * radius * 0.22;
            var y = radius * (0.42 + i % 2d * 0.05);
            target.MoveTo(x, y).LineTo(x + radius * 0.1, y).Stroke(color: (int)(secondary), width: 1d, alpha: 0.35);
        }
    }

    private static void DrawBubbleRise(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double column = 0d; column < 3d; column += 1d)
        {
            var x = (column - 1d) * radius * 0.34 + (Hash01(seed, column, 311d) - 0.5) * radius * 0.12;
            var count = 5d + column;
            for (double i = 0d; i < count; i += 1d)
            {
                var t = i / count;
                var y = radius * 0.55 - t * radius * 1.05;
                var wobble = (Hash01(seed, column * 10d + i, 313d) - 0.5) * radius * 0.08;
                var r = radius * (0.02 + t * 0.055);
                target.Circle(x + wobble, y, r).Stroke(color: (int)(i % 3d == 0d ? secondary : primary), width: 1d, alpha: 0.35 + t * 0.35);
                if (r > radius * 0.05)
                {
                    target.Arc(x + wobble, y, r * 0.55, Math.PI * 1.1, Math.PI * 1.6).Stroke(color: (int)(secondary), width: 1d, alpha: 0.5);
                }
            }
        }
    }

    private static void DrawTidePools(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double pool = 0d; pool < 4d; pool += 1d)
        {
            var px = (Hash01(seed, pool, 317d) - 0.5) * radius * 0.7;
            var py = (Hash01(seed, pool, 331d) - 0.2) * radius * 0.5;
            var pr = radius * (0.16 + Hash01(seed, pool, 337d) * 0.12);
            target.MoveTo(px + pr, py);
            target.Bezier(px + pr, py - pr * 0.7, px + pr * 0.4, py - pr, px, py - pr * 0.9);
            target.Bezier(px - pr * 0.7, py - pr * 0.8, px - pr, py - pr * 0.2, px - pr * 0.9, py + pr * 0.3);
            target.Bezier(px - pr * 0.6, py + pr * 0.8, px + pr * 0.2, py + pr, px + pr * 0.6, py + pr * 0.7);
            target.Bezier(px + pr * 0.95, py + pr * 0.5, px + pr, py + pr * 0.3, px + pr, py);
            target.Stroke(color: (int)(pool % 2d == 0d ? primary : secondary), width: 1.5, alpha: 0.45);
            for (double pebble = 0d; pebble < 3d; pebble += 1d)
            {
                target.Circle(px + (Hash01(seed, pool * 4d + pebble, 347d) - 0.5) * pr, py + (Hash01(seed, pool * 4d + pebble, 349d) - 0.5) * pr * 0.7, 1.6 + pebble).Fill(color: (int)(secondary), alpha: 0.45);
            }
        }
    }

    private static void DrawSeaweedSway(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double blade = 0d; blade < 6d; blade += 1d)
        {
            var x = -radius * 0.55 + blade * radius * 0.22 + (Hash01(seed, blade, 353d) - 0.5) * radius * 0.06;
            var h = radius * (0.4 + Hash01(seed, blade, 359d) * 0.3);
            var sway = (blade % 2d == 0d ? 1d : -1d) * radius * 0.12;
            target.MoveTo(x, radius * 0.62).Bezier(x + sway, radius * 0.62 - h * 0.4, x - sway, radius * 0.62 - h * 0.7, x + sway * 0.5, radius * 0.62 - h).Stroke(color: (int)(blade % 2d == 0d ? primary : secondary), width: 2d, alpha: 0.5 - blade * 0.03);
            target.Circle(x + sway * 0.5, radius * 0.62 - h, 2d).Fill(color: (int)(secondary), alpha: 0.5);
        }
        for (double i = 0d; i < 6d; i += 1d)
        {
            target.Circle((Hash01(seed, i, 367d) - 0.5) * radius * 1.1, -radius * 0.5 + Hash01(seed, i, 373d) * radius * 0.5, 1.4 + Hash01(seed, i, 379d) * 1.6).Stroke(color: (int)(primary), width: 1d, alpha: 0.35);
        }
    }

    private static void DrawDeepCurrent(ArtContext context)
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
            var y = -radius * 0.4 + line * radius * 0.2;
            var lift = (line % 2d == 0d ? 1d : -1d) * radius * 0.06;
            target.MoveTo(-bleed.X, y).Bezier(-radius * 0.3, y + lift, radius * 0.3, y - lift, bleed.X, y).Stroke(color: (int)(line == 2d ? secondary : primary), width: line == 2d ? 2d : 1d, alpha: 0.32 + line % 3d * 0.07);
        }
        for (double i = 0d; i < 6d; i += 1d)
        {
            var x = (Hash01(seed, i, 383d) - 0.5) * radius * 1.2;
            var y = -radius * 0.3 + Hash01(seed, i, 389d) * radius * 0.6;
            var s = 5d + Hash01(seed, i, 397d) * 4d;
            var flip = i % 2d == 0d ? 1d : -1d;
            target.MoveTo(x - s * flip, y - s * 0.5).LineTo(x, y).LineTo(x - s * flip, y + s * 0.5).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.55);
        }
    }
}
