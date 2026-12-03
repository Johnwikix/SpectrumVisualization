using System;
using System.Collections.Generic;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static readonly string[][] ParticleShapes =
    [
        ["square", "diamond", "sparkle"],
        ["ring", "hexagon", "dot"],
        ["bar", "plus", "square"],
        ["triangle", "diamond", "plus"],
        ["dot", "ring", "sparkle"],
        ["chevron", "bar", "hexagon"]
    ];

    private static void AppendParticles(List<Layer> layers, string kind, double width, double height, double seed)
    {
        int variant = (int)(Mix(seed, 0xc2b2ae35) % 6);
        string[] palette = ParticleShapes[variant];
        int count = kind == "type-impact" ? 24 : 12;
        int iconCount = (count + 3) / 4, iconIndex = 0;
        for (int i = 0; i < count; i++)
        {
            double size = 4 + (seed + i) % 12;
            var shape = new Shape();
            Vector3 icon = NoIcon;
            if (i * iconCount / count != (i + 1) * iconCount / count)
            {
                DrawFlower(shape);
                shape.SetScale(size * 7 / 24, size * 7 / 24);
                icon = new(iconIndex++, iconCount, FoliaPlanNumber.ToSingle(.62 + Math.Abs(seed + i * 17) % 4 * .08));
            }
            else
                DrawParticle(shape, palette[(int)((seed + i) % palette.Length)], size, i % 2 == 0 ? 1 : 2, .55 + Hash01(seed, i, 59) * .3);
            var (x, y, rotation) = ParticlePlacement(variant, i, count, seed, width, height);
            shape.SetPosition(x, y);
            shape.Rotation = rotation;
            layers.Add(new(shape, 3, icon));
        }
    }

    private static (double X, double Y, double Rotation) ParticlePlacement(int variant, int index, int count,
        double seed, double width, double height)
    {
        double halfWidth = width / 2, halfHeight = height / 2, radius = Math.Min(width, height);
        double Jitter(int salt, double range) => (Hash01(seed, index, salt) - .5) * range;
        double baseRotation = Hash01(seed, index, 11) * Math.PI * 2;
        switch (variant)
        {
            case 1:
                double ringRadius = radius * (.36 + index % 2 * .26);
                double angle = (double)index / count * Math.PI * 4 + Jitter(13, .35);
                return (Math.Cos(angle) * ringRadius, Math.Sin(angle) * ringRadius * .86, angle + Math.PI / 2);
            case 2:
                int edgeSide = index % 2 == 0 ? -1 : 1;
                double edgeT = (index / 2 + .5) / Math.Max(1, count / 2);
                return (-halfWidth + width * (.06 + .88 * edgeT) + Jitter(17, width * .03),
                    edgeSide * halfHeight * .78 + Jitter(19, height * .05), edgeSide < 0 ? 0 : Math.PI);
            case 3:
                int corner = index % 4;
                int sx = corner % 2 == 0 ? -1 : 1, sy = corner < 2 ? -1 : 1;
                return (sx * halfWidth * .68 + Jitter(23, width * .12), sy * halfHeight * .62 + Jitter(29, height * .12), baseRotation);
            case 4:
                int column = index % 6, row = index / 6 % 4;
                return (-halfWidth * .8 + column / 5d * halfWidth * 1.6 + Jitter(31, width * .06),
                    -halfHeight * .72 + row / 3d * halfHeight * 1.44 + Jitter(37, height * .06), baseRotation);
            case 5:
                int side = index % 2 == 0 ? -1 : 1;
                double t = (index / 2 + .5) / Math.Max(1, (count + 1) / 2);
                return (side * halfWidth * .74 + Jitter(41, width * .04),
                    -halfHeight * .8 + t * halfHeight * 1.6 + Jitter(43, height * .05), side < 0 ? Math.PI : 0);
            default:
                return (-halfWidth + width * Hash01(seed, index, 47), -halfHeight + height * Hash01(seed, index, 53), baseRotation);
        }
    }

    private static void DrawFlower(Shape shape)
    {
        for (int i = 0; i < 6; i++)
        {
            double angle = i * Math.PI / 3;
            shape.Circle(Math.Cos(angle) * 5.5, Math.Sin(angle) * 5.5, 4).Stroke(1, 1.5);
        }
        shape.Circle(0, 0, 2).Stroke(1, 1.5);
    }

    private static void DrawParticle(Shape target, string shape, double size, int color, double alpha)
    {
        switch (shape)
        {
            case "diamond":
                target.MoveTo(0, -size).LineTo(size, 0).LineTo(0, size).LineTo(-size, 0).Fill(color, alpha * .85);
                break;
            case "sparkle":
                target.MoveTo(0, -size * 1.5).Quadratic(0, 0, size * 1.5, 0).Quadratic(0, 0, 0, size * 1.5)
                    .Quadratic(0, 0, -size * 1.5, 0).Quadratic(0, 0, 0, -size * 1.5).Fill(color, alpha * 1.2);
                break;
            case "plus":
                double arm = size * .34;
                target.Rect(-size, -arm, size * 2, arm * 2).Fill(color, alpha * .9);
                target.Rect(-arm, -size, arm * 2, size * 2).Fill(color, alpha * .9);
                break;
            case "ring":
                target.Circle(0, 0, size).Stroke(color, Math.Max(1, size * .22), alpha * .9);
                break;
            case "triangle":
                target.MoveTo(0, -size).LineTo(size * .9, size * .7).LineTo(-size * .9, size * .7)
                    .LineTo(0, -size).Fill(color, alpha * .85);
                break;
            case "hexagon":
                for (int i = 0; i <= 6; i++)
                {
                    double angle = i * Math.PI / 3;
                    double x = Math.Sin(angle) * size, y = -Math.Cos(angle) * size;
                    if (i == 0) target.MoveTo(x, y);
                    else target.LineTo(x, y);
                }
                target.Stroke(color, Math.Max(1, size * .16), alpha);
                break;
            case "bar":
                target.Rect(-size, -size * .18, size * 2, size * .36).Fill(color, alpha * .85);
                break;
            case "dot":
                target.Circle(0, 0, size * .34).Fill(color, alpha);
                break;
            case "chevron":
                target.MoveTo(-size * .5, -size * .55).LineTo(size * .35, 0).LineTo(-size * .5, size * .55)
                    .Stroke(color, Math.Max(1.5, size * .2), alpha);
                break;
            default:
                target.Rect(-size / 2, -size / 2, size, size).Fill(color, alpha);
                break;
        }
    }
}
