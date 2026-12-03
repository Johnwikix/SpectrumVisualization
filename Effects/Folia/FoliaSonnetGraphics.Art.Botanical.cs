using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawSonnetFernMg(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var tilt = (seed % 2d != 0 ? 1d : -1d) * 0.18;
        target.MoveTo(-radius * 0.12, radius * 0.72).Bezier(-radius * 0.04, radius * 0.2, radius * 0.12, -radius * 0.24, radius * 0.02, -radius * 0.72).Stroke(color: (int)(primary), width: 3d, alpha: 0.62);
        for (double index = 0d; index < 13d; index += 1d)
        {
            var ratio = index / 13d;
            var x = -radius * 0.12 + radius * 0.14 * ratio;
            var y = radius * (0.63 - ratio * 1.23);
            var length = radius * (0.3 - Math.Abs(ratio - 0.5) * 0.18);
            DrawLeaf(target, x, y, length, length * 0.22, Math.PI + tilt - ratio * 0.25, index % 3d != 0 ? primary : secondary, 0.09 + ratio * 0.05);
            DrawLeaf(target, x, y, length, length * 0.22, -tilt + ratio * 0.25, index % 3d != 0 ? secondary : primary, 0.07 + ratio * 0.04);
        }
    }

    private static void DrawSonnetGinkgoMg(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        target.MoveTo(-radius * 0.72 * direction, radius * 0.55).Bezier(-radius * 0.25 * direction, radius * 0.16, radius * 0.08 * direction, -radius * 0.12, radius * 0.65 * direction, -radius * 0.5).Stroke(color: (int)(primary), width: 5d, alpha: 0.38);
        for (double index = 0d; index < 8d; index += 1d)
        {
            var ratio = index / 7d;
            var x = (-0.58 + ratio * 1.12) * radius * direction;
            var y = (0.4 - ratio * 0.78 + Math.Sin(index * 1.8) * 0.08) * radius;
            var angle = -1.1 + index % 3d * 0.7;
            var size = radius * (0.13 + index % 4d * 0.018);
            target.MoveTo(x, y).LineTo(x + Math.Cos(angle) * size * 0.7, y + Math.Sin(angle) * size * 0.7).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.42);
            var cx = x + Math.Cos(angle) * size;
            var cy = y + Math.Sin(angle) * size;
            target.MoveTo(cx, cy).Arc(cx, cy, size, angle + Math.PI * 0.1, angle + Math.PI * 0.9).LineTo(cx, cy).Fill(color: (int)(index % 2d != 0 ? primary : secondary), alpha: 0.09 + index % 3d * 0.04);
            target.MoveTo(cx, cy).Arc(cx, cy, size, angle + Math.PI * 0.1, angle + Math.PI * 0.9).LineTo(cx, cy).Stroke(color: (int)(primary), width: 1.5, alpha: 0.58);
        }
    }

    private static void DrawSonnetClimbingVineMg(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var mirror = seed % 2d == 0d ? 1d : -1d;
        for (double vine = 0d; vine < 3d; vine += 1d)
        {
            var offset = (vine - 1d) * radius * 0.3;
            target.MoveTo(offset, radius * 0.76).Bezier(offset + radius * 0.5 * mirror, radius * 0.38, offset - radius * 0.48 * mirror, -radius * 0.1, offset + radius * 0.22 * mirror, -radius * 0.76).Stroke(color: (int)(vine == 1d ? secondary : primary), width: vine == 1d ? 3d : 1.5, alpha: 0.46);
            for (double leaf = 0d; leaf < 5d; leaf += 1d)
            {
                var ratio = (leaf + 1d) / 6d;
                var x = offset + Math.Sin(ratio * Math.PI * 4d + vine) * radius * 0.16;
                var y = radius * (0.7 - ratio * 1.36);
                DrawLeaf(target, x, y, radius * 0.2, radius * 0.055, leaf % 2d != 0 ? -0.25 : Math.PI + 0.25, leaf % 2d != 0 ? secondary : primary, 0.08 + vine * 0.035);
            }
        }
    }
}
