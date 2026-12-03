using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawSonnetTerracesMg(ArtContext context)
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
        for (double band = 0d; band < 7d; band += 1d)
        {
            var y = radius * (-0.5 + band * 0.16);
            var amplitude = radius * (0.09 + band * 0.012);
            target.MoveTo(-bleed.X, y).Bezier(-radius * 0.35, y + amplitude * direction, radius * 0.08, y - amplitude * direction, bleed.X, y + amplitude * 0.35).LineTo(bleed.X, y + radius * 0.12).Bezier(radius * 0.12, y + radius * 0.04, -radius * 0.3, y + radius * 0.2, -bleed.X, y + radius * 0.12).Fill(color: (int)(band % 2d != 0 ? secondary : primary), alpha: 0.025 + band * 0.018);
            target.MoveTo(-bleed.X, y).Bezier(-radius * 0.35, y + amplitude * direction, radius * 0.08, y - amplitude * direction, bleed.X, y + amplitude * 0.35).Stroke(color: (int)(band % 2d != 0 ? secondary : primary), width: band % 3d == 0d ? 2.5 : 1d, alpha: 0.34 + band * 0.04);
        }
    }

    private static void DrawSonnetMountainLakeMg(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bleed = ResolveBleed(width, height, radius);
        var shift = (seed % 7d - 3d) / 3d * radius * 0.04;
        var back = new double[][] { new double[] { -bleed.X, radius * 0.1 }, new double[] { -radius * 0.42, -radius * 0.46 }, new double[] { -radius * 0.14, -radius * 0.16 }, new double[] { radius * 0.22, -radius * 0.62 }, new double[] { bleed.X, radius * 0.1 } };
        var front = new double[][] { new double[] { -bleed.X, radius * 0.22 }, new double[] { -radius * 0.28 + shift, -radius * 0.2 }, new double[] { radius * 0.06, radius * 0.05 }, new double[] { radius * 0.48 + shift, -radius * 0.28 }, new double[] { bleed.X, radius * 0.22 } };
        FillPolygon(target, back, secondary, 0.07);
        StrokePolygon(target, back, secondary, 0.46, 1.5);
        FillPolygon(target, front, primary, 0.12);
        StrokePolygon(target, front, primary, 0.66, 2.5);
        for (double line = 0d; line < 7d; line += 1d)
        {
            var y = radius * (0.28 + line * 0.07);
            var inset = radius * (0.08 + line % 3d * 0.08);
            target.MoveTo(-bleed.X + inset, y).LineTo(bleed.X - inset, y).Stroke(color: (int)(line % 2d != 0 ? secondary : primary), width: 1d, alpha: 0.2 + line * 0.035);
        }
        target.Circle(-radius * 0.48, -radius * 0.48, radius * 0.1).Fill(color: (int)(secondary), alpha: 0.14);
        target.Circle(-radius * 0.48, -radius * 0.48, radius * 0.13).Stroke(color: (int)(secondary), width: 2d, alpha: 0.5);
    }

    private static void DrawSonnetCoastalCliffMg(ArtContext context)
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
        var cliff = new double[][] { new double[] { -bleed.X * direction, bleed.Y }, new double[] { -radius * 0.78 * direction, -radius * 0.1 }, new double[] { -radius * 0.5 * direction, -radius * 0.34 }, new double[] { -radius * 0.18 * direction, radius * 0.08 }, new double[] { radius * 0.08 * direction, radius * 0.58 } };
        FillPolygon(target, cliff, primary, 0.11);
        StrokePolygon(target, cliff, primary, 0.62, 2.5);
        var towerX = -radius * 0.5 * direction;
        target.Rect(towerX - radius * 0.09, -radius * 0.42, radius * 0.18, radius * 0.45).Fill(color: (int)(secondary), alpha: 0.12);
        target.Rect(towerX - radius * 0.09, -radius * 0.42, radius * 0.18, radius * 0.45).Stroke(color: (int)(secondary), width: 2d, alpha: 0.7);
        target.MoveTo(towerX - radius * 0.14, -radius * 0.42).LineTo(towerX, -radius * 0.56).LineTo(towerX + radius * 0.14, -radius * 0.42).Fill(color: (int)(secondary), alpha: 0.2);
        target.MoveTo(towerX - radius * 0.14, -radius * 0.42).LineTo(towerX, -radius * 0.56).LineTo(towerX + radius * 0.14, -radius * 0.42).LineTo(towerX - radius * 0.14, -radius * 0.42).Stroke(color: (int)(secondary), width: 2d, alpha: 0.72);
        for (double wave = 0d; wave < 6d; wave += 1d)
        {
            var y = radius * (0.14 + wave * 0.1);
            target.MoveTo(-radius * 0.05 * direction, y).Quadratic(radius * 0.35 * direction, y - radius * 0.08, bleed.X * direction, y).Stroke(color: (int)(wave % 2d != 0 ? secondary : primary), width: wave % 3d == 0d ? 2d : 1d, alpha: 0.26 + wave * 0.045);
        }
    }
}
