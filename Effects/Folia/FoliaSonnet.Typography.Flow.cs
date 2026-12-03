using System;
using System.Collections.Generic;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnet
{
    private static void PlaceFlow(TypeBox[] boxes, int main, double width, double height, double font, string kind,
        int editorial, int secondary, int ribbon, int tableau, int collage, CancellationToken token)
    {
        var snapshot = new (double Scale, double Width, double Height)[boxes.Length];
        for (int i = 0; i < boxes.Length; i++)
        {
            var b = boxes[i];
            if (kind == "fragment-collage" && i != main)
            {
                if (Math.Abs(Math.Floor(b.Rotation / (Math.PI / 2) + .5) % 2) == 1) (b.Height, b.Width) = (b.Width, b.Height);
                b.Rotation = 0;
            }
            snapshot[i] = (b.Scale, b.Width, b.Height);
        }
        double flow = Math.Clamp(font * .35, 16, 40), stack = Math.Max(24, flow * 1.35);
        ReadOnlySpan<double> scales = [1, .92, .84, .76, .68, .6, .52];
        foreach (double scale in scales)
        {
            token.ThrowIfCancellationRequested();
            for (int i = 0; i < boxes.Length; i++)
            {
                boxes[i].Scale = snapshot[i].Scale * scale;
                boxes[i].Width = snapshot[i].Width * scale;
                boxes[i].Height = snapshot[i].Height * scale;
            }
            switch (kind)
            {
                case "quiet-tableau": Tableau(boxes, main, height, stack, tableau); break;
                case "tracking-ribbon": Ribbon(boxes, main, flow, ribbon); break;
                case "editorial-column": Editorial(boxes, main, width, height, flow, stack, editorial, secondary); break;
                case "fragment-collage": Collage(boxes, main, flow, stack, scale, collage, token); break;
                default: CrossStack(boxes, main, height, flow, stack); break;
            }
            bool fits = true;
            foreach (var b in boxes)
                if (Math.Abs(b.X) + b.Width / 2 > width * .48 + .5 || Math.Abs(b.Y) + b.Height / 2 > height * .46 + .5) { fits = false; break; }
            if (fits) break;
        }
    }

    private static void Tableau(TypeBox[] boxes, int main, double height, double gap, int variant)
    {
        var hero = boxes[main];
        bool horizontal = variant is 2 or 3;
        hero.X = 0; hero.Y = horizontal ? 0 : -height * .1;
        double tallestWidth = 0;
        foreach (var b in boxes) { b.VerticalDirection = !horizontal; tallestWidth = Math.Max(tallestWidth, b.Width); }
        double columnStep = tallestWidth + gap + (variant == 3 ? 70 : 0), safeHeight = height * .46;
        for (int side = -1; side <= 1; side += 2)
        {
            int column = 0;
            double y = side < 0 ? hero.Y - hero.Height / 2 - gap : hero.Y + hero.Height / 2 + gap;
            for (int i = main + side; (uint)i < (uint)boxes.Length; i += side)
            {
                var b = boxes[i];
                if (side < 0 ? y - b.Height < -safeHeight : y + b.Height > safeHeight) { column++; y = -side * safeHeight; }
                double x = variant == 1 ? hero.X - hero.Width / 2 + b.Width / 2 : variant == 3 ? hero.X + (i % 2 == 0 ? 35 : -35) : hero.X;
                b.X = x - side * column * columnStep;
                b.Y = y + side * b.Height / 2;
                y += side * (b.Height + gap);
                b.EnterX = variant == 1 ? -side * 20 : variant == 3 ? (b.X > hero.X ? 30 : -30) : 0;
                b.EnterY = variant is 1 or 3 ? 0 : -side * 20;
            }
        }
    }

    private static void Ribbon(TypeBox[] boxes, int main, double gap, int variant)
    {
        var hero = boxes[main]; hero.X = hero.Y = 0;
        for (int side = -1; side <= 1; side += 2)
        {
            double x = side < 0 ? hero.X - hero.Width / 2 - gap : hero.X + hero.Width / 2 + gap;
            for (int i = main + side; (uint)i < (uint)boxes.Length; i += side)
            {
                var b = boxes[i];
                b.X = x + side * b.Width / 2;
                b.Y = variant switch { 1 => hero.Y + hero.Height / 2 - b.Height / 2, 2 => hero.Y - hero.Height / 2 + b.Height / 2, _ => hero.Y + (i % 2 == 0 ? 10 : -10) };
                x += side * (b.Width + gap);
                b.EnterX = -side * (variant == 2 ? 20 : 30);
                b.EnterY = 0;
            }
        }
    }

    private readonly record struct TypeRect(double Left, double Right, double Top, double Bottom);
    private static void Collage(TypeBox[] boxes, int main, double gap, double stack, double scale, int variant, CancellationToken token)
    {
        var hero = boxes[main]; hero.X = hero.Y = 0;
        double baseRadius = Math.Sqrt(hero.Width * hero.Width + hero.Height * hero.Height) / 2 + stack;
        var placed = new List<TypeRect>(boxes.Length) { new(-hero.Width / 2, hero.Width / 2, -hero.Height / 2, hero.Height / 2) };
        double angle = Math.PI / 4;
        int support = 0, count = Math.Max(1, boxes.Length - 1);
        for (int i = 0; i < boxes.Length; i++)
        {
            if (i == main) continue;
            var b = boxes[i];
            double radius = baseRadius + scale * (variant == 1 ? 35 + (double)support / count * 150
                : variant == 2 ? (support % 2 == 1 ? 140 : 50) : 45 + support * 23 % 90);
            support++;
            double a = angle;
            TypeRect rect = default;
            bool clear = false;
            for (int ring = 0; ring < 14 && !clear; ring++)
            {
                token.ThrowIfCancellationRequested();
                for (int attempt = 0; attempt < 400; attempt++)
                {
                    double x = Math.Cos(a) * radius, y = Math.Sin(a) * radius * .65;
                    rect = new(x - b.Width / 2, x + b.Width / 2, y - b.Height / 2, y + b.Height / 2);
                    clear = true;
                    foreach (var r in placed)
                    {
                        double dx = Math.Max(r.Left - rect.Right, rect.Left - r.Right), dy = Math.Max(r.Top - rect.Bottom, rect.Top - r.Bottom);
                        if (Math.Max(dx, dy) < gap) { clear = false; break; }
                    }
                    if (clear) break;
                    a += .07;
                }
                if (!clear) radius += (36 + ring * 12) * scale;
            }
            angle = a + .02;
            placed.Add(rect);
            double cos = Math.Cos(a), sin = Math.Sin(a);
            b.X = hero.X + cos * radius; b.Y = hero.Y + sin * radius * .65;
            b.VerticalDirection = Math.Abs(cos) >= Math.Abs(sin);
            b.EnterX = cos * -60; b.EnterY = sin * -60;
        }
    }

    private static void CrossStack(TypeBox[] boxes, int main, double height, double flow, double stack)
    {
        var hero = boxes[main]; hero.X = hero.Y = 0;
        int top = main / 2, right = (boxes.Length - main) / 2;
        double Fill(int a, int b)
        {
            int n = b - a;
            if (n == 0) return 0;
            double available = Math.Max(0, height * .46 - hero.Height / 2 - stack);
            if (available <= 0) return 0;
            double gaps = stack * (n - 1), content = 0;
            for (int i = a; i < b; i++) content += boxes[i].Height;
            if (content + gaps < available * .72)
            {
                double boost = Math.Min(2.2, (available * .72 - gaps) / Math.Max(1, content));
                for (int i = a; i < b; i++)
                {
                    var box = boxes[i];
                    double capped = Math.Min(boost, hero.Scale * .6 / box.Scale);
                    if (capped > 1.05) { box.Scale *= capped; box.Width *= capped; box.Height *= capped; }
                }
            }
            if (n < 2) return 0;
            double grown = 0;
            for (int i = a; i < b; i++) grown += boxes[i].Height;
            return Math.Clamp((available * .95 - grown) / (n - 1) - stack, 0, stack * 2);
        }
        double topStretch = Fill(0, top), bottomStretch = Fill(main + right + 1, boxes.Length);
        for (int side = -1; side <= 1; side += 2)
        {
            double x = side * (hero.Width / 2 + stack), y = side * (hero.Height / 2 + stack);
            int horizontal = side < 0 ? main - top : right;
            for (int step = 1; (uint)(main + side * step) < (uint)boxes.Length; step++)
            {
                int i = main + side * step; var b = boxes[i];
                b.VerticalDirection = step > horizontal;
                if (!b.VerticalDirection)
                {
                    b.X = x + side * b.Width / 2; b.Y = hero.Y + (i % 2 == 0 ? 10 : -10);
                    x += side * (b.Width + flow); b.EnterX = side * 30; b.EnterY = 0;
                }
                else
                {
                    b.X = hero.X + (i % 2 == 0 ? 15 : -15); b.Y = y + side * b.Height / 2;
                    y += side * (b.Height + stack + (side < 0 ? topStretch : bottomStretch));
                    b.EnterX = 0; b.EnterY = side * 30;
                }
            }
        }
    }
}
