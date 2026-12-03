using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawClassicCross(HudContext context)
    {
        var target = context.Target;
        var hw = context.Hw;
        var hh = context.Hh;
        var marginX = context.MarginX;
        var marginY = context.MarginY;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var size = 4d;
        DrawCross(target, -hw + marginX, -hh + marginY, size, primary, 0.4);
        DrawCross(target, hw - marginX, -hh + marginY, size, primary, 0.4);
        DrawCross(target, -hw + marginX, hh - marginY, size, primary, 0.4);
        DrawCross(target, hw - marginX, hh - marginY, size, primary, 0.4);
        for (double i = 0d; i < 8d; i += 1d)
        {
            DrawCross(target, -hw + marginX, -hh + marginY + i * 20d + 30d, 3d, primary, 0.3);
        }
        var barY = hh - marginY - 10d;
        target.MoveTo(-hw + marginX + 20d, barY).LineTo(hw - marginX - 20d, barY).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        DrawCross(target, -hw + marginX + 10d, barY, 3d, primary, 0.5);
        DrawCross(target, -hw + marginX + 30d, barY, 3d, primary, 0.5);
        DrawCross(target, hw - marginX - 10d, barY, 3d, primary, 0.5);
        target.Circle(0d, barY, 2d).Fill(color: (int)(secondary), alpha: 0.8);
    }

    private static void DrawCornerBrackets(HudContext context)
    {
        var target = context.Target;
        var hw = context.Hw;
        var hh = context.Hh;
        var marginX = context.MarginX;
        var marginY = context.MarginY;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var seed = context.Seed;
        var arm = Math.Min(hw, hh) * 0.08;
        var inset = 6d;
        var corners = new double[][] { new double[] { -hw + marginX, -hh + marginY, 1d, 1d }, new double[] { hw - marginX, -hh + marginY, -1d, 1d }, new double[] { -hw + marginX, hh - marginY, 1d, -1d }, new double[] { hw - marginX, hh - marginY, -1d, -1d } };
        var items1 = corners;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double index = itemIndex1;
            var cx = items1[itemIndex1][0];
            var cy = items1[itemIndex1][1];
            var sx = items1[itemIndex1][2];
            var sy = items1[itemIndex1][3];
            target.MoveTo(cx + sx * arm, cy).LineTo(cx, cy).LineTo(cx, cy + sy * arm).Stroke(color: (int)(primary), width: 2d, alpha: 0.55);
            target.MoveTo(cx + sx * (arm + inset), cy + sy * inset).LineTo(cx + sx * inset, cy + sy * inset).LineTo(cx + sx * inset, cy + sy * (arm + inset)).Stroke(color: (int)(primary), width: 1d, alpha: 0.25);
            if (index % 2d == 0d)
            {
                target.Rect(cx + sx * arm * 0.4 - 2d, cy + sy * arm * 0.4 - 2d, 4d, 4d).Fill(color: (int)(secondary), alpha: 0.6);
            }
        }
        var rulerY = hh - marginY + inset;
        target.MoveTo(-hw + marginX + arm + 12d, rulerY).LineTo(hw - marginX - arm - 12d, rulerY).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        var ticks = 24d;
        var span = (hw - marginX - arm - 12d) * 2d;
        for (double i = 0d; i <= ticks; i += 1d)
        {
            var x = -hw + marginX + arm + 12d + span * i / ticks;
            var longNeedle = i % 6d == 0d;
            target.MoveTo(x, rulerY).LineTo(x, rulerY - (longNeedle ? 8d : 4d)).Stroke(color: (int)(longNeedle ? secondary : primary), width: 1d, alpha: longNeedle ? 0.55 : 0.3);
        }
        for (double i = 0d; i < 5d; i += 1d)
        {
            var y = -hh + marginY + arm + 14d + i * ((hh - marginY - arm - 14d) * 2d) / 5d;
            target.Circle(-hw + marginX - 4d, y, 1.5).Fill(color: (int)(primary), alpha: 0.35);
            target.Circle(hw - marginX + 4d, y + seed % 7d, 1.5).Fill(color: (int)(primary), alpha: 0.35);
        }
    }

    private static void DrawMarqueeStrips(HudContext context)
    {
        var target = context.Target;
        var hw = context.Hw;
        var hh = context.Hh;
        var marginX = context.MarginX;
        var marginY = context.MarginY;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var left = -hw + marginX;
        var right = hw - marginX;
        var items1 = new double[] { -1d, 1d };
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            var direction = items1[itemIndex1];
            var stripY = hh - marginY;
            var y = direction * stripY;
            target.MoveTo(left, y).LineTo(right, y).Stroke(color: (int)(primary), width: 2d, alpha: 0.45);
            target.MoveTo(left, y + direction * 6d).LineTo(right, y + direction * 6d).Stroke(color: (int)(primary), width: 1d, alpha: 0.2);
            target.Rect(left, y - 3d, 14d, 6d).Fill(color: (int)(secondary), alpha: 0.55);
            target.Rect(right - 14d, y - 3d, 14d, 6d).Fill(color: (int)(secondary), alpha: 0.55);
            var ticks = 18d;
            for (double i = 1d; i < ticks; i += 1d)
            {
                var x = left + (right - left) * i / ticks;
                if (i % 3d == 0d)
                {
                    target.MoveTo(x, y).LineTo(x, y + direction * 6d).Stroke(color: (int)(primary), width: 1d, alpha: 0.35);
                }
            }
        }
        DrawCross(target, 0d, -hh + marginY, 4d, primary, 0.5);
        target.MoveTo(-6d, hh - marginY - 14d).LineTo(0d, hh - marginY - 8d).LineTo(6d, hh - marginY - 14d).Stroke(color: (int)(secondary), width: 1d, alpha: 0.6);
    }

    private static void DrawDiagonalCorners(HudContext context)
    {
        var target = context.Target;
        var hw = context.Hw;
        var hh = context.Hh;
        var marginX = context.MarginX;
        var marginY = context.MarginY;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var corner = Math.Min(hw, hh) * 0.12;
        var corners = new double[][] { new double[] { -hw + marginX, -hh + marginY, 1d, 1d }, new double[] { hw - marginX, -hh + marginY, -1d, 1d }, new double[] { -hw + marginX, hh - marginY, 1d, -1d }, new double[] { hw - marginX, hh - marginY, -1d, -1d } };
        var items1 = corners;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double index = itemIndex1;
            var cx = items1[itemIndex1][0];
            var cy = items1[itemIndex1][1];
            var sx = items1[itemIndex1][2];
            var sy = items1[itemIndex1][3];
            target.MoveTo(cx + sx * corner, cy).LineTo(cx, cy).LineTo(cx, cy + sy * corner).LineTo(cx + sx * corner, cy).Stroke(color: (int)(primary), width: 1.5, alpha: 0.5);
            target.MoveTo(cx + sx * corner * 0.55, cy).LineTo(cx, cy + sy * corner * 0.55).Stroke(color: (int)(index % 2d == 0d ? secondary : primary), width: 1d, alpha: 0.4);
            target.MoveTo(cx + sx * corner * 0.3, cy).LineTo(cx, cy + sy * corner * 0.3).Stroke(color: (int)(primary), width: 1d, alpha: 0.25);
        }
        var barY = hh - marginY - 12d;
        target.MoveTo(-hw + marginX + corner + 10d, barY).LineTo(hw - marginX - corner - 10d, barY).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        for (double i = 0d; i < 5d; i += 1d)
        {
            var x = -hw + marginX + corner + 30d + i * 26d;
            var s = i == 2d ? 5d : 3d;
            target.MoveTo(x, barY - s).LineTo(x + s, barY).LineTo(x, barY + s).LineTo(x - s, barY).LineTo(x, barY - s).Stroke(color: (int)(i == 2d ? secondary : primary), width: 1d, alpha: 0.55);
        }
    }

    private static void DrawDottedColumns(HudContext context)
    {
        var target = context.Target;
        var hw = context.Hw;
        var hh = context.Hh;
        var marginX = context.MarginX;
        var marginY = context.MarginY;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var rows = 14d;
        for (double i = 0d; i < rows; i += 1d)
        {
            var y = -hh + marginY + 10d + i * ((hh - marginY - 10d) * 2d) / (rows - 1d);
            var strong = i % 4d == 0d;
            target.Circle(-hw + marginX, y, strong ? 2.4 : 1.4).Fill(color: (int)(strong ? secondary : primary), alpha: strong ? 0.6 : 0.3);
            target.Circle(hw - marginX, y, strong ? 2.4 : 1.4).Fill(color: (int)(strong ? secondary : primary), alpha: strong ? 0.6 : 0.3);
        }
        target.MoveTo(-18d, 0d).LineTo(18d, 0d).Stroke(color: (int)(primary), width: 1d, alpha: 0.22);
        target.MoveTo(0d, -18d).LineTo(0d, 18d).Stroke(color: (int)(primary), width: 1d, alpha: 0.22);
        target.Circle(0d, 0d, 6d).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        var barY = hh - marginY - 8d;
        target.MoveTo(-hw + marginX + 16d, barY).LineTo(hw - marginX - 16d, barY).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        DrawCross(target, -hw + marginX + 8d, barY, 3d, primary, 0.5);
        DrawCross(target, hw - marginX - 8d, barY, 3d, primary, 0.5);
    }

    private static void DrawDoubleFrame(HudContext context)
    {
        var target = context.Target;
        var hw = context.Hw;
        var hh = context.Hh;
        var marginX = context.MarginX;
        var marginY = context.MarginY;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var left = -hw + marginX;
        var right = hw - marginX;
        var top = -hh + marginY;
        var bottom = hh - marginY;
        var gapX = (right - left) * 0.18;
        var gapY = (bottom - top) * 0.22;
        var cx = (left + right) / 2d;
        var cy = (top + bottom) / 2d;
        target.MoveTo(left, top).LineTo(cx - gapX / 2d, top).Stroke(color: (int)(primary), width: 2d, alpha: 0.45);
        target.MoveTo(cx + gapX / 2d, top).LineTo(right, top).Stroke(color: (int)(primary), width: 2d, alpha: 0.45);
        target.MoveTo(left, bottom).LineTo(cx - gapX / 2d, bottom).Stroke(color: (int)(primary), width: 2d, alpha: 0.45);
        target.MoveTo(cx + gapX / 2d, bottom).LineTo(right, bottom).Stroke(color: (int)(primary), width: 2d, alpha: 0.45);
        target.MoveTo(left, top).LineTo(left, cy - gapY / 2d).Stroke(color: (int)(primary), width: 2d, alpha: 0.45);
        target.MoveTo(left, cy + gapY / 2d).LineTo(left, bottom).Stroke(color: (int)(primary), width: 2d, alpha: 0.45);
        target.MoveTo(right, top).LineTo(right, cy - gapY / 2d).Stroke(color: (int)(primary), width: 2d, alpha: 0.45);
        target.MoveTo(right, cy + gapY / 2d).LineTo(right, bottom).Stroke(color: (int)(primary), width: 2d, alpha: 0.45);
        var inset = 7d;
        target.Rect(left + inset, top + inset, right - left - inset * 2d, bottom - top - inset * 2d).Stroke(color: (int)(primary), width: 1d, alpha: 0.18);
        var items1 = new double[][] { new double[] { left, top }, new double[] { right, top }, new double[] { left, bottom }, new double[] { right, bottom } };
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double index = itemIndex1;
            var x = items1[itemIndex1][0];
            var y = items1[itemIndex1][1];
            target.Rect(x - 3d, y - 3d, 6d, 6d).Fill(color: (int)(index % 2d == 0d ? secondary : primary), alpha: 0.6);
        }
        target.MoveTo(cx - 5d, top).LineTo(cx + 5d, top).Stroke(color: (int)(secondary), width: 3d, alpha: 0.5);
        target.MoveTo(cx - 5d, bottom).LineTo(cx + 5d, bottom).Stroke(color: (int)(secondary), width: 3d, alpha: 0.5);
    }

    private static void DrawRulerFrame(HudContext context)
    {
        var target = context.Target;
        var hw = context.Hw;
        var hh = context.Hh;
        var marginX = context.MarginX;
        var marginY = context.MarginY;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var left = -hw + marginX;
        var right = hw - marginX;
        var top = -hh + marginY;
        var bottom = hh - marginY;
        var xTicks = 32d;
        var yTicks = 18d;
        for (double i = 0d; i <= xTicks; i += 1d)
        {
            var x = left + (right - left) * i / xTicks;
            var major = i % 8d == 0d;
            var mid = i % 4d == 0d;
            var len = major ? 12d : mid ? 7d : 4d;
            var color = major ? secondary : primary;
            target.MoveTo(x, top).LineTo(x, top + len).Stroke(color: (int)(color), width: 1d, alpha: major ? 0.55 : 0.32);
            target.MoveTo(x, bottom).LineTo(x, bottom - len).Stroke(color: (int)(color), width: 1d, alpha: major ? 0.55 : 0.32);
        }
        for (double i = 0d; i <= yTicks; i += 1d)
        {
            var y = top + (bottom - top) * i / yTicks;
            var major = i % 6d == 0d;
            var len = major ? 12d : i % 3d == 0d ? 7d : 4d;
            var color = major ? secondary : primary;
            target.MoveTo(left, y).LineTo(left + len, y).Stroke(color: (int)(color), width: 1d, alpha: major ? 0.55 : 0.32);
            target.MoveTo(right, y).LineTo(right - len, y).Stroke(color: (int)(color), width: 1d, alpha: major ? 0.55 : 0.32);
        }
        target.Circle(0d, 0d, 10d).Stroke(color: (int)(primary), width: 1d, alpha: 0.25);
        target.Circle(0d, 0d, 3d).Fill(color: (int)(secondary), alpha: 0.4);
    }

    private static void DrawArcGauge(HudContext context)
    {
        var target = context.Target;
        var hw = context.Hw;
        var hh = context.Hh;
        var marginX = context.MarginX;
        var marginY = context.MarginY;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var seed = context.Seed;
        var arcR = Math.Min(hw, hh) * 0.11;
        var corners = new double[][] { new double[] { -hw + marginX, -hh + marginY, 0d, Math.PI / 2d }, new double[] { hw - marginX, -hh + marginY, Math.PI / 2d, Math.PI }, new double[] { hw - marginX, hh - marginY, Math.PI, Math.PI * 1.5 }, new double[] { -hw + marginX, hh - marginY, Math.PI * 1.5, Math.PI * 2d } };
        Shape arcFrom(double cx, double cy, double r, double start, double end) => target.MoveTo(cx + Math.Cos(start) * r, cy + Math.Sin(start) * r).Arc(cx, cy, r, start, end);
        var items1 = corners;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double index = itemIndex1;
            var cx = items1[itemIndex1][0];
            var cy = items1[itemIndex1][1];
            var start = items1[itemIndex1][2];
            var end = items1[itemIndex1][3];
            arcFrom(cx, cy, arcR, start, end).Stroke(color: (int)(primary), width: 2d, alpha: 0.5);
            arcFrom(cx, cy, arcR * 0.72, start, end).Stroke(color: (int)(primary), width: 1d, alpha: 0.25);
            var mid = (start + end) / 2d;
            target.Circle(cx + Math.Cos(mid) * arcR, cy + Math.Sin(mid) * arcR, 2d).Fill(color: (int)(index % 2d == 0d ? secondary : primary), alpha: 0.6);
        }
        target.Circle(0d, -hh + marginY, 2d).Fill(color: (int)(primary), alpha: 0.45);
        target.Circle(-hw + marginX, 0d, 2d).Fill(color: (int)(primary), alpha: 0.45);
        target.Circle(hw - marginX, 0d, 2d).Fill(color: (int)(primary), alpha: 0.45);
        var gaugeY = hh - marginY + arcR * 0.4;
        var gaugeR = Math.Min(hw, hh) * 0.16;
        arcFrom(0d, gaugeY, gaugeR, Math.PI, Math.PI * 2d).Stroke(color: (int)(primary), width: 1.5, alpha: 0.4);
        for (double i = 0d; i <= 8d; i += 1d)
        {
            var angle = Math.PI + i / 8d * Math.PI;
            target.MoveTo(Math.Cos(angle) * (gaugeR - 5d), gaugeY + Math.Sin(angle) * (gaugeR - 5d)).LineTo(Math.Cos(angle) * gaugeR, gaugeY + Math.Sin(angle) * gaugeR).Stroke(color: (int)(i % 4d == 0d ? secondary : primary), width: 1d, alpha: 0.45);
        }
        var needle = Math.PI + seed % 100d / 100d * Math.PI;
        target.MoveTo(0d, gaugeY).LineTo(Math.Cos(needle) * (gaugeR - 8d), gaugeY + Math.Sin(needle) * (gaugeR - 8d)).Stroke(color: (int)(secondary), width: 2d, alpha: 0.6);
        target.Circle(0d, gaugeY, 2.5).Fill(color: (int)(primary), alpha: 0.7);
    }
}
