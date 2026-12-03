using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawSpiralGalaxy(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double arm = 0d; arm < 2d; arm += 1d)
        {
            var offset = arm * Math.PI + Hash01(seed, arm, 101d) * 0.5;
            target.MoveTo(Math.Cos(offset) * radius * 0.06, Math.Sin(offset) * radius * 0.05);
            var steps = 56d;
            for (double i = 1d; i <= steps; i += 1d)
            {
                var t = i / steps;
                var angle = offset + t * Math.PI * 3.1;
                var r = radius * (0.06 + t * 0.62);
                target.LineTo(Math.Cos(angle) * r, Math.Sin(angle) * r * 0.72);
            }
            target.Stroke(color: (int)(arm == 0d ? primary : secondary), width: 2d, alpha: 0.5 - arm * 0.12);
        }
        target.Circle(0d, 0d, radius * 0.07).Fill(color: (int)(primary), alpha: 0.7);
        target.Circle(0d, 0d, radius * 0.12).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        for (double i = 0d; i < 14d; i += 1d)
        {
            var angle = Hash01(seed, i, 103d) * Math.Tau;
            var r = radius * (0.2 + Hash01(seed, i, 107d) * 0.55);
            target.Circle(Math.Cos(angle) * r, Math.Sin(angle) * r * 0.72, 1.4 + Hash01(seed, i, 109d) * 2.2).Fill(color: (int)(i % 3d == 0d ? secondary : primary), alpha: 0.3 + Hash01(seed, i, 113d) * 0.35);
        }
    }

    private static void DrawCometTrail(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        var hx = radius * 0.34 * direction;
        var hy = -radius * 0.18;
        for (double tail = 0d; tail < 3d; tail += 1d)
        {
            var spread = (tail - 1d) * radius * 0.12;
            target.MoveTo(hx - direction * radius * 0.04, hy + spread * 0.3).Bezier(hx - direction * radius * 0.35, hy + spread, hx - direction * radius * 0.6, hy + radius * 0.16 + spread, hx - direction * radius * (0.85 + tail * 0.06), hy + radius * 0.3 + spread * 1.2).Stroke(color: (int)(tail == 1d ? secondary : primary), width: 3d - tail, alpha: 0.55 - tail * 0.12);
        }
        target.Circle(hx, hy, radius * 0.09).Fill(color: (int)(primary), alpha: 0.75);
        target.Circle(hx, hy, radius * 0.14).Stroke(color: (int)(primary), width: 1d, alpha: 0.35);
        for (double i = 0d; i < 5d; i += 1d)
        {
            var x = (Hash01(seed, i, 127d) - 0.5) * radius * 1.4;
            var y = radius * (0.1 + Hash01(seed, i, 131d) * 0.5);
            var s = 2.5 + Hash01(seed, i, 137d) * 2.5;
            target.MoveTo(x - s, y).LineTo(x + s, y).Stroke(color: (int)(secondary), width: 1d, alpha: 0.45);
            target.MoveTo(x, y - s).LineTo(x, y + s).Stroke(color: (int)(secondary), width: 1d, alpha: 0.45);
        }
    }

    private static void DrawEclipseCorona(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var discR = radius * 0.24;
        target.Circle(0d, 0d, discR).Fill(color: (int)(primary), alpha: 0.16);
        target.Circle(0d, 0d, discR).Stroke(color: (int)(secondary), width: 2d, alpha: 0.65);
        target.Circle(0d, 0d, discR * 1.14).Stroke(color: (int)(primary), width: 1d, alpha: 0.25);
        var rays = 28d;
        for (double i = 0d; i < rays; i += 1d)
        {
            var angle = i / rays * Math.Tau + Hash01(seed, i, 139d) * 0.08;
            var inner = discR * 1.2;
            var outer = radius * (i % 2d == 0d ? 0.6 : 0.42) * (0.85 + Hash01(seed, i, 149d) * 0.3);
            target.MoveTo(Math.Cos(angle) * inner, Math.Sin(angle) * inner).LineTo(Math.Cos(angle) * outer, Math.Sin(angle) * outer).Stroke(color: (int)(i % 4d == 0d ? secondary : primary), width: i % 2d == 0d ? 2d : 1d, alpha: 0.3 + i % 3d * 0.1);
        }
    }

    private static void DrawMeteorShower(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        for (double i = 0d; i < 8d; i += 1d)
        {
            var x = (Hash01(seed, i, 151d) - 0.5) * radius * 1.5;
            var y = -radius * 0.55 + Hash01(seed, i, 157d) * radius * 0.9;
            var len = radius * (0.2 + Hash01(seed, i, 163d) * 0.3);
            var dx = direction * len;
            var dy = len * 0.55;
            target.MoveTo(x, y).LineTo(x - dx, y - dy).Stroke(color: (int)(primary), width: 2d, alpha: 0.55);
            target.MoveTo(x - dx * 0.15, y - dy * 0.15 + 3d).LineTo(x - dx * 0.85, y - dy * 0.85 + 3d).Stroke(color: (int)(secondary), width: 1d, alpha: 0.3);
            target.Circle(x, y, 2d + Hash01(seed, i, 167d) * 2d).Fill(color: (int)(i % 2d == 0d ? secondary : primary), alpha: 0.7);
        }
    }

    private static void DrawOrbitSatellites(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double ring = 0d; ring < 3d; ring += 1d)
        {
            var r = radius * (0.28 + ring * 0.18);
            var gapStart = Hash01(seed, ring, 173d) * Math.Tau;
            var segs = 3d + ring;
            for (double s = 0d; s < segs; s += 1d)
            {
                var start = gapStart + s / segs * Math.Tau;
                target.Arc(0d, 0d, r, start, start + Math.Tau / segs * 0.68).Stroke(color: (int)(ring == 1d ? secondary : primary), width: ring == 0d ? 2d : 1d, alpha: 0.35 + ring * 0.08);
            }
            var satAngle = Hash01(seed, ring, 179d) * Math.Tau;
            var sx = Math.Cos(satAngle) * r;
            var sy = Math.Sin(satAngle) * r;
            var d = 5d + ring * 2d;
            target.MoveTo(sx, sy - d).LineTo(sx + d, sy).LineTo(sx, sy + d).LineTo(sx - d, sy).LineTo(sx, sy - d).Fill(color: (int)(secondary), alpha: 0.75);
        }
        target.Circle(0d, 0d, radius * 0.06).Fill(color: (int)(primary), alpha: 0.8);
    }

    private static void DrawAuroraRibbons(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double band = 0d; band < 4d; band += 1d)
        {
            var x0 = -radius * 0.6 + band * radius * 0.38 + (Hash01(seed, band, 181d) - 0.5) * radius * 0.1;
            var sway = (band % 2d == 0d ? 1d : -1d) * radius * 0.2;
            target.MoveTo(x0, -radius * 0.75).Bezier(x0 + sway, -radius * 0.35, x0 - sway, radius * 0.1, x0 + sway * 0.6, radius * 0.55).Stroke(color: (int)(band % 2d == 0d ? primary : secondary), width: 7d - band, alpha: 0.16 + band * 0.05);
            target.MoveTo(x0 + radius * 0.06, -radius * 0.7).Bezier(x0 + sway + radius * 0.06, -radius * 0.3, x0 - sway + radius * 0.06, radius * 0.12, x0 + sway * 0.6 + radius * 0.06, radius * 0.5).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        }
        for (double i = 0d; i < 8d; i += 1d)
        {
            target.Circle((Hash01(seed, i, 191d) - 0.5) * radius * 1.5, -radius * 0.6 + Hash01(seed, i, 193d) * radius * 0.5, 1.4).Fill(color: (int)(secondary), alpha: 0.5);
        }
    }

    private static void DrawCrescentHalo(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var moonR = radius * 0.3;
        var cx = -radius * 0.12;
        var cy = -radius * 0.1;
        target.MoveTo(cx, cy - moonR);
        target.Arc(cx, cy, moonR, -Math.PI / 2d, Math.PI / 2d, false);
        target.Quadratic(cx - moonR * 0.45, cy, cx, cy - moonR);
        target.Fill(color: (int)(primary), alpha: 0.55);
        target.Circle(cx, cy, moonR * 1.35).Stroke(color: (int)(secondary), width: 1d, alpha: 0.3);
        target.Circle(cx, cy, moonR * 1.5).Stroke(color: (int)(primary), width: 1d, alpha: 0.16);
        for (double i = 0d; i < 3d; i += 1d)
        {
            var px = radius * (0.18 + i * 0.16);
            var topY = -radius * 0.5 + Hash01(seed, i, 197d) * radius * 0.1;
            var len = radius * (0.14 + Hash01(seed, i, 199d) * 0.12);
            target.MoveTo(px, topY).LineTo(px, topY + len).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
            var sr = 4d + i;
            var sy = topY + len + sr;
            target.MoveTo(px, sy - sr).LineTo(px + sr * 0.25, sy - sr * 0.25).LineTo(px + sr, sy).LineTo(px + sr * 0.25, sy + sr * 0.25).LineTo(px, sy + sr).LineTo(px - sr * 0.25, sy + sr * 0.25).LineTo(px - sr, sy).LineTo(px - sr * 0.25, sy - sr * 0.25).LineTo(px, sy - sr).Stroke(color: (int)(secondary), width: 1d, alpha: 0.6);
        }
    }

    private static void DrawNebulaVeil(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double blob = 0d; blob < 4d; blob += 1d)
        {
            var bx = (Hash01(seed, blob, 211d) - 0.5) * radius * 0.5;
            var by = (Hash01(seed, blob, 223d) - 0.5) * radius * 0.4;
            var br = radius * (0.2 + blob * 0.1);
            var wobble = Hash01(seed, blob, 227d) * 0.6;
            target.MoveTo(bx + br, by);
            target.Bezier(bx + br, by - br * (0.6 + wobble * 0.3), bx + br * 0.5, by - br, bx, by - br * (0.9 - wobble * 0.2));
            target.Bezier(bx - br * 0.6, by - br * 0.8, bx - br, by - br * 0.3, bx - br * (0.85 + wobble * 0.2), by + br * 0.2);
            target.Bezier(bx - br * 0.7, by + br * 0.7, bx - br * 0.2, by + br, bx + br * 0.3, by + br * (0.8 + wobble * 0.2));
            target.Bezier(bx + br * 0.8, by + br * 0.6, bx + br, by + br * 0.4, bx + br, by);
            target.Stroke(color: (int)(blob % 2d == 0d ? primary : secondary), width: 1.5, alpha: 0.35 - blob * 0.04);
            if (blob < 2d)
            {
                target.Fill(color: (int)(primary), alpha: 0.05);
            }
        }
        for (double i = 0d; i < 10d; i += 1d)
        {
            target.Circle((Hash01(seed, i, 229d) - 0.5) * radius * 1.2, (Hash01(seed, i, 233d) - 0.5) * radius * 1d, 1.2 + Hash01(seed, i, 239d) * 1.8).Fill(color: (int)(primary), alpha: 0.25 + Hash01(seed, i, 241d) * 0.3);
        }
    }

    private static void DrawStarMap(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double gx = 0d; gx < 5d; gx += 1d)
        {
            for (double gy = 0d; gy < 4d; gy += 1d)
            {
                var x = -radius * 0.6 + gx * radius * 0.3;
                var y = -radius * 0.45 + gy * radius * 0.3;
                target.MoveTo(x - 3d, y).LineTo(x + 3d, y).Stroke(color: (int)(primary), width: 1d, alpha: 0.18);
                target.MoveTo(x, y - 3d).LineTo(x, y + 3d).Stroke(color: (int)(primary), width: 1d, alpha: 0.18);
            }
        }
        var nodes = 6d;
        var px = 0d;
        var py = 0d;
        for (double i = 0d; i < nodes; i += 1d)
        {
            var x = -radius * 0.5 + Hash01(seed, i, 251d) * radius;
            var y = -radius * 0.4 + Hash01(seed, i, 257d) * radius * 0.8;
            if (i > 0d)
            {
                target.MoveTo(px, py).LineTo(x, y).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.55);
            }
            target.Circle(x, y, 3d).Fill(color: (int)(primary), alpha: 0.8);
            target.Circle(x, y, 6.5).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
            px = x;
            py = y;
        }
    }

    private static void DrawLunarTide(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var mx = radius * 0.28 * (seed % 2d == 0d ? 1d : -1d);
        var my = -radius * 0.34;
        target.Circle(mx, my, radius * 0.16).Fill(color: (int)(primary), alpha: 0.2);
        target.Circle(mx, my, radius * 0.16).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        target.Arc(mx, my, radius * 0.24, Math.PI * 0.2, Math.PI * 0.8).Stroke(color: (int)(secondary), width: 1d, alpha: 0.35);
        for (double row = 0d; row < 4d; row += 1d)
        {
            var y = radius * (0.05 + row * 0.14);
            var arcs = 6d - row;
            for (double i = 0d; i < arcs; i += 1d)
            {
                var x = -radius * 0.62 + i * radius * 0.24 + row % 2d * radius * 0.12;
                target.Arc(x, y, radius * 0.09, Math.PI, Math.Tau).Stroke(color: (int)(row % 2d == 0d ? primary : secondary), width: row == 0d ? 2d : 1d, alpha: 0.45 - row * 0.07);
            }
        }
    }
}
