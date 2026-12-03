using System;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    internal static FoliaSonnetGraphics BuildTextShape(int seed, bool chorus, double font, double viewport, CancellationToken token)
    {
        var shape = new Shape();
        int color = seed % 2 == 0 ? 1 : 2;
        int selector = seed % (chorus ? 10 : 4);
        bool hollow = chorus ? selector < 9 : selector is 1 or 2;
        int group = seed / (chorus ? 10 : 4);
        double alpha = (chorus ? .4 : .25) + seed % 10 * .03;
        double multiplier = chorus ? 1.5 + seed % 5 * .3 : 1;
        double width = Math.Max(font * 2.5 * multiplier, viewport * .12 * multiplier);
        double height = Math.Max(font * 1.8 * multiplier, viewport * .08 * multiplier);
        if (hollow)
            DrawHollowTextShape(shape, (group + selector) % 4, seed, chorus, width, height, font, color, alpha);
        else
            DrawSolidTextShape(shape, group % 3, width, height, color, alpha);
        return Record([new(shape, 4, NoIcon)], token);
    }

    private static void DrawHollowTextShape(Shape shape, int variant, int seed, bool chorus, double width,
        double height, double font, int color, double alpha)
    {
        switch (variant)
        {
            case 2:
                double radius = Math.Min(width, height) * .46;
                shape.Circle(0, 0, radius).Stroke(color, 1.5, alpha);
                shape.Circle(-width * .17, 0, radius * .72).Stroke(2, 1, alpha * .72);
                shape.Circle(width * .17, 0, radius * .72).Stroke(2, 1, alpha * .72);
                shape.MoveTo(-width * .62, 0).LineTo(width * .62, 0).Stroke(color, 1, alpha * .64);
                shape.MoveTo(0, -height * .62).LineTo(0, height * .62).Stroke(color, 1, alpha * .64);
                break;
            case 3:
                double halfWidth = width * .46, arch = Math.Min(width * .34, height * .52);
                for (int i = 0; i < 2; i++)
                {
                    double x = (i == 0 ? -1 : 1) * halfWidth * .42;
                    shape.MoveTo(x - arch * .72, height * .42).LineTo(x - arch * .72, 0)
                        .Arc(x, 0, arch * .72, Math.PI, 0).LineTo(x + arch * .72, height * .42)
                        .Stroke(i == 0 ? color : 2, 1.5, alpha);
                    shape.MoveTo(x - arch * .48, height * .42).LineTo(x - arch * .48, 0)
                        .Arc(x, 0, arch * .48, Math.PI, 0).LineTo(x + arch * .48, height * .42)
                        .Stroke(i == 0 ? 2 : color, 1, alpha * .58);
                }
                shape.MoveTo(-halfWidth, height * .42).LineTo(halfWidth, height * .42).Stroke(color, 2, alpha * .72);
                break;
            default:
                double frameWidth = variant == 1 ? width * .8 : width;
                double frameHeight = variant == 1 ? height * .8 : height;
                shape.Rect(-frameWidth / 2, -frameHeight / 2, frameWidth, frameHeight).Stroke(color, Math.Max(1.5, font * .02), alpha);
                if (chorus && seed % 2 == 0)
                    shape.Rect(-frameWidth * .6, -frameHeight * .6, frameWidth * 1.2, frameHeight * 1.2).Stroke(color, 1, alpha * .5);
                if (variant == 1) shape.Rotation = Math.PI / 4;
                break;
        }
    }

    private static void DrawSolidTextShape(Shape shape, int variant, double width, double height, int color, double alpha)
    {
        if (variant == 1)
        {
            ReadOnlySpan<double> heights = [.24, .35, .2, .82, .3, .1, .23, .16];
            double spacing = width / (heights.Length + 1);
            for (int i = 0; i < heights.Length; i++)
            {
                double x = -width / 2 + spacing * (i + 1), baseline = height * (.12 - i * .035);
                shape.MoveTo(x - spacing * .12, baseline - height * heights[i] * .5)
                    .LineTo(x + spacing * .12, baseline + height * heights[i] * .5)
                    .Stroke(i % 2 == 0 ? 3 : 2, Math.Max(2, height * .025), alpha * .52);
            }
        }
        else if (variant == 2)
        {
            for (int i = 0; i < 5; i++)
            {
                double x = -width * .34 + i * width * .17;
                double top = -height * (.42 - i * .035), elbow = -height * (.08 - i * .025), bottom = height * (.35 + i * .035);
                shape.MoveTo(x - width * .16, top).LineTo(x, elbow).LineTo(x - width * .015, bottom)
                    .Stroke(i % 2 == 0 ? 3 : 2, Math.Max(2, height * .022), alpha * .52);
            }
        }
        else
        {
            double radius = width * .5, spacing = Math.Max(4, width * .05);
            shape.Circle(0, 0, radius).Fill(color, alpha * .15);
            var hatch = new Shape();
            for (double offset = -radius; offset < radius; offset += spacing)
            {
                double h = Math.Sqrt(Math.Max(0, radius * radius - offset * offset));
                hatch.MoveTo(offset + radius * .4, -h + radius * .4).LineTo(offset + radius * .4, h + radius * .4);
            }
            hatch.Stroke(color, 1.5, alpha * .6);
            shape.Add(hatch);
        }
    }
}
