using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private static void DrawLegacy0(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var primary = context.Primary;
        geo.Circle(0d, 0d, radius * 0.6).Stroke(color: (int)(primary), width: 6d, alpha: 0.8);
        geo.Circle(0d, 0d, radius * 0.58).Stroke(color: (int)(primary), width: 2d, alpha: 0.4);
        for (double i = 0d; i < 32d; i++)
        {
            var angle = i / 32d * Math.PI * 2d;
            var r1 = radius * (0.3 + i % 3d * 0.05);
            var r2 = radius * 0.55;
            geo.MoveTo(Math.Cos(angle) * r1, Math.Sin(angle) * r1).LineTo(Math.Cos(angle) * r2, Math.Sin(angle) * r2).Stroke(color: (int)(primary), width: 1d, alpha: 0.2 + i % 2d * 0.1);
        }
    }

    private static void DrawLegacy1(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var primary = context.Primary;
        var r = radius * 0.7;
        geo.MoveTo(0d, -r).LineTo(r, 0d).LineTo(0d, r).LineTo(-r, 0d).LineTo(0d, -r).Stroke(color: (int)(primary), width: 6d, alpha: 0.8);
        geo.MoveTo(0d, -r * 0.96).LineTo(r * 0.96, 0d).LineTo(0d, r * 0.96).LineTo(-r * 0.96, 0d).LineTo(0d, -r * 0.96).Stroke(color: (int)(primary), width: 2d, alpha: 0.4);
        geo.MoveTo(0d, -r * 0.4).LineTo(r * 0.4, 0d).LineTo(0d, r * 0.4).LineTo(-r * 0.4, 0d).LineTo(0d, -r * 0.4).Stroke(color: (int)(primary), width: 1d, alpha: 0.6);
        geo.MoveTo(-r, 0d).LineTo(r, 0d).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        geo.MoveTo(0d, -r).LineTo(0d, r).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
    }

    private static void DrawLegacy2(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var primary = context.Primary;
        void drawHex(double x, double y, double r, double w, double a)
        {
            geo.MoveTo(x + r * Math.Sin(0d), y - r * Math.Cos(0d));
            for (double j = 1d; j <= 6d; j++)
            {
                geo.LineTo(x + r * Math.Sin(j * Math.PI / 3d), y - r * Math.Cos(j * Math.PI / 3d));
            }
            geo.Stroke(color: (int)(primary), width: w, alpha: a);
        }
        drawHex(0d, 0d, radius * 0.6, 6d, 0.8);
        drawHex(0d, 0d, radius * 0.57, 2d, 0.4);
        drawHex(0d, 0d, radius * 0.25, 1d, 0.5);
        for (double j = 0d; j < 6d; j++)
        {
            var angle = j * Math.PI / 3d - Math.PI / 6d;
            geo.MoveTo(Math.Cos(angle) * radius * 0.25, Math.Sin(angle) * radius * 0.25).LineTo(Math.Cos(angle) * radius * 0.57, Math.Sin(angle) * radius * 0.57).Stroke(color: (int)(primary), width: 2d, alpha: 0.4);
        }
    }

    private static void DrawLegacy3(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var molVariant = MoleculeVariant(seed);
        if (molVariant == 0d)
        {
            var hexR = radius * 0.22;
            void drawBenzene(double cx, double cy, double scale, double rotationOffset = 0d)
            {
                var r = hexR * scale;
                geo.MoveTo(cx + r * Math.Sin(rotationOffset), cy - r * Math.Cos(rotationOffset));
                for (double j = 1d; j <= 6d; j++)
                {
                    geo.LineTo(cx + r * Math.Sin(j * Math.PI / 3d + rotationOffset), cy - r * Math.Cos(j * Math.PI / 3d + rotationOffset));
                }
                geo.Stroke(color: (int)(primary), width: 3d, alpha: 0.8);
                for (double j = 0d; j < 6d; j += 2d)
                {
                    var innerR = r * 0.82;
                    geo.MoveTo(cx + innerR * Math.Sin(j * Math.PI / 3d + rotationOffset), cy - innerR * Math.Cos(j * Math.PI / 3d + rotationOffset)).LineTo(cx + innerR * Math.Sin((j + 1d) * Math.PI / 3d + rotationOffset), cy - innerR * Math.Cos((j + 1d) * Math.PI / 3d + rotationOffset)).Stroke(color: (int)(primary), width: 2d, alpha: 0.5);
                }
            }
            var rMain = hexR * 1.2;
            drawBenzene(0d, 0d, 1.2);
            var dx = Math.Sin(Math.PI / 3d) * rMain * 2d;
            drawBenzene(dx, 0d, 1.2);
            var branchDist = Math.Sin(Math.PI / 3d) * rMain * 2d;
            drawBenzene(-Math.Sin(Math.PI / 6d) * branchDist, -Math.Cos(Math.PI / 6d) * branchDist, 1.2);
            geo.MoveTo(0d, rMain).LineTo(0d, rMain + radius * 0.2).LineTo(radius * 0.15, rMain + radius * 0.35).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
        }
        else
        {
            if (molVariant == 1d)
            {
                var hexR = radius * 0.22;
                geo.MoveTo(0d, -hexR);
                for (double j = 1d; j <= 6d; j++)
                {
                    geo.LineTo(hexR * Math.Sin(j * Math.PI / 3d), -hexR * Math.Cos(j * Math.PI / 3d));
                }
                geo.Stroke(color: (int)(primary), width: 3d, alpha: 0.8);
                geo.MoveTo(hexR * 0.8 * Math.Sin(Math.PI / 3d), -hexR * 0.8 * Math.Cos(Math.PI / 3d)).LineTo(hexR * 0.8 * Math.Sin(2d * Math.PI / 3d), -hexR * 0.8 * Math.Cos(2d * Math.PI / 3d)).Stroke(color: (int)(primary), width: 2d, alpha: 0.5);
                geo.MoveTo(hexR * 0.8 * Math.Sin(4d * Math.PI / 3d), -hexR * 0.8 * Math.Cos(4d * Math.PI / 3d)).LineTo(hexR * 0.8 * Math.Sin(5d * Math.PI / 3d), -hexR * 0.8 * Math.Cos(5d * Math.PI / 3d)).Stroke(color: (int)(primary), width: 2d, alpha: 0.5);
                var px1 = hexR * Math.Sqrt(3d) / 2d;
                var py1 = -hexR / 2d;
                var px2 = hexR * Math.Sqrt(3d) / 2d;
                var py2 = hexR / 2d;
                var pentTopX = px1 + hexR * 0.8;
                var pentTopY = py1 - hexR * 0.1;
                var pentMidX = px1 + hexR * 1.2;
                var pentMidY = 0d;
                var pentBotX = px2 + hexR * 0.8;
                var pentBotY = py2 + hexR * 0.1;
                geo.MoveTo(px1, py1).LineTo(pentTopX, pentTopY).LineTo(pentMidX, pentMidY).LineTo(pentBotX, pentBotY).LineTo(px2, py2).Stroke(color: (int)(primary), width: 3d, alpha: 0.8);
                void drawBranch(double sx, double sy, double angle, double len, bool node)
                {
                    var ex = sx + Math.Cos(angle) * len;
                    var ey = sy + Math.Sin(angle) * len;
                    geo.MoveTo(sx, sy).LineTo(ex, ey).Stroke(color: (int)(primary), width: 2d, alpha: 0.6);
                    if (node)
                    {
                        geo.Circle(ex, ey, 6d).Stroke(color: (int)(primary), width: 2d, alpha: 0.8);
                    }
                }
                drawBranch(0d, -hexR, -Math.PI / 2d, radius * 0.15, true);
                drawBranch(-hexR * Math.Sqrt(3d) / 2d, hexR / 2d, Math.PI * 0.8, radius * 0.2, true);
                drawBranch(-hexR * Math.Sqrt(3d) / 2d, -hexR / 2d, -Math.PI * 0.8, radius * 0.15, false);
                drawBranch(pentMidX, pentMidY, 0d, radius * 0.18, false);
                drawBranch(pentMidX + radius * 0.18, pentMidY, Math.PI / 4d, radius * 0.1, true);
            }
            else
            {
                var segLen = radius * 0.18;
                var steps = 7d;
                var startX = -segLen * (steps / 2d) * Math.Cos(Math.PI / 6d);
                var pts = new List<Point>();
                var cx = startX;
                var cy = 0d;
                pts.Add(new Point(cx, cy));
                for (double i = 0d; i < steps; i++)
                {
                    cx += segLen * Math.Cos(Math.PI / 6d);
                    cy = (i % 2d == 0d ? 1d : -1d) * segLen * Math.Sin(Math.PI / 6d);
                    pts.Add(new Point(cx, cy));
                }
                geo.MoveTo(pts[0].X, pts[0].Y);
                for (double i = 1d; i <= steps; i++)
                {
                    geo.LineTo(pts[(int)(i)].X, pts[(int)(i)].Y);
                }
                geo.Stroke(color: (int)(primary), width: 3d, alpha: 0.8);
                var nx = -Math.Sin(Math.PI / 6d) * 6d;
                var ny = Math.Cos(Math.PI / 6d) * 6d;
                geo.MoveTo(pts[1].X + nx, pts[1].Y + ny).LineTo(pts[2].X + nx, pts[2].Y + ny).Stroke(color: (int)(primary), width: 2d, alpha: 0.5);
                for (double i = 1d; i < steps; i++)
                {
                    var angle = i % 2d == 0d ? Math.PI / 2d : -Math.PI / 2d;
                    var bx = pts[(int)(i)].X;
                    var by = pts[(int)(i)].Y + Math.Sin(angle) * segLen * 0.6;
                    geo.MoveTo(pts[(int)(i)].X, pts[(int)(i)].Y).LineTo(bx, by).Stroke(color: (int)(primary), width: 2d, alpha: 0.5);
                    if (i % 2d != 0d)
                    {
                        geo.Circle(bx, by, 5d).Stroke(color: (int)(primary), width: 2d, alpha: 0.8);
                    }
                    else
                    {
                        geo.MoveTo(bx, by).LineTo(bx + segLen * 0.5, by - segLen * 0.3).Stroke(color: (int)(primary), width: 2d, alpha: 0.5);
                    }
                }
            }
        }
    }

    private static void DrawLegacy4(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var primary = context.Primary;
        var ellR = radius * 0.7;
        for (double i = 0d; i < 3d; i++)
        {
            var angle = i * Math.PI / 3d;
            var steps = 60d;
            for (double j = 0d; j <= steps; j++)
            {
                var t = j * Math.PI * 2d / steps;
                var ex = Math.Cos(t) * ellR;
                var ey = Math.Sin(t) * ellR * 0.18;
                var rx = ex * Math.Cos(angle) - ey * Math.Sin(angle);
                var ry = ex * Math.Sin(angle) + ey * Math.Cos(angle);
                if (j == 0d)
                {
                    geo.MoveTo(rx, ry);
                }
                else
                {
                    geo.LineTo(rx, ry);
                }
            }
            geo.Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        }
        geo.Circle(0d, 0d, radius * 0.05).Fill(color: (int)(primary), alpha: 0.8);
    }

    private static void DrawLegacy5(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var primary = context.Primary;
        var planetR = radius * 0.25;
        geo.Circle(0d, 0d, planetR).Fill(color: (int)(primary), alpha: 0.15).Stroke(color: (int)(primary), width: 2d, alpha: 0.8);
        geo.MoveTo(-planetR * 0.7, -planetR * 0.5).Quadratic(0d, -planetR * 0.2, planetR * 0.7, -planetR * 0.5).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        geo.MoveTo(-planetR * 0.9, 0d).Quadratic(0d, planetR * 0.3, planetR * 0.9, 0d).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        var ringRx = radius * 0.6;
        var ringRy = radius * 0.15;
        var angle = Math.PI / 6d;
        void drawTiltedEllipse(double rx, double ry, double w, double a, double segments = 60d)
        {
            for (double j = 0d; j <= segments; j++)
            {
                var t = j * Math.PI * 2d / segments;
                var ex = Math.Cos(t) * rx;
                var ey = Math.Sin(t) * ry;
                var rotX = ex * Math.Cos(angle) - ey * Math.Sin(angle);
                var rotY = ex * Math.Sin(angle) + ey * Math.Cos(angle);
                if (j == 0d)
                {
                    geo.MoveTo(rotX, rotY);
                }
                else
                {
                    geo.LineTo(rotX, rotY);
                }
            }
            geo.Stroke(color: (int)(primary), width: w, alpha: a);
        }
        drawTiltedEllipse(ringRx, ringRy, 4d, 0.5);
        drawTiltedEllipse(ringRx * 1.1, ringRy * 1.15, 1d, 0.3);
        drawTiltedEllipse(ringRx * 1.25, ringRy * 1.3, 2d, 0.2);
        geo.Circle(0d, 0d, radius * 0.7).Stroke(color: (int)(primary), width: 1d, alpha: 0.2);
        geo.Circle(Math.Cos(Math.PI / 4d) * radius * 0.7, Math.Sin(Math.PI / 4d) * radius * 0.7, 8d).Fill(color: (int)(primary), alpha: 0.6);
    }

    private static void DrawLegacy6(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var height = context.Height;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var bleed = ResolveBleed(width, height, radius);
        var w = bleed.X * 1.08;
        var h = radius * 0.8;
        var baseY = radius * 0.2;
        geo.Circle(0d, baseY - h * 0.6, radius * 0.3).Stroke(color: (int)(primary), width: 2d, alpha: 0.4);
        for (double i = 0d; i < 5d; i++)
        {
            geo.MoveTo(-bleed.X, baseY - h * 0.6 + i * 15d).LineTo(bleed.X, baseY - h * 0.6 + i * 15d).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        }
        var peaks = 7d;
        for (double layer = 0d; layer < 3d; layer++)
        {
            var layerW = w * (1d + layer * 0.2);
            var layerH = h * (0.5 + layer * 0.25);
            geo.MoveTo(-layerW / 2d, baseY);
            for (double i = 1d; i < peaks; i++)
            {
                var px = -layerW / 2d + layerW / peaks * i;
                var py = baseY - layerH * (0.3 + 0.7 * Math.Abs(Math.Sin(seed + layer * 11d + i * 7d)));
                geo.LineTo(px, py);
            }
            geo.LineTo(layerW / 2d, baseY);
            geo.Stroke(color: (int)(primary), width: 3d - layer, alpha: 0.6 - layer * 0.15);
        }
        geo.MoveTo(-w, baseY).LineTo(w, baseY).Stroke(color: (int)(primary), width: 4d, alpha: 0.8);
        for (double i = 0d; i < 5d; i++)
        {
            var gridY = baseY + Math.Pow(i, 1.5) * 12d;
            geo.MoveTo(-w, gridY).LineTo(w, gridY).Stroke(color: (int)(primary), width: 1d, alpha: 0.4 - i * 0.08);
        }
        for (double i = -4d; i <= 4d; i++)
        {
            geo.MoveTo(i * radius * 0.2, baseY).LineTo(i * bleed.X * 0.32, bleed.Y).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        }
    }

    private static void DrawLegacy7(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        for (double i = 1d; i <= 6d; i++)
        {
            var r = radius * 0.15 * i;
            geo.Circle(0d, 0d, r).Stroke(color: (int)(primary), width: i % 2d == 0d ? 2d : 1d, alpha: 0.2 + i % 3d * 0.1);
        }
        geo.MoveTo(-radius * 0.9, 0d).LineTo(radius * 0.9, 0d).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        geo.MoveTo(0d, -radius * 0.9).LineTo(0d, radius * 0.9).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        geo.MoveTo(0d, 0d);
        geo.Arc(0d, 0d, radius * 0.75, 0d, Math.PI / 4d);
        geo.LineTo(0d, 0d);
        geo.Fill(color: (int)(primary), alpha: 0.1);
        geo.Stroke(color: (int)(primary), width: 2d, alpha: 0.5);
        var rOuter = radius * 0.8;
        for (double i = 0d; i < 72d; i++)
        {
            var angle = i / 72d * Math.PI * 2d;
            var len = i % 18d == 0d ? 20d : i % 6d == 0d ? 10d : 5d;
            geo.MoveTo(Math.Cos(angle) * rOuter, Math.Sin(angle) * rOuter).LineTo(Math.Cos(angle) * (rOuter + len), Math.Sin(angle) * (rOuter + len)).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        }
        var lockAngle = seed % 360d * Math.PI / 180d;
        var lockR = radius * 0.45;
        var lx = Math.Cos(lockAngle) * lockR;
        var ly = Math.Sin(lockAngle) * lockR;
        geo.Rect(lx - 15d, ly - 15d, 30d, 30d).Stroke(color: (int)(primary), width: 2d, alpha: 0.8);
        geo.MoveTo(lx, ly - 20d).LineTo(lx, ly + 20d).Stroke(color: (int)(primary), width: 1d, alpha: 0.6);
        geo.MoveTo(lx - 20d, ly).LineTo(lx + 20d, ly).Stroke(color: (int)(primary), width: 1d, alpha: 0.6);
    }

    private static void DrawLegacy8(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var primary = context.Primary;
        var fw = radius * 0.85;
        var fh = radius * 0.65;
        var bracketSize = radius * 0.15;
        void drawBracket(double cx, double cy, double sx, double sy)
        {
            geo.MoveTo(cx - sx * bracketSize, cy).LineTo(cx, cy).LineTo(cx, cy - sy * bracketSize).Stroke(color: (int)(primary), width: 3d, alpha: 0.7);
            geo.MoveTo(cx - sx * bracketSize * 0.8, cy - sy * 8d).LineTo(cx - sx * 8d, cy - sy * 8d).LineTo(cx - sx * 8d, cy - sy * bracketSize * 0.8).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        }
        drawBracket(-fw, -fh, -1d, -1d);
        drawBracket(fw, -fh, 1d, -1d);
        drawBracket(-fw, fh, -1d, 1d);
        drawBracket(fw, fh, 1d, 1d);
        for (double i = -fw + 20d; i < fw - 20d; i += 20d)
        {
            geo.MoveTo(i, -fh).LineTo(i, -fh - (i % 60d == 0d ? 12d : 6d)).Stroke(color: (int)(primary), width: 1d, alpha: 0.5);
            geo.MoveTo(i, fh).LineTo(i, fh + (i % 60d == 0d ? 12d : 6d)).Stroke(color: (int)(primary), width: 1d, alpha: 0.5);
        }
        geo.Circle(0d, 0d, radius * 0.1).Stroke(color: (int)(primary), width: 2d, alpha: 0.4);
        geo.MoveTo(-radius * 0.15, 0d).LineTo(radius * 0.15, 0d).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        geo.MoveTo(0d, -radius * 0.15).LineTo(0d, radius * 0.15).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
        geo.Rect(-fw, -fh + 20d, 10d, 40d).Fill(color: (int)(primary), alpha: 0.5);
        geo.Rect(-fw, -fh + 65d, 10d, 15d).Fill(color: (int)(primary), alpha: 0.3);
        geo.Rect(fw - 10d, fh - 60d, 10d, 40d).Fill(color: (int)(primary), alpha: 0.5);
    }

    private static void DrawLegacy9(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var primary = context.Primary;
        void drawCube(double cx, double cy, double size, double alpha)
        {
            var dy = size * 0.5;
            var dx = size * 0.866;
            geo.MoveTo(cx, cy - size).LineTo(cx + dx, cy - dy).LineTo(cx, cy).LineTo(cx - dx, cy - dy).LineTo(cx, cy - size).Fill(color: (int)(primary), alpha: alpha * 0.15).Stroke(color: (int)(primary), width: 2d, alpha: alpha * 0.8);
            geo.MoveTo(cx, cy).LineTo(cx + dx, cy - dy).LineTo(cx + dx, cy + size - dy).LineTo(cx, cy + size).LineTo(cx, cy).Fill(color: (int)(primary), alpha: alpha * 0.3).Stroke(color: (int)(primary), width: 2d, alpha: alpha * 0.8);
            geo.MoveTo(cx, cy).LineTo(cx - dx, cy - dy).LineTo(cx - dx, cy + size - dy).LineTo(cx, cy + size).LineTo(cx, cy).Fill(color: (int)(primary), alpha: alpha * 0.05).Stroke(color: (int)(primary), width: 2d, alpha: alpha * 0.8);
        }
        drawCube(0d, 0d, radius * 0.35, 0.8);
        drawCube(radius * 0.4, -radius * 0.15, radius * 0.2, 0.5);
        drawCube(-radius * 0.45, radius * 0.25, radius * 0.25, 0.6);
        drawCube(0d, radius * 0.45, radius * 0.15, 0.4);
        geo.MoveTo(0d, 0d).LineTo(radius * 0.4, -radius * 0.15).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        geo.MoveTo(0d, 0d).LineTo(-radius * 0.45, radius * 0.25).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
    }

    private static void DrawLegacy10(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        geo.Circle(0d, 0d, radius * 0.75).Stroke(color: (int)(primary), width: 1d, alpha: 0.2);
        geo.Circle(0d, 0d, radius * 0.73).Stroke(color: (int)(primary), width: 2d, alpha: 0.1);
        var nodes = new List<Point>();
        for (double i = 0d; i < 18d; i++)
        {
            var r = radius * (0.1 + (seed * 17d + i * 23d) % 65d / 100d);
            var angle = (seed * 11d + i * 37d) % 360d * Math.PI / 180d;
            nodes.Add(new Point(Math.Cos(angle) * r, Math.Sin(angle) * r));
        }
        for (double i = 0d; i < (double)nodes.Count; i++)
        {
            geo.Circle(nodes[(int)(i)].X, nodes[(int)(i)].Y, 3d).Fill(color: (int)(primary), alpha: 0.7);
            geo.Circle(nodes[(int)(i)].X, nodes[(int)(i)].Y, 6d).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
            for (double j = i + 1d; j < (double)nodes.Count; j++)
            {
                var dist = Distance(nodes[(int)(i)].X - nodes[(int)(j)].X, nodes[(int)(i)].Y - nodes[(int)(j)].Y);
                if (dist < radius * 0.45)
                {
                    geo.MoveTo(nodes[(int)(i)].X, nodes[(int)(i)].Y).LineTo(nodes[(int)(j)].X, nodes[(int)(j)].Y).Stroke(color: (int)(primary), width: 1d, alpha: 0.4 * (1d - dist / (radius * 0.45)));
                }
            }
        }
    }

    private static void DrawLegacy11(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var primary = context.Primary;
        var moonR = radius * 0.4;
        geo.MoveTo(0d, -moonR);
        geo.Arc(0d, 0d, moonR, -Math.PI / 2d, Math.PI / 2d, false);
        geo.Quadratic(-moonR * 0.4, 0d, 0d, -moonR);
        geo.Fill(color: (int)(primary), alpha: 0.8);
        geo.Circle(0d, 0d, moonR).Stroke(color: (int)(primary), width: 1d, alpha: 0.3);
        var orbitR = radius * 0.65;
        geo.Circle(0d, 0d, orbitR).Stroke(color: (int)(primary), width: 1d, alpha: 0.2);
        for (double i = 0d; i < 8d; i++)
        {
            var angle = i / 8d * Math.PI * 2d - Math.PI / 2d;
            var mx = Math.Cos(angle) * orbitR;
            var my = Math.Sin(angle) * orbitR;
            geo.Circle(mx, my, 8d).Stroke(color: (int)(primary), width: 1d, alpha: 0.5);
            if (i == 0d)
            {
            }
            else
            {
                if (i == 4d)
                {
                    geo.Circle(mx, my, 6d).Fill(color: (int)(primary), alpha: 0.8);
                }
                else
                {
                    geo.MoveTo(mx, my - 6d).Arc(mx, my, 6d, -Math.PI / 2d, Math.PI / 2d, i > 4d).LineTo(mx, my - 6d).Fill(color: (int)(primary), alpha: 0.5);
                }
            }
        }
        void drawStar(double sx, double sy, double sr)
        {
            geo.MoveTo(sx, sy - sr).LineTo(sx + sr * 0.2, sy - sr * 0.2).LineTo(sx + sr, sy).LineTo(sx + sr * 0.2, sy + sr * 0.2).LineTo(sx, sy + sr).LineTo(sx - sr * 0.2, sy + sr * 0.2).LineTo(sx - sr, sy).LineTo(sx - sr * 0.2, sy - sr * 0.2).Fill(color: (int)(primary), alpha: 0.7);
        }
        drawStar(-radius * 0.4, -radius * 0.5, 12d);
        drawStar(radius * 0.5, -radius * 0.3, 8d);
        drawStar(-radius * 0.2, radius * 0.5, 15d);
    }

    private static void DrawLegacy12(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var primary = context.Primary;
        var petalLen = radius * 0.5;
        void drawPetal(double angle, double length, double widthY, double alpha)
        {
            var cx = 0d;
            var cy = 0d;
            var endX = cx + Math.Cos(angle) * length;
            var endY = cy + Math.Sin(angle) * length;
            var ctrlDist = length * 0.5;
            var lca = angle - widthY;
            var c1x = cx + Math.Cos(lca) * ctrlDist;
            var c1y = cy + Math.Sin(lca) * ctrlDist;
            var rca = angle + widthY;
            var c2x = cx + Math.Cos(rca) * ctrlDist;
            var c2y = cy + Math.Sin(rca) * ctrlDist;
            geo.MoveTo(cx, cy);
            geo.Quadratic(c1x, c1y, endX, endY);
            geo.Quadratic(c2x, c2y, cx, cy);
            geo.Stroke(color: (int)(primary), width: 1d, alpha: alpha);
            if (alpha > 0.5)
            {
                geo.Fill(color: (int)(primary), alpha: alpha * 0.2);
            }
        }
        for (double layer = 0d; layer < 4d; layer++)
        {
            var petals = 8d + layer * 4d;
            var currentLen = petalLen * (1d - layer * 0.2);
            var currentWidth = 0.3 - layer * 0.05;
            var offset = layer * (Math.PI / petals);
            for (double i = 0d; i < petals; i++)
            {
                var angle = i / petals * Math.PI * 2d + offset;
                drawPetal(angle, currentLen, currentWidth, 0.8 - layer * 0.15);
            }
        }
        geo.Circle(0d, 0d, radius * 0.08).Stroke(color: (int)(primary), width: 2d, alpha: 0.8);
        geo.Circle(0d, 0d, radius * 0.03).Fill(color: (int)(primary), alpha: 0.9);
        var stemR = radius * 0.65;
        for (double i = 0d; i < 3d; i++)
        {
            var startAngle = i / 3d * Math.PI * 2d;
            geo.MoveTo(Math.Cos(startAngle) * stemR, Math.Sin(startAngle) * stemR);
            geo.Bezier(Math.Cos(startAngle + 1d) * stemR * 1.2, Math.Sin(startAngle + 1d) * stemR * 1.2, Math.Cos(startAngle + 2d) * stemR * 0.8, Math.Sin(startAngle + 2d) * stemR * 0.8, Math.Cos(startAngle + 3d) * stemR, Math.Sin(startAngle + 3d) * stemR).Stroke(color: (int)(primary), width: 1d, alpha: 0.4);
            var lx = Math.Cos(startAngle + 1.5) * stemR * 1.05;
            var ly = Math.Sin(startAngle + 1.5) * stemR * 1.05;
            geo.Circle(lx, ly, 4d).Fill(color: (int)(primary), alpha: 0.6);
        }
    }

    private static void DrawLegacy13(ArtContext context)
    {
        var geo = context.Target;
        var width = context.Width;
        var radius = context.Radius;
        var primary = context.Primary;
        var secondary = context.Secondary;
        var soflR = radius * 0.25;
        void drawIntersectingCircle(double cx, double cy, double alpha)
        {
            geo.Circle(cx, cy, soflR).Stroke(color: (int)(primary), width: 1.5, alpha: alpha);
        }
        drawIntersectingCircle(0d, 0d, 0.35);
        for (double i = 0d; i < 6d; i++)
        {
            var angle = i / 6d * Math.PI * 2d;
            var cx = Math.Cos(angle) * soflR;
            var cy = Math.Sin(angle) * soflR;
            drawIntersectingCircle(cx, cy, 0.2);
        }
        for (double i = 0d; i < 12d; i++)
        {
            var angle = i / 12d * Math.PI * 2d;
            var dist = i % 2d == 0d ? soflR * 2d : soflR * Math.Sqrt(3d);
            var cx = Math.Cos(angle) * dist;
            var cy = Math.Sin(angle) * dist;
            geo.Circle(cx, cy, soflR).Stroke(color: (int)(secondary), width: 1d, alpha: 0.1);
        }
        geo.Circle(0d, 0d, soflR * 3d).Stroke(color: (int)(primary), width: 1.5, alpha: 0.2);
        geo.Circle(0d, 0d, soflR * 3.1).Stroke(color: (int)(secondary), width: 1d, alpha: 0.08);
        for (double i = 0d; i < 12d; i++)
        {
            var angle = i / 12d * Math.PI * 2d;
            geo.MoveTo(Math.Cos(angle) * soflR * 0.5, Math.Sin(angle) * soflR * 0.5).LineTo(Math.Cos(angle) * soflR * 3d, Math.Sin(angle) * soflR * 3d).Stroke(color: (int)(secondary), width: 1d, alpha: 0.05);
        }
    }

    private static void DrawLegacy14(ArtContext context)
    {
        var geo = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        DrawSonnetSolidCuboid(geo, radius * 0.18 * direction, radius * 0.03, radius * 0.62, radius * 0.7, radius * 0.22 * direction, -radius * 0.16, primary, 0.34);
        DrawSonnetSolidCuboid(geo, -radius * 0.48 * direction, radius * 0.24, radius * 0.28, radius * 0.38, radius * 0.12 * direction, -radius * 0.09, primary, 0.24);
        DrawSonnetSolidCuboid(geo, radius * 0.55 * direction, -radius * 0.3, radius * 0.2, radius * 0.26, radius * 0.09 * direction, -radius * 0.07, primary, 0.2);
    }

    private static void DrawLegacy15(ArtContext context)
    {
        var geo = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        DrawSonnetTriangularPrism(geo, -radius * 0.12 * direction, radius * 0.02, radius * 0.72, radius * 0.68, radius * 0.18 * direction, -radius * 0.13, primary, 0.34);
        DrawSonnetTriangularPrism(geo, radius * 0.48 * direction, radius * 0.26, radius * 0.28, radius * 0.25, -radius * 0.08 * direction, -radius * 0.06, primary, 0.22);
        DrawSonnetTriangularPrism(geo, -radius * 0.5 * direction, -radius * 0.3, radius * 0.2, radius * 0.18, radius * 0.06 * direction, -radius * 0.05, primary, 0.18);
    }

    private static void DrawLegacy16(ArtContext context)
    {
        var geo = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        DrawSonnetHexagonalPrism(geo, radius * 0.12 * direction, 0d, radius * 0.68, radius * 0.72, radius * 0.2 * direction, -radius * 0.14, primary, 0.32);
        DrawSonnetHexagonalPrism(geo, -radius * 0.48 * direction, radius * 0.27, radius * 0.25, radius * 0.28, radius * 0.07 * direction, -radius * 0.05, primary, 0.2);
        DrawSonnetHexagonalPrism(geo, radius * 0.52 * direction, -radius * 0.3, radius * 0.18, radius * 0.2, -radius * 0.06 * direction, -radius * 0.045, primary, 0.17);
    }

    private static void DrawLegacy17(ArtContext context)
    {
        var geo = context.Target;
        var radius = context.Radius;
        var seed = context.Seed;
        var primary = context.Primary;
        var direction = seed % 2d == 0d ? 1d : -1d;
        DrawSonnetTrapezoidPrism(geo, radius * 0.12 * direction, radius * 0.04, radius * 0.3, radius * 0.68, radius * 0.62, radius * 0.18 * direction, -radius * 0.13, primary, 0.34);
        DrawSonnetTrapezoidPrism(geo, -radius * 0.42 * direction, radius * 0.28, radius * 0.2, radius * 0.38, radius * 0.22, radius * 0.08 * direction, -radius * 0.06, primary, 0.21);
        DrawSonnetTrapezoidPrism(geo, radius * 0.5 * direction, -radius * 0.3, radius * 0.2, radius * 0.12, radius * 0.22, -radius * 0.06 * direction, -radius * 0.05, primary, 0.18);
    }
}
