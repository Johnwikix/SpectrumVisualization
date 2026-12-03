using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawOpenArcBrackets(ArtContext context)
    {
        var target = context.Target;
        var width = context.Width;
        var height = context.Height;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bx = width * 0.34;
        var by = height * 0.34;
        var arcR = radius * 0.17;
        var corners = new ArcSpan[] { new ArcSpan(-bx, -by, Math.PI, Math.PI * 1.5), new ArcSpan(bx, -by, -Math.PI / 2d, 0d), new ArcSpan(bx, by, 0d, Math.PI / 2d), new ArcSpan(-bx, by, Math.PI / 2d, Math.PI) };
        var items1 = corners;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double index = itemIndex1;
            var corner = items1[itemIndex1];
            target.Arc(corner.X, corner.Y, arcR, corner.Start, corner.End).Stroke(color: (int)(index % 2d != 0 ? secondary : primary), width: 3d, alpha: 0.6);
            target.Arc(corner.X, corner.Y, arcR * 0.72, corner.Start, corner.End).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
            target.MoveTo(corner.X - 5d, corner.Y).LineTo(corner.X + 5d, corner.Y).Stroke(color: (int)(primary), width: 1d, alpha: 0.5);
            target.MoveTo(corner.X, corner.Y - 5d).LineTo(corner.X, corner.Y + 5d).Stroke(color: (int)(primary), width: 1d, alpha: 0.5);
        }
        var dotAngle = seed % 8d * Math.Tau / 8d;
        target.Circle(Math.Cos(dotAngle) * radius * 0.5, Math.Sin(dotAngle) * radius * 0.5, radius * 0.02).Fill(color: (int)(secondary), alpha: 0.7);
    }

    private static void DrawDashedOrbits(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double ring = 0d; ring < 3d; ring += 1d)
        {
            var ringRadius = radius * (0.32 + ring * 0.18);
            var dashes = 12d + ring * 4d;
            var offset = seed * 0.13 + ring * 0.7;
            var span = Math.Tau / dashes * 0.55;
            for (double dash = 0d; dash < dashes; dash += 1d)
            {
                var start = offset + dash / dashes * Math.Tau;
                target.Arc(0d, 0d, ringRadius, start, start + span).Stroke(color: (int)(ring == 1d ? secondary : primary), width: ring == 1d ? 1d : 2d, alpha: 0.28 + ring * 0.06);
            }
        }
        var markerAngle = seed * 0.31;
        target.Circle(Math.Cos(markerAngle) * radius * 0.68, Math.Sin(markerAngle) * radius * 0.68, radius * 0.022).Fill(color: (int)(primary), alpha: 0.75);
        target.Circle(Math.Cos(markerAngle + Math.PI) * radius * 0.5, Math.Sin(markerAngle + Math.PI) * radius * 0.5, radius * 0.016).Fill(color: (int)(secondary), alpha: 0.6);
        target.Circle(0d, 0d, radius * 0.05).Stroke(color: (int)(primary), width: 1.5, alpha: 0.5);
    }

    private static void DrawOpenFragments(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double index = 0d; index < 5d; index += 1d)
        {
            var angle = index / 5d * Math.Tau + seed * 0.05;
            var distance = radius * (0.42 + (seed + index * 7d) % 30d / 100d);
            var cx = Math.Cos(angle) * distance;
            var cy = Math.Sin(angle) * distance * 0.8;
            var size = radius * (0.07 + (seed + index * 13d) % 20d / 200d);
            var rotation = seed * 0.11 + index * 0.9;
            var points = new double[][] { RotatePoint(-size, -size, rotation), RotatePoint(size, -size, rotation), RotatePoint(size, size, rotation), RotatePoint(-size, size, rotation) };
            target.MoveTo(cx + points[0][0], cy + points[0][1]);
            for (double point = 1d; point < (double)points.Length; point += 1d)
            {
                target.LineTo(cx + points[(int)(point)][0], cy + points[(int)(point)][1]);
            }
            target.Stroke(color: (int)(index % 2d != 0 ? secondary : primary), width: 2d, alpha: 0.5);
            if (index == seed % 5d)
            {
                target.Circle(cx, cy, size * 0.28).Fill(color: (int)(primary), alpha: 0.35);
            }
        }
    }

    private static void DrawHorizonBundles(ArtContext context)
    {
        var target = context.Target;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var bundles = new DriftLine[] { new DriftLine(-height * 0.28, 1d), new DriftLine(height * 0.3, -1d) };
        var items1 = bundles;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double bundleIndex = itemIndex1;
            var bundle = items1[itemIndex1];
            for (double line = 0d; line < 3d; line += 1d)
            {
                var y = bundle.BaseY + line * 10d * bundle.Drift;
                var breakAt = width * (((seed + line * 17d + bundleIndex * 31d) % 40d + 30d) / 100d - 0.5);
                var gapHalf = width * 0.045;
                target.MoveTo(-width * 0.4, y).LineTo(breakAt - gapHalf, y).Stroke(color: (int)(line == 1d ? secondary : primary), width: line == 1d ? 2d : 1d, alpha: 0.42 - line * 0.08);
                target.MoveTo(breakAt + gapHalf, y).LineTo(width * 0.4, y).Stroke(color: (int)(line == 1d ? secondary : primary), width: line == 1d ? 2d : 1d, alpha: 0.42 - line * 0.08);
            }
            target.MoveTo(-width * 0.42, bundle.BaseY).LineTo(-width * 0.42 + 6d, bundle.BaseY).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        }
        target.Rect(width * 0.36, -height * 0.28 - 3d, width * 0.04, 6d).Fill(color: (int)(secondary), alpha: 0.5);
    }

    private static void DrawSemiWreath(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var opening = seed % 4d * (Math.PI / 2d) + Math.PI / 8d;
        var span = Math.Tau * 0.75;
        var outer = radius * 0.58;
        var inner = radius * 0.5;
        target.Arc(0d, 0d, outer, opening, opening + span).Stroke(color: (int)(primary), width: 2.5, alpha: 0.55);
        target.Arc(0d, 0d, inner, opening, opening + span).Stroke(color: (int)(secondary), width: 1d, alpha: 0.3);
        var ticks = 18d;
        for (double index = 0d; index < ticks; index += 1d)
        {
            var angle = opening + index / ticks * span;
            target.MoveTo(Math.Cos(angle) * outer, Math.Sin(angle) * outer).LineTo(Math.Cos(angle) * (outer + radius * 0.05), Math.Sin(angle) * (outer + radius * 0.05)).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
            if (index % 6d == 0d)
            {
                target.Circle(Math.Cos(angle) * inner, Math.Sin(angle) * inner, radius * 0.016).Fill(color: (int)(secondary), alpha: 0.6);
            }
        }
    }

    private static void DrawSideRulers(ArtContext context)
    {
        var target = context.Target;
        var width = context.Width;
        var height = context.Height;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        foreach (var side in new double[] { -1d, 1d })
        {
            var x = side * width * 0.36;
            target.MoveTo(x, -height * 0.3).LineTo(x, height * 0.3).Stroke(color: (int)(primary), width: 1d, alpha: 0.35);
            for (double tick = 0d; tick < 12d; tick += 1d)
            {
                var y = -height * 0.3 + tick / 11d * height * 0.6;
                var length = tick % 4d == 0d ? 18d : 9d;
                target.MoveTo(x, y).LineTo(x - side * length, y).Stroke(color: (int)(tick % 4d == 0d ? secondary : primary), width: 1d, alpha: 0.45);
            }
            var accentY = -height * 0.3 + (seed + (side > 0d ? 5d : 0d)) % 11d / 11d * height * 0.6;
            target.Rect(side > 0d ? x : x - 4d, accentY - 4d, 4d, 8d).Fill(color: (int)(secondary), alpha: 0.6);
        }
    }

    private static void DrawDiagonalStream(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var angle = Math.PI / 4d + seed % 3d * (Math.PI / 12d);
        var dirX = Math.Cos(angle);
        var dirY = Math.Sin(angle);
        var normalX = -dirY;
        var normalY = dirX;
        for (double line = 0d; line < 7d; line += 1d)
        {
            var offset = (line - 3d) * radius * 0.16;
            var length = radius * (0.55 + (seed + line * 29d) % 40d / 100d);
            var cx = normalX * offset;
            var cy = normalY * offset;
            target.MoveTo(cx - dirX * length, cy - dirY * length).LineTo(cx + dirX * length * 0.6, cy + dirY * length * 0.6).Stroke(color: (int)(line == 3d ? secondary : primary), width: line == 3d ? 2d : 1d, alpha: 0.22 + line * 0.03);
        }
        var entryItems1 = new double[] { -radius * 0.16, radius * 0.16 };
        for (int index = 0; index < entryItems1.Length; index++)
        {
            var offset = entryItems1[index];
            var cx = normalX * offset + dirX * radius * 0.1;
            var cy = normalY * offset + dirY * radius * 0.1;
            var size = radius * 0.07;
            var points = new double[][] { RotatePoint(0d, -size, angle), RotatePoint(size, 0d, angle), RotatePoint(0d, size, angle), RotatePoint(-size, 0d, angle) };
            target.MoveTo(cx + points[0][0], cy + points[0][1]);
            for (double point = 1d; point < (double)points.Length; point += 1d)
            {
                target.LineTo(cx + points[(int)(point)][0], cy + points[(int)(point)][1]);
            }
            target.Stroke(color: (int)(primary), width: 1.5, alpha: 0.55);
            if (index == 0d)
            {
                target.Circle(cx, cy, size * 0.22).Fill(color: (int)(secondary), alpha: 0.55);
            }
        }
    }

    private static void DrawCornerPetalSpray(ArtContext context)
    {
        var target = context.Target;
        var width = context.Width;
        var height = context.Height;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var sign = seed % 2d == 0d ? 1d : -1d;
        var corners = new BasePoint[] { new BasePoint(-sign * width * 0.28, -height * 0.26, Math.Atan2(1d, sign)), new BasePoint(sign * width * 0.28, height * 0.26, Math.Atan2(-1d, -sign)) };
        var items1 = corners;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double cornerIndex = itemIndex1;
            var corner = items1[itemIndex1];
            for (double petal = 0d; petal < 5d; petal += 1d)
            {
                var spread = (petal - 2d) * 0.3;
                var angle = corner.Base + spread;
                var length = radius * (0.3 - Math.Abs(petal - 2d) * 0.045);
                var endX = corner.X + Math.Cos(angle) * length;
                var endY = corner.Y + Math.Sin(angle) * length;
                var ctrlX = corner.X + Math.Cos(angle + 0.35) * length * 0.55;
                var ctrlY = corner.Y + Math.Sin(angle + 0.35) * length * 0.55;
                target.MoveTo(corner.X, corner.Y).Quadratic(ctrlX, ctrlY, endX, endY).Stroke(color: (int)(petal == 2d ? secondary : primary), width: petal == 2d ? 2d : 1d, alpha: 0.4);
            }
            if (cornerIndex == 0d)
            {
                target.Circle(corner.X, corner.Y, radius * 0.02).Fill(color: (int)(primary), alpha: 0.6);
            }
        }
    }

    private static void DrawDottedWindows(ArtContext context)
    {
        var target = context.Target;
        var width = context.Width;
        var height = context.Height;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var columns = 7d;
        var rows = 5d;
        for (double row = 0d; row < rows; row += 1d)
        {
            for (double column = 0d; column < columns; column += 1d)
            {
                if ((row * columns + column + seed) % 5d == 0d)
                {
                    continue;
                }
                var x = (column - (columns - 1d) / 2d) * width * 0.11;
                var y = (row - (rows - 1d) / 2d) * height * 0.14;
                target.Circle(x, y, 1.5).Fill(color: (int)(primary), alpha: 0.35);
            }
        }
        var arm = radius * 0.1;
        for (double window = 0d; window < 3d; window += 1d)
        {
            var cellX = ((seed + window * 2d) % columns - (columns - 1d) / 2d) * width * 0.11;
            var cellY = ((seed + window * 3d + 1d) % rows - (rows - 1d) / 2d) * height * 0.14;
            var flipX = (seed + window) % 2d == 0d ? 1d : -1d;
            var flipY = (seed + window * 2d) % 2d == 0d ? 1d : -1d;
            target.MoveTo(cellX + flipX * arm, cellY).LineTo(cellX, cellY).LineTo(cellX, cellY + flipY * arm).Stroke(color: (int)(secondary), width: 2d, alpha: 0.6);
        }
    }

    private static void DrawOpenRadar(ArtContext context)
    {
        var target = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var span = Math.Tau * 0.56;
        for (double ring = 0d; ring < 3d; ring += 1d)
        {
            var ringRadius = radius * (0.3 + ring * 0.18);
            var start = seed * 0.1 + ring * 0.9;
            target.Arc(0d, 0d, ringRadius, start, start + span).Stroke(color: (int)(ring == 1d ? secondary : primary), width: ring == 1d ? 2d : 1d, alpha: 0.35 + ring * 0.06);
        }
        var sweep = seed * 0.07;
        target.MoveTo(0d, 0d).LineTo(Math.Cos(sweep) * radius * 0.66, Math.Sin(sweep) * radius * 0.66).Stroke(color: (int)(primary), width: 1.5, alpha: 0.5);
        var lockAngle = sweep + 0.8;
        var lockX = Math.Cos(lockAngle) * radius * 0.48;
        var lockY = Math.Sin(lockAngle) * radius * 0.48;
        var tick = radius * 0.04;
        target.MoveTo(lockX - tick * 2d, lockY - tick).LineTo(lockX - tick * 2d, lockY - tick * 2d).LineTo(lockX - tick, lockY - tick * 2d).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.7);
        target.MoveTo(lockX + tick * 2d, lockY + tick).LineTo(lockX + tick * 2d, lockY + tick * 2d).LineTo(lockX + tick, lockY + tick * 2d).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.7);
        target.Circle(0d, 0d, radius * 0.018).Fill(color: (int)(primary), alpha: 0.8);
        target.Circle(lockX, lockY, radius * 0.014).Fill(color: (int)(secondary), alpha: 0.7);
    }

    private static void DrawBrushStrokes(ArtContext context)
    {
        var target = context.Target;
        var width = context.Width;
        var height = context.Height;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        for (double stroke = 0d; stroke < 4d; stroke += 1d)
        {
            var horizontal = stroke % 2d == 0d;
            var along = ((seed + stroke * 23d) % 50d / 100d - 0.25) * (horizontal ? width : height);
            var across = ((seed + stroke * 41d) % 60d / 100d - 0.3) * (horizontal ? height : width);
            var length = radius * (0.3 + (seed + stroke * 7d) % 25d / 100d);
            var x1 = horizontal ? along - length : across;
            var y1 = horizontal ? across : along - length;
            var x2 = horizontal ? along + length : across;
            var y2 = horizontal ? across : along + length;
            target.MoveTo(x1, y1).LineTo(x2, y2).Stroke(color: (int)(stroke == 1d ? secondary : primary), width: radius * 0.04, alpha: 0.22);
            target.MoveTo(x1, y1 + (horizontal ? radius * 0.035 : 0d)).LineTo(horizontal ? x2 * 0.6 : x2, horizontal ? y2 + radius * 0.035 : y2 * 0.6).Stroke(color: (int)(primary), width: radius * 0.012, alpha: 0.45);
        }
        var size = radius * 0.05;
        var anchorX = width * 0.3;
        var anchorY = -height * 0.3;
        target.MoveTo(anchorX - size, anchorY - size).LineTo(anchorX + size, anchorY - size).LineTo(anchorX + size, anchorY + size).Stroke(color: (int)(secondary), width: 1.5, alpha: 0.6);
        target.Rect(-anchorX - size / 2d, -anchorY - size / 2d, size, size).Fill(color: (int)(primary), alpha: 0.4);
    }

    private static void DrawStitchCorners(ArtContext context)
    {
        var target = context.Target;
        var width = context.Width;
        var height = context.Height;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var arm = radius * 0.18;
        var dash = radius * 0.03;
        var corners = new TurnCorner[] { new TurnCorner(-width * 0.39, -height * 0.36, 1d, 1d), new TurnCorner(width * 0.39, -height * 0.36, -1d, 1d), new TurnCorner(width * 0.39, height * 0.36, -1d, -1d), new TurnCorner(-width * 0.39, height * 0.36, 1d, -1d) };
        var items1 = corners;
        for (int itemIndex1 = 0; itemIndex1 < items1.Length; itemIndex1++)
        {
            double index = itemIndex1;
            var corner = items1[itemIndex1];
            for (double offset = 0d; offset + dash <= arm; offset += dash * 2d)
            {
                target.MoveTo(corner.X + corner.Sx * offset, corner.Y).LineTo(corner.X + corner.Sx * (offset + dash), corner.Y).Stroke(color: (int)(index % 2d != 0 ? secondary : primary), width: 2d, alpha: 0.5);
                target.MoveTo(corner.X, corner.Y + corner.Sy * offset).LineTo(corner.X, corner.Y + corner.Sy * (offset + dash)).Stroke(color: (int)(index % 2d != 0 ? secondary : primary), width: 2d, alpha: 0.5);
            }
        }
        var crossArm = radius * 0.09;
        for (double offset = -crossArm; offset + dash * 0.6 <= crossArm; offset += dash * 1.2)
        {
            target.MoveTo(offset, 0d).LineTo(offset + dash * 0.6, 0d).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
            target.MoveTo(0d, offset).LineTo(0d, offset + dash * 0.6).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        }
        target.Circle(0d, 0d, radius * 0.012).Fill(color: (int)(secondary), alpha: 0.7);
        var accentCorner = corners[(int)(seed % (double)corners.Length)];
        target.Circle(accentCorner.X + accentCorner.Sx * arm, accentCorner.Y, radius * 0.014).Fill(color: (int)(primary), alpha: 0.6);
    }
}
