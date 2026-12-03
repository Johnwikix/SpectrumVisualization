using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnetGraphics
{
    private readonly record struct ArtContext(Shape Target, double Radius, double Width, double Height, double Seed, int Primary, int Secondary);
    private readonly record struct HudContext(Shape Target, double Width, double Height, double Seed, int Primary, int Secondary)
    {
        internal double Hw => Width / 2;
        internal double Hh => Height / 2;
        internal double MarginX => Width * .05;
        internal double MarginY => Height * .05;
    }
    private readonly record struct FixedContext(Shape Geo, Shape Layer, double Radius, double Seed, int Primary, int Accent);
    private readonly record struct ArcSpan(double X, double Y, double Start, double End);
    private readonly record struct DriftLine(double BaseY, double Drift);
    private readonly record struct BasePoint(double X, double Y, double Base);
    private readonly record struct TurnCorner(double X, double Y, double Sx, double Sy);
    private readonly record struct Fold(double X, double Y, double S, bool Up);
    private readonly record struct Gear(double X, double Y, double R, double Teeth);
    private static readonly Vector3 NoIcon = new(-1, 0, 0);

    private static readonly Action<ArtContext>[] MainDrawers =
    [
        DrawLegacy0, DrawLegacy1, DrawLegacy2, DrawLegacy3, DrawLegacy4, DrawLegacy5, DrawLegacy6, DrawLegacy7, DrawLegacy8,
        DrawLegacy9, DrawLegacy10, DrawLegacy11, DrawLegacy12, DrawLegacy13, DrawLegacy14, DrawLegacy15, DrawLegacy16, DrawLegacy17,
        DrawContourAtlas, DrawRadialWave, DrawTransitBlueprint, DrawChronograph, DrawFoldedRibbons, DrawHalftonePoster,
        DrawSonnetCamelliaMg, DrawSonnetTulipFieldMg, DrawSonnetWildflowerMg, DrawSonnetFernMg, DrawSonnetGinkgoMg, DrawSonnetClimbingVineMg,
        DrawSonnetGreenhouseMg, DrawSonnetPagodaMg, DrawSonnetCityFacadeMg, DrawSonnetTerracesMg, DrawSonnetMountainLakeMg, DrawSonnetCoastalCliffMg,
        DrawOpenArcBrackets, DrawDashedOrbits, DrawOpenFragments, DrawHorizonBundles, DrawSemiWreath, DrawSideRulers, DrawDiagonalStream,
        DrawCornerPetalSpray, DrawDottedWindows, DrawOpenRadar, DrawBrushStrokes, DrawStitchCorners,
        DrawSpiralGalaxy, DrawCometTrail, DrawEclipseCorona, DrawMeteorShower, DrawOrbitSatellites, DrawAuroraRibbons, DrawCrescentHalo,
        DrawNebulaVeil, DrawStarMap, DrawLunarTide, DrawWaveScrolls, DrawNautilus, DrawCoralBranch, DrawLighthouseBeam, DrawCompassRose,
        DrawSailRegatta, DrawBubbleRise, DrawTidePools, DrawSeaweedSway, DrawDeepCurrent, DrawSoundWave, DrawVinylGrooves, DrawEqualizerBloom,
        DrawNoteArc, DrawTuningFork, DrawPianoRibbon, DrawMetronome, DrawStaffWave, DrawOrigamiCrane, DrawPaperPlaneTrail, DrawWeaveBand,
        DrawKnotLoop, DrawStitchSampler, DrawFoldedFan, DrawRibbonCurl, DrawPatchworkTrio, DrawDreamcatcher, DrawTasselDrop, DrawPendulumWave,
        DrawDominoArc, DrawGearCluster, DrawCircuitDelta, DrawSignalTower, DrawSpiralStair, DrawWaterfallLines, DrawPinwheel, DrawRippleDrop,
        DrawSuspensionBridge, DrawFieldLines, DrawPrismBeam, DrawEchoArcs, DrawKiteString
    ];
    private static readonly Action<HudContext>[] HudDrawers =
        [DrawClassicCross, DrawCornerBrackets, DrawMarqueeStrips, DrawDiagonalCorners, DrawDottedColumns, DrawDoubleFrame, DrawRulerFrame, DrawArcGauge];
    private static readonly Action<FixedContext>[] FixedDrawers =
        [DrawClassicBlocks, DrawTwinPillars, DrawDiscRing, DrawDiamondPair, DrawStripeStack, DrawCornerEls, DrawTwinWedges, DrawCrossRing];

    internal static FoliaSonnetGraphics Build(string kind, double width, double height, double seed, CancellationToken token)
    {
        const int primary = 1, secondary = 2;
        double radius = Math.Min(width, height);
        var background = new Shape(animated: true);
        HudDrawers[Mix(seed, 0x9e3779b9) % 8](new(background, width, height, seed, primary, secondary));
        var layers = new List<Layer>(27);
        double halfWidth = width / 2, halfHeight = height / 2;
        if (kind is "type-impact" or "fragment-collage")
        {
            int variant = (int)((Math.Truncate(seed) % 100 + 100) % 100);
            var main = new Shape(animated: true);
            MainDrawers[variant](new(main, radius, width, height, seed, primary, secondary));
            if (variant == 8)
                main.Rotation = SubVariant(seed, 4) * (Math.PI / 2);
            else if (variant < 24 && variant is not (6 or 9 or 14 or 15 or 16 or 17 or 20 or 22 or 23))
                main.Rotation = seed * 13 % 360 * (Math.PI / 180);
            layers.Add(new(main, 1, NoIcon));
            var fixedLayer = new Shape();
            var fixedGeometry = new Shape(animated: true);
            fixedLayer.Add(fixedGeometry);
            FixedDrawers[Mix(seed, 0x85ebca6b) % 8](new(fixedGeometry, fixedLayer, radius, seed, primary,
                seed % 2 == 0 ? secondary : primary));
            layers.Add(new(fixedLayer, 2, NoIcon));
        }
        else if (kind == "editorial-column")
        {
            for (int i = 1; i <= 6; i++)
            {
                double x = -halfWidth + width * (i / 7d);
                background.MoveTo(x, -halfHeight).LineTo(x, halfHeight).Stroke(primary, 1, .15);
            }
            for (int i = 1; i <= 4; i++)
            {
                double y = -halfHeight + height * (i / 5d);
                background.MoveTo(-halfWidth, y).LineTo(halfWidth, y).Stroke(primary, 1, .15);
            }
            background.Rect(-halfWidth + width * .2, -halfHeight + height * .2, width * .6, height * .6).Stroke(primary, 4, .5);
        }
        else
        {
            for (int i = 0; i < 5; i++)
            {
                double size = 10 + seed % (i + 1) * 5;
                background.Rect(-halfWidth + width * (.2 + (seed * 11 + i) % 60 / 100),
                    -halfHeight + height * (.2 + (seed * 17 + i) % 60 / 100), size, size).Fill(primary, .4);
            }
        }
        layers.Add(new(background, 0, NoIcon));
        AppendParticles(layers, kind, width, height, seed);
        return Record(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(layers), token);
    }

    private static double MoleculeVariant(double seed) => SubVariant(seed, 3);

    private static double SubVariant(double seed, int count)
        => (Math.Floor(Math.Truncate(seed) / 100) % count + count) % count;

    private static void DrawCross(Shape target, double x, double y, double size, int color, double alpha = .5)
    {
        target.MoveTo(x - size, y - size).LineTo(x + size, y + size).Stroke(color, 1, alpha);
        target.MoveTo(x + size, y - size).LineTo(x - size, y + size).Stroke(color, 1, alpha);
    }

    private static void AddHatch(FixedContext context, double x, double y, double width, double height, double spacing = 6)
    {
        var hatch = new Shape(animated: true);
        for (double i = -width; i < width + height; i += spacing)
            hatch.MoveTo(x + i, y).LineTo(x + i + height, y + height).Stroke(context.Primary, 1, .15);
        var mask = new Shape().Rect(x, y, width, height).Fill(0xffffff);
        hatch.Mask = mask;
        context.Layer.Add(hatch);
        context.Layer.Add(mask);
    }

    private static Point ResolveBleed(double width, double height, double radius)
        => new(Math.Max(radius * .92, width * .64), Math.Max(radius * .92, height * .64));

    private static double[] RotatePoint(double x, double y, double angle)
    {
        double c = Math.Cos(angle), s = Math.Sin(angle);
        return [x * c - y * s, x * s + y * c];
    }

    private static int Int32(double number)
        => double.IsFinite(number) ? unchecked((int)(long)(Math.Truncate(number) % 4294967296d)) : 0;

    private static double Hash01(double seed, double index, double salt)
        => Mix(seed + unchecked((Int32(index + 1) * 97)), salt) / 4294967296d;

    private static uint Mix(double seed, double salt)
        => unchecked((uint)(Int32(seed) ^ Int32(salt)) * 2654435761u);

    private static double Round(double number) => Math.Floor(number + .5);

    private static Shape TracePolygon(Shape shape, double[][] points)
    {
        shape.MoveTo(points[0][0], points[0][1]);
        for (int i = 1; i < points.Length; i++)
            shape.LineTo(points[i][0], points[i][1]);
        return shape.LineTo(points[0][0], points[0][1]);
    }

    private static void FillPolygon(Shape shape, double[][] points, int color, double alpha)
        => TracePolygon(shape, points).Fill(color, alpha);

    private static void StrokePolygon(Shape shape, double[][] points, int color, double alpha, double width = 1.5)
        => TracePolygon(shape, points).Stroke(color, width, alpha);

    private static void DrawPetal(Shape shape, double x, double y, double length, double width, double angle, int color, double alpha)
        => DrawLeaf(shape, x, y, length, width, angle, color, alpha);

    private static void DrawLeaf(Shape shape, double x, double y, double length, double width, double angle, int color, double alpha)
    {
        double dx = Math.Cos(angle), dy = Math.Sin(angle), nx = -dy;
        double tipX = x + dx * length, tipY = y + dy * length;
        void Outline()
        {
            shape.MoveTo(x, y)
                .Quadratic(x + dx * length * .45 + nx * width, y + dy * length * .45 + dx * width, tipX, tipY)
                .Quadratic(x + dx * length * .45 - nx * width, y + dy * length * .45 - dx * width, x, y);
        }
        Outline();
        shape.Fill(color, alpha);
        Outline();
        shape.Stroke(color, 1.5, Math.Min(.8, alpha * 3.2));
        shape.MoveTo(x, y).LineTo(tipX, tipY).Stroke(color, 1, .32);
    }
}
