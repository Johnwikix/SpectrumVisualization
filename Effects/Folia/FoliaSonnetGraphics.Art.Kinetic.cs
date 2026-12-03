using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawPendulumWave(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var pivotY = -radius * 0.42;
        var bobs = 9d;
        for (double i = 0d; i < bobs; i += 1d)
        {
            var x = -radius * 0.5 + i / (bobs - 1d) * radius;
            var len = radius * (0.4 + i * 0.035);
            var swing = Math.Sin(i * 0.9 + seed * 0.07) * 0.35;
            var bx = x + Math.Sin(swing) * len;
            var by = pivotY + Math.Cos(swing) * len;
            target.MoveTo(x, pivotY).LineTo(bx, by).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
            target.Circle(bx, by, 3.5 + i % 3d).Fill(color: (int)(i % 2d == 0d ? secondary : primary), alpha: 0.7);
        }
        target.MoveTo(-radius * 0.58, pivotY).LineTo(radius * 0.58, pivotY).Stroke(color: (int)(primary), width: 2d, alpha: 0.35);
    }

    private static void DrawDominoArc(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var count = 10d;
        var arcR = radius * 0.55;
        for (double i = 0d; i < count; i += 1d)
        {
            var angle = Math.PI * 1.15 + i / (count - 1d) * Math.PI * 0.7;
            var bx = Math.Cos(angle) * arcR;
            var by = Math.Sin(angle) * arcR + radius * 0.5;
            var tilt = i / (count - 1d) * 1.1 * (seed % 2d == 0d ? 1d : -1d);
            var w = radius * 0.035;
            var h = radius * 0.14;
            var cos = Math.Cos(tilt);
            var sin = Math.Sin(tilt);
            double[] corner(double cx, double cy) => new double[] { bx + cx * cos - cy * sin, by + cx * sin + cy * cos };
            var values1 = corner(-w, 0d);
            var x1 = values1[0];
            var y1 = values1[1];
            var values2 = corner(w, 0d);
            var x2 = values2[0];
            var y2 = values2[1];
            var values3 = corner(w, -h * 2d);
            var x3 = values3[0];
            var y3 = values3[1];
            var values4 = corner(-w, -h * 2d);
            var x4 = values4[0];
            var y4 = values4[1];
            target.MoveTo(x1, y1).LineTo(x2, y2).LineTo(x3, y3).LineTo(x4, y4).LineTo(x1, y1).Stroke(color: (int)(i % 3d == 0d ? secondary : primary), width: 1.5, alpha: 0.55);
        }
    }

    private static void DrawGearCluster(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var gears = new Gear[] { new Gear(0d, 0d, radius * 0.26, 10d), new Gear(radius * 0.42, -radius * 0.2, radius * 0.16, 8d), new Gear(-radius * 0.4, radius * 0.22, radius * 0.13, 7d) };
        var items1 = gears;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double gi = itemIndex1;
            var gear = items1[itemIndex1];
            var color = gi == 1d ? secondary : primary;
            target.Circle(gear.X, gear.Y, gear.R).Stroke(color: (int)(color), width: 2d, alpha: 0.55);
            target.Circle(gear.X, gear.Y, gear.R * 0.3).Stroke(color: (int)(color), width: 1.5, alpha: 0.45);
            var offset = Hash01(seed, gi, 467d) * Math.Tau;
            for (double t = 0d; t < gear.Teeth; t += 1d)
            {
                var angle = offset + t / gear.Teeth * Math.Tau;
                target.MoveTo(gear.X + Math.Cos(angle) * gear.R, gear.Y + Math.Sin(angle) * gear.R).LineTo(gear.X + Math.Cos(angle) * gear.R * 1.18, gear.Y + Math.Sin(angle) * gear.R * 1.18).Stroke(color: (int)(color), width: 3d, alpha: 0.5);
            }
        }
    }

    private static void DrawCircuitDelta(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bleed = ResolveBleed(width, height, radius);
        var lanes = 4d;
        for (double lane = 0d; lane < lanes; lane += 1d)
        {
            var y = -radius * 0.36 + lane * radius * 0.24;
            var bendX = -radius * 0.3 + Hash01(seed, lane, 479d) * radius * 0.6;
            var drop = (lane % 2d == 0d ? 1d : -1d) * radius * 0.08;
            target.MoveTo(-bleed.X, y).LineTo(bendX - Math.Abs(drop), y).LineTo(bendX, y + drop).LineTo(bleed.X, y + drop).Stroke(color: (int)(lane == 1d ? secondary : primary), width: 1.5, alpha: 0.45);
            target.Circle(bendX, y + drop, 3d).Fill(color: (int)(secondary), alpha: 0.7);
            target.Circle(-bleed.X * 0.55, y, 2.5).Stroke(color: (int)(primary), width: 1d, alpha: 0.5);
        }
    }

    private static void DrawSignalTower(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var baseY = radius * 0.45;
        var topY = -radius * 0.3;
        target.MoveTo(-radius * 0.12, baseY).LineTo(0d, topY).LineTo(radius * 0.12, baseY).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        for (double brace = 1d; brace <= 3d; brace += 1d)
        {
            var y = baseY - (baseY - topY) * (brace / 4d);
            var half = radius * 0.12 * (1d - brace / 4.5);
            target.MoveTo(-half, y).LineTo(half, y - radius * 0.06).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        }
        target.Circle(0d, topY, radius * 0.03).Fill(color: (int)(secondary), alpha: 0.9);
        for (double side = -1d; side <= 1d; side += 2d)
        {
            for (double ring = 0d; ring < 3d; ring += 1d)
            {
                var r = radius * (0.12 + ring * 0.13);
                target.Arc(0d, topY, r, side < 0d ? Math.PI * 0.75 : -Math.PI * 0.25, side < 0d ? Math.PI * 1.25 : Math.PI * 0.25).Stroke(color: (int)(ring == 1d ? secondary : primary), width: 1.5, alpha: 0.45 - ring * 0.1);
            }
        }
    }

    private static void DrawSpiralStair(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var steps = 12d;
        var startAngle = Hash01(seed, 0d, 487d) * Math.Tau;
        for (double i = 0d; i < steps; i += 1d)
        {
            var angle = startAngle + i * 0.42;
            var r = radius * (0.14 + i * 0.04);
            var x = Math.Cos(angle) * r;
            var y = radius * 0.4 - i * radius * 0.055;
            var tread = radius * 0.09;
            target.MoveTo(x, y).LineTo(x + Math.Cos(angle) * tread, y + Math.Sin(angle) * tread * 0.4).Stroke(color: (int)(i % 3d == 0d ? secondary : primary), width: 2d, alpha: 0.55);
            target.MoveTo(x + Math.Cos(angle) * tread, y + Math.Sin(angle) * tread * 0.4).LineTo(x + Math.Cos(angle) * tread, y + Math.Sin(angle) * tread * 0.4 - radius * 0.055).Stroke(color: (int)(primary), width: 1d, alpha: 0.35);
        }
        target.MoveTo(0d, radius * 0.45).LineTo(0d, -radius * 0.35).Stroke(color: (int)(primary), width: 2d, alpha: 0.3);
    }

    private static void DrawWaterfallLines(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var streams = 9d;
        for (double i = 0d; i < streams; i += 1d)
        {
            var x = -radius * 0.5 + i / (streams - 1d) * radius + (Hash01(seed, i, 491d) - 0.5) * radius * 0.05;
            var topY = -radius * 0.6 + Hash01(seed, i, 499d) * radius * 0.15;
            var len = radius * (0.55 + Hash01(seed, i, 503d) * 0.35);
            target.MoveTo(x, topY).LineTo(x, topY + len).Stroke(color: (int)(i % 3d == 0d ? secondary : primary), width: i % 3d == 0d ? 2d : 1d, alpha: 0.4 + i % 3d * 0.08);
        }
        for (double i = 0d; i < 5d; i += 1d)
        {
            var x = -radius * 0.4 + i * radius * 0.2;
            target.Arc(x, radius * 0.5, radius * 0.07, Math.PI, Math.Tau).Stroke(color: (int)(secondary), width: 1d, alpha: 0.4);
        }
    }

    private static void DrawPinwheel(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var hubR = radius * 0.05;
        for (double blade = 0d; blade < 4d; blade += 1d)
        {
            var angle = blade / 4d * Math.Tau + Hash01(seed, 0d, 509d) * 0.5;
            var tipR = radius * 0.5;
            var tx = Math.Cos(angle) * tipR;
            var ty = Math.Sin(angle) * tipR;
            var edgeAngle = angle + 0.7;
            target.MoveTo(Math.Cos(angle) * hubR, Math.Sin(angle) * hubR).Quadratic(Math.Cos(edgeAngle) * tipR * 0.55, Math.Sin(edgeAngle) * tipR * 0.55, tx, ty).Stroke(color: (int)(blade % 2d == 0d ? primary : secondary), width: 2d, alpha: 0.55);
            target.MoveTo(tx, ty).LineTo(Math.Cos(angle + 0.45) * tipR * 0.62, Math.Sin(angle + 0.45) * tipR * 0.62).Stroke(color: (int)(blade % 2d == 0d ? primary : secondary), width: 1.5, alpha: 0.4);
        }
        target.Circle(0d, 0d, hubR).Fill(color: (int)(secondary), alpha: 0.8);
        target.Circle(0d, 0d, radius * 0.56).Stroke(color: (int)(primary), width: 1d, alpha: 0.15);
    }

    private static void DrawRippleDrop(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var dx = (Hash01(seed, 0d, 521d) - 0.5) * radius * 0.2;
        target.MoveTo(dx, -radius * 0.52);
        target.Bezier(dx + radius * 0.07, -radius * 0.36, dx + radius * 0.06, -radius * 0.3, dx, -radius * 0.27);
        target.Bezier(dx - radius * 0.06, -radius * 0.3, dx - radius * 0.07, -radius * 0.36, dx, -radius * 0.52);
        target.Stroke(color: (int)(secondary), width: 2d, alpha: 0.65);
        for (double ring = 0d; ring < 4d; ring += 1d)
        {
            var r = radius * (0.14 + ring * 0.13);
            var y = radius * 0.25;
            var gapAt = Hash01(seed, ring, 523d) * Math.Tau;
            target.Arc(dx, y, r, gapAt, gapAt + Math.Tau * 0.72).Stroke(color: (int)(ring % 2d == 0d ? primary : secondary), width: ring == 0d ? 2d : 1d, alpha: 0.5 - ring * 0.09);
        }
        target.MoveTo(dx - radius * 0.05, radius * 0.2).LineTo(dx - radius * 0.02, radius * 0.12).Stroke(color: (int)(primary), width: 1.5, alpha: 0.5);
        target.MoveTo(dx + radius * 0.05, radius * 0.2).LineTo(dx + radius * 0.02, radius * 0.12).Stroke(color: (int)(primary), width: 1.5, alpha: 0.5);
    }

    private static void DrawSuspensionBridge(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bleed = ResolveBleed(width, height, radius);
        var deckY = radius * 0.3;
        var towerX = radius * 0.34;
        var towerTop = -radius * 0.28;
        target.MoveTo(-bleed.X, deckY).LineTo(bleed.X, deckY).Stroke(color: (int)(primary), width: 2d, alpha: 0.5);
        foreach (var side in new double[] { -1d, 1d })
        {
            var x = side * towerX;
            target.MoveTo(x - radius * 0.03, deckY).LineTo(x - radius * 0.03, towerTop).Stroke(color: (int)(primary), width: 2d, alpha: 0.55);
            target.MoveTo(x + radius * 0.03, deckY).LineTo(x + radius * 0.03, towerTop).Stroke(color: (int)(primary), width: 2d, alpha: 0.55);
            target.MoveTo(x - radius * 0.04, towerTop + radius * 0.08).LineTo(x + radius * 0.04, towerTop + radius * 0.08).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.45);
        }
        target.MoveTo(-bleed.X, deckY - radius * 0.1).Quadratic(-towerX, towerTop - radius * 0.06, -towerX, towerTop).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.5);
        target.MoveTo(-towerX, towerTop).Quadratic(0d, deckY - radius * 0.04, towerX, towerTop).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.5);
        target.MoveTo(towerX, towerTop).Quadratic(bleed.X, deckY - radius * 0.1, bleed.X, deckY - radius * 0.06).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.5);
        for (double i = 1d; i < 7d; i += 1d)
        {
            var t = i / 7d;
            var x = -towerX + t * towerX * 2d;
            var cableY = (1d - t) * (1d - t) * towerTop + 2d * (1d - t) * t * (deckY - radius * 0.04) + t * t * towerTop;
            target.MoveTo(x, cableY).LineTo(x, deckY).Stroke(color: (int)(primary), width: 1d, alpha: 0.35);
        }
    }

    private static void DrawFieldLines(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var poleGap = radius * 0.2;
        for (double loop = 0d; loop < 4d; loop += 1d)
        {
            var bulge = radius * (0.2 + loop * 0.16);
            foreach (var mirror in new double[] { -1d, 1d })
            {
                target.MoveTo(0d, -poleGap);
                target.Bezier(mirror * bulge, -poleGap - radius * 0.1, mirror * bulge, poleGap + radius * 0.1, 0d, poleGap);
                target.Stroke(color: (int)(loop % 2d == 0d ? primary : secondary), width: loop == 0d ? 2d : 1d, alpha: 0.5 - loop * 0.08);
            }
        }
        target.Circle(0d, -poleGap, radius * 0.04).Fill(color: (int)(secondary), alpha: 0.85);
        target.Circle(0d, poleGap, radius * 0.04).Fill(color: (int)(primary), alpha: 0.85);
        target.MoveTo(-radius * 0.1, -poleGap).LineTo(radius * 0.1, -poleGap).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.5);
        target.MoveTo(-radius * 0.1, poleGap).LineTo(radius * 0.1, poleGap).Stroke(color: (int)(primary), width: 1.5, alpha: 0.5);
    }

    private static void DrawPrismBeam(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bleed = ResolveBleed(width, height, radius);
        var s = radius * 0.24;
        var topY = -s * 0.7;
        var baseY = s * 0.55;
        target.MoveTo(0d, topY).LineTo(s * 0.8, baseY).LineTo(-s * 0.8, baseY).LineTo(0d, topY).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        target.MoveTo(0d, topY).LineTo(s * 0.8, baseY).LineTo(-s * 0.8, baseY).LineTo(0d, topY).Fill(color: (int)(primary), alpha: 0.06);
        var entryX = -s * 0.35;
        var entryY = s * 0.05;
        target.MoveTo(-bleed.X, entryY + radius * 0.12).LineTo(entryX, entryY).Stroke(color: (int)(secondary), width: 2.5, alpha: 0.6);
        for (double ray = 0d; ray < 4d; ray += 1d)
        {
            var exitY = -radius * 0.1 + ray * radius * 0.09;
            target.MoveTo(s * 0.4, entryY - radius * 0.05).LineTo(bleed.X, exitY).Stroke(color: (int)(ray == 1d ? secondary : primary), width: 1.5, alpha: 0.45 - ray * 0.05);
        }
    }

    private static void DrawEchoArcs(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double hop = 0d; hop < 5d; hop += 1d)
        {
            var side = hop % 2d == 0d ? -1d : 1d;
            var cx = side * radius * 0.52;
            var cy = -radius * 0.35 + hop * radius * 0.18;
            var r = radius * (0.14 + hop * 0.045);
            target.Arc(cx, cy, r, side < 0d ? -Math.PI / 2d : Math.PI / 2d, side < 0d ? Math.PI / 2d : Math.PI * 1.5).Stroke(color: (int)(hop % 2d == 0d ? primary : secondary), width: 2d - hop * 0.2, alpha: 0.55 - hop * 0.07);
            target.Circle(cx + (side < 0d ? r : -r) * 0.4, cy + r * 0.6, 1.8).Fill(color: (int)(secondary), alpha: 0.5);
        }
    }

    private static void DrawKiteString(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var kx = radius * 0.22 * (seed % 2d == 0d ? 1d : -1d);
        var ky = -radius * 0.3;
        var kw = radius * 0.16;
        var kh = radius * 0.22;
        target.MoveTo(kx, ky - kh).LineTo(kx + kw, ky).LineTo(kx, ky + kh).LineTo(kx - kw, ky).LineTo(kx, ky - kh).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        target.MoveTo(kx, ky - kh).LineTo(kx, ky + kh).Stroke(color: (int)(secondary), width: 1d, alpha: 0.4);
        target.MoveTo(kx - kw, ky).LineTo(kx + kw, ky).Stroke(color: (int)(secondary), width: 1d, alpha: 0.4);
        target.MoveTo(kx, ky - kh).LineTo(kx + kw, ky).LineTo(kx, ky + kh).LineTo(kx - kw, ky).LineTo(kx, ky - kh).Fill(color: (int)(primary), alpha: 0.06);
        var bows = new List<Point>();
        target.MoveTo(kx, ky + kh);
        var stringSteps = 24d;
        for (double i = 1d; i <= stringSteps; i += 1d)
        {
            var t = i / stringSteps;
            var x = kx - t * radius * 0.5 + Math.Sin(t * Math.PI * 2.2) * radius * 0.08;
            var y = ky + kh + t * radius * 0.6;
            target.LineTo(x, y);
            if ((i == 7d || i == 13d) || i == 19d)
            {
                bows.Add(new Point(x, y));
            }
        }
        target.Stroke(color: (int)(primary), width: 1.5, alpha: 0.5);
        var items1 = bows;
        for (int itemIndex1 = 0; itemIndex1 < items1.Count; itemIndex1++)
        {
            var x = items1[itemIndex1].X;
            var y = items1[itemIndex1].Y;
            var bowS = radius * 0.035;
            target.MoveTo(x, y).LineTo(x - bowS, y - bowS).LineTo(x, y - bowS * 0.3).LineTo(x + bowS, y - bowS).LineTo(x, y).Stroke(color: (int)(secondary), width: 1d, alpha: 0.55);
        }
    }
}
