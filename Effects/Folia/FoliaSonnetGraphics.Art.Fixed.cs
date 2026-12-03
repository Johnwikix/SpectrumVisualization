using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawClassicBlocks(FixedContext context)
    {
        var geo = context.Geo;
        var r = context.Radius;
        var primary = context.Primary;
        geo.Rect(-r * 0.4, -r * 0.2, r * 0.6, r * 0.15).Fill(color: (int)(primary), alpha: 0.7);
        geo.Rect(-r * 0.1, r * 0.1, r * 0.5, r * 0.3).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        AddHatch(context, -r * 0.3, -r * 0.4, r * 0.4, r * 0.25);
    }

    private static void DrawTwinPillars(FixedContext context)
    {
        var geo = context.Geo;
        var r = context.Radius;
        var primary = context.Primary;
        var accent = context.Accent;
        geo.Rect(-r * 0.34, -r * 0.28, r * 0.12, r * 0.56).Fill(color: (int)(accent), alpha: 0.65);
        geo.Rect(-r * 0.34 + r * 0.035, -r * 0.28 + r * 0.035, r * 0.05, r * 0.49).Fill(color: (int)(primary), alpha: 0.35);
        geo.Rect(r * 0.06, -r * 0.34, r * 0.28, r * 0.68).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        geo.Rect(r * 0.06 + r * 0.04, -r * 0.34 + r * 0.04, r * 0.2, r * 0.6).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        AddHatch(context, -r * 0.14, -r * 0.2, r * 0.12, r * 0.4, 5d);
    }

    private static void DrawDiscRing(FixedContext context)
    {
        var geo = context.Geo;
        var r = context.Radius;
        var primary = context.Primary;
        var accent = context.Accent;
        geo.Circle(-r * 0.2, r * 0.12, r * 0.15).Fill(color: (int)(accent), alpha: 0.7);
        geo.Circle(-r * 0.2, r * 0.12, r * 0.06).Fill(color: (int)(primary), alpha: 0.5);
        geo.Circle(r * 0.14, -r * 0.06, r * 0.3).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        geo.Circle(r * 0.14, -r * 0.06, r * 0.22).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        AddHatch(context, r * 0.02, -r * 0.14, r * 0.24, r * 0.16, 5d);
    }

    private static void DrawDiamondPair(FixedContext context)
    {
        var geo = context.Geo;
        var r = context.Radius;
        var primary = context.Primary;
        var accent = context.Accent;
        var seed = context.Seed;
        var direction = seed % 2d == 0d ? 1d : -1d;
        var dr = r * 0.3;
        var cx = -r * 0.08 * direction;
        geo.MoveTo(cx, -dr).LineTo(cx + dr, 0d).LineTo(cx, dr).LineTo(cx - dr, 0d).LineTo(cx, -dr).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        geo.MoveTo(cx, -dr * 0.7).LineTo(cx + dr * 0.7, 0d).LineTo(cx, dr * 0.7).LineTo(cx - dr * 0.7, 0d).LineTo(cx, -dr * 0.7).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        var sr = r * 0.11;
        var sx = r * 0.3 * direction;
        var sy = -r * 0.2;
        geo.MoveTo(sx, sy - sr).LineTo(sx + sr, sy).LineTo(sx, sy + sr).LineTo(sx - sr, sy).LineTo(sx, sy - sr).Fill(color: (int)(accent), alpha: 0.7);
        AddHatch(context, sx - sr * 0.8, r * 0.16, sr * 1.6, sr * 1.2, 4d);
    }

    private static void DrawStripeStack(FixedContext context)
    {
        var geo = context.Geo;
        var r = context.Radius;
        var primary = context.Primary;
        var accent = context.Accent;
        var seed = context.Seed;
        var direction = seed % 2d == 0d ? 1d : -1d;
        geo.Rect(-r * 0.36 * direction - r * 0.2, -r * 0.26, r * 0.56, r * 0.09).Fill(color: (int)(accent), alpha: 0.7);
        geo.Rect(-r * 0.28, -r * 0.06, r * 0.56, r * 0.16).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        geo.Rect(-r * 0.2 * direction, r * 0.2, r * 0.4, r * 0.045).Fill(color: (int)(primary), alpha: 0.5);
        AddHatch(context, r * 0.26 * direction, -r * 0.3, r * 0.12, r * 0.6, 5d);
    }

    private static void DrawCornerEls(FixedContext context)
    {
        var geo = context.Geo;
        var r = context.Radius;
        var primary = context.Primary;
        var accent = context.Accent;
        var seed = context.Seed;
        var direction = seed % 2d == 0d ? 1d : -1d;
        var arm = r * 0.24;
        var thick = r * 0.07;
        var x1 = -r * 0.3 * direction;
        var y1 = -r * 0.24;
        geo.Rect(x1 - (direction < 0d ? arm : 0d), y1, arm, thick).Fill(color: (int)(accent), alpha: 0.7);
        geo.Rect(direction < 0d ? x1 - arm : x1, y1, thick, arm).Fill(color: (int)(accent), alpha: 0.7);
        var x2 = r * 0.3 * direction;
        var y2 = r * 0.24;
        geo.Rect(direction < 0d ? x2 : x2 - arm, y2 - thick, arm, thick).Fill(color: (int)(primary), alpha: 0.55);
        geo.Rect(direction < 0d ? x2 + arm - thick : x2 - thick, y2 - arm, thick, arm).Fill(color: (int)(primary), alpha: 0.55);
        geo.Rect(-r * 0.13, -r * 0.13, r * 0.26, r * 0.26).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        AddHatch(context, -r * 0.09 * direction, r * 0.02, r * 0.16, r * 0.1, 4d);
    }

    private static void DrawTwinWedges(FixedContext context)
    {
        var geo = context.Geo;
        var r = context.Radius;
        var primary = context.Primary;
        var accent = context.Accent;
        var seed = context.Seed;
        var direction = seed % 2d == 0d ? 1d : -1d;
        var wx = -r * 0.14 * direction;
        geo.MoveTo(wx, -r * 0.3).LineTo(wx + r * 0.24, r * 0.02).LineTo(wx - r * 0.24, r * 0.02).LineTo(wx, -r * 0.3).Fill(color: (int)(accent), alpha: 0.6);
        var hx = r * 0.16 * direction;
        geo.MoveTo(hx, r * 0.3).LineTo(hx + r * 0.24, -r * 0.02).LineTo(hx - r * 0.24, -r * 0.02).LineTo(hx, r * 0.3).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        geo.MoveTo(hx, r * 0.2).LineTo(hx + r * 0.15, 0d).LineTo(hx - r * 0.15, 0d).LineTo(hx, r * 0.2).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        AddHatch(context, -r * 0.3 * direction - r * 0.05, r * 0.1, r * 0.2, r * 0.18, 5d);
    }

    private static void DrawCrossRing(FixedContext context)
    {
        var geo = context.Geo;
        var r = context.Radius;
        var primary = context.Primary;
        var accent = context.Accent;
        var seed = context.Seed;
        var cx = (seed % 3d - 1d) * r * 0.08;
        var arm = r * 0.17;
        var thick = r * 0.075;
        geo.Rect(cx - arm, -thick / 2d, arm * 2d, thick).Fill(color: (int)(accent), alpha: 0.7);
        geo.Rect(cx - thick / 2d, -arm, thick, arm * 2d).Fill(color: (int)(accent), alpha: 0.7);
        geo.Circle(cx, 0d, r * 0.3).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        geo.Circle(cx, 0d, r * 0.36).Stroke(color: (int)(primary), width: 1d, alpha: 0.25);
        AddHatch(context, cx + r * 0.18, r * 0.14, r * 0.16, r * 0.16, 4d);
    }
}
