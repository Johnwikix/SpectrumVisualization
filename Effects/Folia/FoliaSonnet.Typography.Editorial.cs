using System;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnet
{
    private static void Editorial(TypeBox[] boxes, int main, double width, double height, double flow, double stack, int variant, int secondary)
    {
        var hero = boxes[main];
        for (int i = 0; i < boxes.Length; i++) boxes[i].VerticalDirection = variant < 2 || variant == 4 && i == main;
        switch (variant)
        {
            case 0:
                hero.X = -width * .15; hero.Y = 0;
                for (int side = -1; side <= 1; side += 2)
                {
                    double y = hero.Y - hero.Height / 2 + stack * .5;
                    int start = side < 0 ? 0 : main + 1, end = side < 0 ? main : boxes.Length;
                    for (int i = start; i < end; i++)
                    {
                        var b = boxes[i];
                        b.X = side < 0 ? hero.X + hero.Width / 2 + flow + b.Width / 2 : hero.X - hero.Width / 2 - flow - b.Width / 2;
                        b.Y = y + b.Height / 2; y += b.Height + stack; b.EnterX = side * 20; b.EnterY = 0;
                    }
                }
                break;
            case 1:
            {
                double right = width * .28, safeH = height * .46;
                double wide = 0, sum = 0;
                foreach (var b in boxes) { wide = Math.Max(wide, b.Width); sum += b.Height; }
                double gaps = stack * (boxes.Length - 1);
                bool singleRail = sum * .52 + gaps <= safeH * 2;
                double y = singleRail ? -(sum + gaps) / 2 : -safeH;
                int rail = 0;
                foreach (var b in boxes)
                {
                    if (!singleRail && y + b.Height > safeH) { rail++; y = -safeH; }
                    b.X = right - rail * (wide + stack) - b.Width / 2;
                    b.Y = y + b.Height / 2; y += b.Height + stack; b.EnterX = 20; b.EnterY = 0;
                }
                break;
            }
            case 2:
            {
                hero.X = 0; hero.Y = -height * .25;
                if (main > 0)
                {
                    double tall = 0, total = 0;
                    for (int i = 0; i < main; i++) { tall = Math.Max(tall, boxes[i].Height); total += boxes[i].Width; }
                    double y = hero.Y - hero.Height / 2 - stack - tall / 2, x = hero.X - (total + flow * (main - 1)) / 2;
                    for (int i = 0; i < main; i++)
                    {
                        var b = boxes[i]; b.X = x + b.Width / 2; b.Y = y; x += b.Width + flow; b.EnterX = 0; b.EnterY = -20;
                    }
                }
                double left = hero.X - hero.Width * .25 - flow, right = hero.X + hero.Width * .25 + flow;
                double nextY = hero.Y + hero.Height / 2 + stack;
                for (int i = main + 1; i < boxes.Length; i += 2)
                {
                    var a = boxes[i];
                    var b = i + 1 < boxes.Length ? boxes[i + 1] : null;
                    a.X = left - a.Width / 2; a.Y = nextY + a.Height / 2; a.EnterX = -20; a.EnterY = 0;
                    if (b != null) { b.X = right + b.Width / 2; b.Y = nextY + b.Height / 2; b.EnterX = 20; b.EnterY = 0; }
                    nextY += Math.Max(a.Height, b?.Height ?? 0) + stack;
                }
                break;
            }
            case 3:
            {
                hero.X = hero.Y = 0;
                int split = Math.Min(main, secondary) + 1;
                double firstHeight = 0, lastHeight = 0;
                for (int i = 0; i < split; i++) firstHeight = Math.Max(firstHeight, boxes[i].Height);
                for (int i = split; i < boxes.Length; i++) lastHeight = Math.Max(lastHeight, boxes[i].Height);
                double firstY = hero.Y - (firstHeight + stack + lastHeight) / 2 + firstHeight / 2;
                double lastY = firstY + firstHeight / 2 + stack + lastHeight / 2;
                double Row(int a, int b, double y, double enter)
                {
                    double length = 0;
                    for (int i = a; i < b; i++) length += boxes[i].Width;
                    length += flow * (b - a - 1);
                    double x = -length / 2;
                    for (int i = a; i < b; i++)
                    {
                        var box = boxes[i]; box.X = x + box.Width / 2; box.Y = y; x += box.Width + flow; box.EnterX = enter; box.EnterY = 0;
                    }
                    return length;
                }
                double w1 = Row(0, split, firstY, 30), w2 = Row(split, boxes.Length, lastY, -30);
                double shift = Math.Max(w1, w2) * .12;
                for (int i = 0; i < boxes.Length; i++) boxes[i].X += i < split ? -shift : shift;
                break;
            }
            case 4:
            {
                bool onRight = main == boxes.Length - 1;
                double left = -width * .4, right = width * .4, y = -height * .34;
                void TextBlock(int a, int b, double besideLeft, double besideRight, double bottom)
                {
                    double leftEdge = y < bottom - .5 ? besideLeft : left, rightEdge = y < bottom - .5 ? besideRight : right;
                    double x = leftEdge, rowHeight = 0;
                    for (int i = a; i < b; i++)
                    {
                        var box = boxes[i];
                        if (x > leftEdge && x + box.Width > rightEdge)
                        {
                            y += rowHeight + stack;
                            leftEdge = y < bottom - .5 ? besideLeft : left;
                            rightEdge = y < bottom - .5 ? besideRight : right;
                            x = leftEdge; rowHeight = 0;
                        }
                        box.X = x + box.Width / 2; box.Y = y + box.Height / 2;
                        box.EnterX = onRight ? -25 : 25; box.EnterY = 0;
                        x += box.Width + flow; rowHeight = Math.Max(rowHeight, box.Height);
                    }
                    if (a < b) y += rowHeight;
                }
                TextBlock(0, main, left, right, double.NegativeInfinity);
                y += stack;
                double pillar = onRight ? right - hero.Width : left;
                hero.X = pillar + hero.Width / 2; hero.Y = y + hero.Height / 2;
                TextBlock(main + 1, boxes.Length, onRight ? left : pillar + hero.Width + flow,
                    onRight ? pillar - flow : right, y + hero.Height + stack);
                break;
            }
        }
    }
}
