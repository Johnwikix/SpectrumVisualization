using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawSonnetCamelliaMg(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var turn = seed % 12d * Math.PI / 72d;
        for (double ring = 0d; ring < 3d; ring += 1d)
        {
            var count = 7d + ring * 4d;
            for (double index = 0d; index < count; index += 1d)
            {
                var angle = turn + index / count * Math.PI * 2d + ring * 0.12;
                DrawPetal(target, 0d, 0d, radius * (0.28 + ring * 0.15), radius * (0.075 + ring * 0.018), angle, ring == 1d ? secondary : primary, 0.07 + ring * 0.045);
            }
        }
        target.Circle(0d, 0d, radius * 0.1).Fill(color: (int)(secondary), alpha: 0.22);
        target.Circle(0d, 0d, radius * 0.13).Stroke(color: (int)(primary), width: 3d, alpha: 0.68);
    }

    private static void DrawSonnetTulipFieldMg(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        for (double index = 0d; index < 7d; index += 1d)
        {
            var x = (-0.66 + index * 0.22) * radius;
            var top = (-0.3 + (seed + index * 5d) % 5d * 0.085) * radius;
            var bottom = radius * 0.68;
            target.MoveTo(x, bottom).Bezier(x + radius * 0.04 * direction, radius * 0.28, x - radius * 0.05 * direction, top + radius * 0.12, x, top).Stroke(color: (int)(index % 2d != 0 ? secondary : primary), width: 2d, alpha: 0.5);
            DrawLeaf(target, x, radius * 0.24, radius * 0.26, radius * 0.055, index % 2d != 0 ? -2.7 : -0.45, primary, 0.1);
            var bloomColor = index % 3d == 0d ? secondary : primary;
            target.MoveTo(x, top + radius * 0.14).Quadratic(x - radius * 0.18, top - radius * 0.04, x - radius * 0.11, top - radius * 0.2).LineTo(x, top - radius * 0.1).LineTo(x + radius * 0.11, top - radius * 0.2).Quadratic(x + radius * 0.18, top - radius * 0.04, x, top + radius * 0.14).Fill(color: (int)(bloomColor), alpha: 0.12 + index % 3d * 0.045);
            target.MoveTo(x, top + radius * 0.14).Quadratic(x - radius * 0.18, top - radius * 0.04, x - radius * 0.11, top - radius * 0.2).LineTo(x, top - radius * 0.1).LineTo(x + radius * 0.11, top - radius * 0.2).Quadratic(x + radius * 0.18, top - radius * 0.04, x, top + radius * 0.14).Stroke(color: (int)(bloomColor), width: 2d, alpha: 0.65);
        }
    }

    private static void DrawSonnetWildflowerMg(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double stem = 0d; stem < 9d; stem += 1d)
        {
            var x = (-0.72 + stem * 0.18) * radius;
            var lean = ((seed + stem * 7d) % 9d - 4d) * radius * 0.018;
            var flowerY = (-0.45 + (seed + stem * 3d) % 6d * 0.08) * radius;
            target.MoveTo(x, radius * 0.72).Quadratic(x - lean, radius * 0.12, x + lean, flowerY).Stroke(color: (int)(stem % 2d != 0 ? secondary : primary), width: 1.5, alpha: 0.42);
            for (double petal = 0d; petal < 5d; petal += 1d)
            {
                var angle = petal / 5d * Math.PI * 2d - Math.PI / 2d;
                DrawPetal(target, x + lean, flowerY, radius * 0.105, radius * 0.032, angle, stem % 3d != 0 ? primary : secondary, 0.1);
            }
            target.Circle(x + lean, flowerY, radius * 0.025).Fill(color: (int)(secondary), alpha: 0.48);
        }
    }
}
