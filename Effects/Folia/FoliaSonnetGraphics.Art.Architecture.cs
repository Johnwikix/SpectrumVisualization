using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawSonnetGreenhouseMg(ArtContext context)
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
        var shell = new double[][] { new double[] { -radius * 0.7, radius * 0.58 }, new double[] { -radius * 0.7, -radius * 0.12 }, new double[] { 0d, -radius * 0.62 }, new double[] { radius * 0.7, -radius * 0.12 }, new double[] { radius * 0.7, radius * 0.58 } };
        FillPolygon(target, shell, primary, 0.055);
        StrokePolygon(target, shell, primary, 0.68, 3d);
        target.MoveTo(0d, -radius * 0.62).LineTo(0d, radius * 0.58).Stroke(color: (int)(secondary), width: 2d, alpha: 0.5);
        for (double pane = -3d; pane <= 3d; pane += 1d)
        {
            var x = pane * radius * 0.18;
            target.MoveTo(x, radius * 0.58).LineTo(x * 0.38, -radius * (0.58 - Math.Abs(pane) * 0.04)).Stroke(color: (int)(pane % 2d != 0 ? secondary : primary), width: 1d, alpha: 0.32);
        }
        var doorX = radius * 0.2 * direction;
        target.Rect(doorX - radius * 0.13, radius * 0.08, radius * 0.26, radius * 0.5).Fill(color: (int)(secondary), alpha: 0.1);
        target.Rect(doorX - radius * 0.13, radius * 0.08, radius * 0.26, radius * 0.5).Stroke(color: (int)(secondary), width: 2d, alpha: 0.62);
        target.MoveTo(-bleed.X, radius * 0.58).LineTo(-radius * 0.7, radius * 0.58).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        target.MoveTo(radius * 0.7, radius * 0.58).LineTo(bleed.X, radius * 0.58).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
    }

    private static void DrawSonnetPagodaMg(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var lean = seed % 2d == 0d ? 1d : -1d;
        var bleed = ResolveBleed(width, height, radius);
        for (double floor = 0d; floor < 4d; floor += 1d)
        {
            var y = radius * (0.47 - floor * 0.27);
            var halfWidth = radius * (0.5 - floor * 0.075);
            var roof = new double[][] { new double[] { -halfWidth * 1.18, y }, new double[] { -halfWidth, y - radius * 0.11 }, new double[] { 0d, y - radius * 0.19 }, new double[] { halfWidth, y - radius * 0.11 }, new double[] { halfWidth * 1.18, y } };
            FillPolygon(target, roof, floor % 2d != 0 ? secondary : primary, 0.07 + floor * 0.025);
            StrokePolygon(target, roof, floor % 2d != 0 ? secondary : primary, 0.58, 2d);
            target.Rect(-halfWidth * 0.68, y, halfWidth * 1.36, radius * 0.17).Fill(color: (int)(primary), alpha: 0.035 + floor * 0.018);
            target.Rect(-halfWidth * 0.68, y, halfWidth * 1.36, radius * 0.17).Stroke(color: (int)(primary), width: 1d, alpha: 0.36);
        }
        target.MoveTo(0d, -radius * 0.62).LineTo(radius * 0.035 * lean, -radius * 0.78).Stroke(color: (int)(secondary), width: 3d, alpha: 0.65);
        target.MoveTo(-bleed.X, radius * 0.64).LineTo(-radius * 0.52, radius * 0.64).Stroke(color: (int)(secondary), width: 1d, alpha: 0.22);
        target.MoveTo(radius * 0.52, radius * 0.64).LineTo(bleed.X, radius * 0.64).Stroke(color: (int)(secondary), width: 1d, alpha: 0.22);
    }

    private static void DrawSonnetCityFacadeMg(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bleed = ResolveBleed(width, height, radius);
        var heights = new double[] { 0.52, 0.88, 0.66, 1.08, 0.74, 0.94, 0.58 };
        var buildingWidth = radius * 0.205;
        var items1 = heights;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double index = itemIndex1;
            var heightRatio = items1[itemIndex1];
            var x = radius * (-0.73 + index * 0.24);
            var heightY = radius * heightRatio;
            var color = index % 3d == 1d ? secondary : primary;
            target.Rect(x, radius * 0.62 - heightY, buildingWidth, heightY).Fill(color: (int)(color), alpha: 0.045 + index % 3d * 0.035);
            target.Rect(x, radius * 0.62 - heightY, buildingWidth, heightY).Stroke(color: (int)(color), width: index == 3d ? 3d : 1.5, alpha: 0.5);
            for (double row = 0d; row < Math.Floor(heightRatio * 6d); row += 1d)
            {
                for (double column = 0d; column < 2d; column += 1d)
                {
                    if ((row + column + index + seed) % 3d == 0d)
                    {
                        target.Rect(x + radius * (0.035 + column * 0.085), radius * 0.53 - heightY + row * radius * 0.13, radius * 0.045, radius * 0.055).Fill(color: (int)(column != 0 ? secondary : primary), alpha: 0.2);
                    }
                }
            }
        }
        target.MoveTo(-bleed.X, radius * 0.63).LineTo(bleed.X, radius * 0.63).Stroke(color: (int)(primary), width: 4d, alpha: 0.48);
    }
}
