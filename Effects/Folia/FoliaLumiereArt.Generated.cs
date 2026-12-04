// Generated from Folia layout blob 3d229774280e8a0309d4981c255b7ebc74510f5f (AGPL-3.0).
// The original converter is in Spectrum commit 21df93179526c49e82b8ed6767384981fa3a8368.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaLumiereArt
{
    internal static ArtSpec Build(string kind, ArtContext context, BeamPosition[] beams) => kind switch
    {
        "zenith-shaft" => ZenithShaft(context),
        "zenith-fan" => ZenithFan(context),
        "zenith-halo" => ZenithHalo(context),
        "zenith-drift" => ZenithDrift(context),
        "zenith-twin" => ZenithTwin(context),
        "zenith-rain" => ZenithRain(context),
        "zenith-well" => ZenithWell(context),
        "zenith-crown" => ZenithCrown(context),
        "zenith-descent" => ZenithDescent(context),
        "zenith-ember" => ZenithEmber(context),
        "lattice-blinds" => LatticeBlinds(context),
        "lattice-cross" => LatticeCross(context),
        "lattice-arch" => LatticeArch(context),
        "lattice-rose" => LatticeRose(context),
        "lattice-slit" => LatticeSlit(context),
        "lattice-shoji" => LatticeShoji(context),
        "lattice-grille" => LatticeGrille(context),
        "lattice-sweep" => LatticeSweep(context),
        "lattice-komorebi" => LatticeKomorebi(context),
        "lattice-nave" => LatticeNave(context),
        "prism-split" => PrismSplit(context),
        "prism-band" => PrismBand(context),
        "prism-fringe" => PrismFringe(context),
        "prism-shard" => PrismShard(context),
        "prism-lines" => PrismLines(context),
        "prism-merge" => PrismMerge(context),
        "prism-cube" => PrismCube(context),
        "prism-wheel" => PrismWheel(context),
        "prism-droplet" => PrismDroplet(context),
        "prism-sweep" => PrismSweep(context),
        "caustic-pool" => CausticPool(context),
        "caustic-cup" => CausticCup(context),
        "caustic-ripple" => CausticRipple(context),
        "caustic-surface" => CausticSurface(context),
        "caustic-ring" => CausticRing(context),
        "caustic-burn" => CausticBurn(context),
        "caustic-shimmer" => CausticShimmer(context),
        "caustic-crystal" => CausticCrystal(context),
        "caustic-drift" => CausticDrift(context),
        "caustic-storm" => CausticStorm(context),
        "optics-convex" => OpticsConvex(context),
        "optics-concave" => OpticsConcave(context),
        "optics-mirror" => OpticsMirror(context),
        "optics-refract" => OpticsRefract(context),
        "optics-bench" => OpticsBench(context),
        "optics-periscope" => OpticsPeriscope(context),
        "optics-fiber" => OpticsFiber(context),
        "optics-pinhole" => OpticsPinhole(context),
        "optics-telescope" => OpticsTelescope(context),
        "optics-raytrace" => OpticsRaytrace(context),
        "wave-slits" => WaveSlits(context),
        "wave-newton" => WaveNewton(context),
        "wave-airy" => WaveAiry(context),
        "wave-grating" => WaveGrating(context),
        "wave-sources" => WaveSources(context),
        "wave-moire" => WaveMoire(context),
        "wave-film" => WaveFilm(context),
        "wave-polar" => WavePolar(context),
        "wave-standing" => WaveStanding(context),
        "wave-holo" => WaveHolo(context),
        "botany-sprout" => BotanySprout(context),
        "botany-veins" => BotanyVeins(context),
        "botany-canopy" => BotanyCanopy(context),
        "botany-fern" => BotanyFern(context),
        "botany-seed" => BotanySeed(context),
        "botany-bloom" => BotanyBloom(context),
        "botany-vine" => BotanyVine(context),
        "botany-chloro" => BotanyChloro(context),
        "botany-formula" => BotanyFormula(context),
        "botany-pollen" => BotanyPollen(context),
        "astral-eclipse" => AstralEclipse(context),
        "astral-orbit" => AstralOrbit(context),
        "astral-trail" => AstralTrail(context),
        "astral-sextant" => AstralSextant(context),
        "astral-constellation" => AstralConstellation(context),
        "astral-corona" => AstralCorona(context),
        "astral-moon" => AstralMoon(context),
        "astral-nebula" => AstralNebula(context),
        "astral-armillary" => AstralArmillary(context),
        "astral-meteor" => AstralMeteor(context),
        "stage-spot" => StageSpot(context, beams),
        "stage-cross" => StageCross(context, beams),
        "stage-search" => StageSearch(context, beams),
        "stage-footlight" => StageFootlight(context, beams),
        "stage-backlight" => StageBacklight(context),
        "stage-pinspot" => StagePinspot(context, beams),
        "stage-strobe" => StageStrobe(context, beams),
        "stage-curtain" => StageCurtain(context),
        "stage-laser" => StageLaser(context, beams),
        "stage-projector" => StageProjector(context),
        "motes-dust" => MotesDust(context),
        "motes-firefly" => MotesFirefly(context),
        "motes-smoke" => MotesSmoke(context),
        "motes-embers" => MotesEmbers(context),
        "motes-snow" => MotesSnow(context),
        "motes-bokeh" => MotesBokeh(context),
        "motes-mist" => MotesMist(context),
        "motes-swarm" => MotesSwarm(context),
        "motes-dissolve" => MotesDissolve(context),
        "motes-aurora" => MotesAurora(context),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static ArtSpec ZenithShaft(ArtContext context)
    {
        return StandardArt(context);
    }

    private static ArtSpec StandardArt(ArtContext context, double haloRadius = 0.3)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return MergeSpecs(ProtractorHalo(new ArtOptions(Cx: aspect * 0.5, Cy: 0.03, Radius: haloRadius, Alpha: 0.55)),
             ViewfinderFrame(new ArtOptions(Aspect: aspect, Left: 0.07, Top: 0.21, Right: 0.93, Bottom: 0.8, Delay: 0.1,
             Alpha: 0.32)), ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 16d, Random: random, Delay: 0.3)));
    }

    private static ArtSpec ProtractorHalo(ArtOptions options)
    {
        var cx = options.Cx;
        var cy = options.Cy;
        var radius = options.Radius;
        var delay = options.Delay ?? 0d;
        var alpha = options.Alpha ?? 0.5;
        var startAngle = Math.PI * 0.04;
        var endAngle = Math.PI * 0.96;
        var inner = radius * 0.62;
        var paths = new List<RawPath>(new RawPath[] { new RawPath(Points: ArcPoints(cx, cy, radius, endAngle, startAngle,
             96d), Width: 0.0016, Alpha: alpha, Delay: delay, Span: 0.45), new RawPath(Points: ArcPoints(cx, cy,
             inner, startAngle, endAngle, 72d), Width: 0.0013, Alpha: alpha * 0.8, Delay: delay + 0.08, Span: 0.4),
             new RawPath(Points: ArcPoints(cx, cy, radius * 1.18, startAngle + 0.1, endAngle - 0.1, 80d), Width: 0.0011,
             Alpha: alpha * 0.45, Delay: delay + 0.2, Span: 0.4, Dash: new double[] { 0.004, 0.009 }) });
        var step = options.SpokeStep ?? Math.PI / 12d;
        var nodes = new List<RawNode>(new RawNode[] {  });
        var index = 0d;
        for (var a = Math.PI / 2d - step * 5d; a <= Math.PI / 2d + step * 5d + 0.000001; a += step)
        {
            var longStroke = index % 2d == 0d;
            var r0 = inner * 0.2;
            var r1 = radius * (longStroke ? 1.12 : 1.02);
            paths.Add(new RawPath(Points: Line(new double[] { cx + Math.Cos(a) * r0, cy + Math.Sin(a) * r0 }, new double[] { cx + Math.Cos(a) * r1,
                 cy + Math.Sin(a) * r1 }), Width: longStroke ? 0.0013 : 0.0009, Alpha: alpha * (longStroke ? 0.7 : 0.45),
                 Delay: delay + 0.12 + Math.Abs(a - Math.PI / 2d) * 0.12, Span: 0.3));
            if (longStroke)
            {
                nodes.Add(new RawNode(At: new double[] { cx + Math.Cos(a) * radius, cy + Math.Sin(a) * radius },
                     Size: 0.022, Delay: delay + 0.45, TwinklePhase: index * 1.7));
            }
            index += 1d;
        }
        for (var a = startAngle; a <= endAngle; a += Math.PI / 72d)
        {
            paths.Add(new RawPath(Points: Line(new double[] { cx + Math.Cos(a) * radius, cy + Math.Sin(a) * radius },
                 new double[] { cx + Math.Cos(a) * radius * 0.975, cy + Math.Sin(a) * radius * 0.975 }), Width: 0.0008,
                 Alpha: alpha * 0.4, Delay: delay + 0.25 + (a - startAngle) * 0.05, Span: 0.15));
        }
        return new ArtSpec(Paths: paths.ToArray(), Nodes: nodes.ToArray());
    }

    private static double[][] ArcPoints(double cx, double cy, double r, double startAngle, double endAngle, double steps = 64d + 0d)
    {
        return Enumerable.Range(0, (int)(steps + 1d)).Select((i) => {      var a = startAngle + (endAngle - startAngle) * i / steps;
    return new double[] { cx + Math.Cos(a) * r, cy + Math.Sin(a) * r }; }).ToArray();
    }

    private static double[][] Line(double[] a, double[] b)
    {
        return new double[][] { a, b };
    }

    private static ArtSpec ViewfinderFrame(ArtOptions options)
    {
        var aspect = options.Aspect;
        var top = options.Top;
        var bottom = options.Bottom;
        var left = options.Left * aspect;
        var right = options.Right * aspect;
        var delay = options.Delay ?? 0d;
        var alpha = options.Alpha ?? 0.3;
        var corner = 0.03;
        var paths = new List<RawPath>(new RawPath[] { new RawPath(Points: new double[][] { new double[] { left,
             top }, new double[] { right, top }, new double[] { right, bottom }, new double[] { left, bottom },
             new double[] { left, top } }, Width: 0.0009, Alpha: alpha * 0.55, Delay: delay, Span: 0.6) });
        Each(new double[][][] { new double[][] { new double[] { left, top + corner }, new double[] { left, top },
             new double[] { left + corner, top } }, new double[][] { new double[] { right - corner, top }, new double[] { right,
             top }, new double[] { right, top + corner } }, new double[][] { new double[] { right, bottom - corner },
             new double[] { right, bottom }, new double[] { right - corner, bottom } }, new double[][] { new double[] { left + corner,
             bottom }, new double[] { left, bottom }, new double[] { left, bottom - corner } } }, (points, i) => paths.Add(new RawPath(Points: points,
             Width: 0.0018, Alpha: alpha, Delay: delay + 0.1 + i * 0.05, Span: 0.2)));
        var ticks = 12d;
        for (var i = 1d; i < ticks; i += 1d)
        {
            var x = left + (right - left) * i / ticks;
            var y = top + (bottom - top) * i / ticks;
            var len = i % 3d == 0d ? 0.014 : 0.007;
            paths.Add(new RawPath(Points: Line(new double[] { x, top }, new double[] { x, top + len }), Width: 0.0008,
                 Alpha: alpha * 0.6, Delay: delay + 0.3 + i * 0.01, Span: 0.1));
            paths.Add(new RawPath(Points: Line(new double[] { x, bottom }, new double[] { x, bottom - len }), Width: 0.0008,
                 Alpha: alpha * 0.6, Delay: delay + 0.3 + i * 0.01, Span: 0.1));
            paths.Add(new RawPath(Points: Line(new double[] { left, y }, new double[] { left + len, y }), Width: 0.0008,
                 Alpha: alpha * 0.6, Delay: delay + 0.3 + i * 0.01, Span: 0.1));
            paths.Add(new RawPath(Points: Line(new double[] { right, y }, new double[] { right - len, y }), Width: 0.0008,
                 Alpha: alpha * 0.6, Delay: delay + 0.3 + i * 0.01, Span: 0.1));
        }
        Each(new double[] { left + (right - left) * 0.14, right - (right - left) * 0.14 }, (x, i) => paths.Add(new RawPath(Points: Line(new double[] { x,
             top + 0.06 }, new double[] { x, bottom - 0.06 }), Width: 0.001, Alpha: alpha * 0.5, Delay: delay + 0.35 + i * 0.05,
             Span: 0.4, Dash: new double[] { 0.003, 0.012 })));
        return new ArtSpec(Paths: paths.ToArray(), Nodes: new RawNode[] {  });
    }

    private static ArtSpec ScatteredSparks(ArtOptions options)
    {
        var coords1 = options.Region ?? new double[] { 0.05, 0.08, 0.95, 0.92 };
        var x0 = coords1[0];
        var y0 = coords1[1];
        var x1 = coords1[2];
        var y1 = coords1[3];
        return new ArtSpec(Paths: new RawPath[] {  }, Nodes: Enumerable.Range(0, (int)(options.Count)).Select((i) => new RawNode(At: new double[] { (x0 + (x1 - x0) * options.Random!()) * options.Aspect,
             y0 + (y1 - y0) * options.Random!() }, Size: 0.006 + options.Random!() * 0.012, Delay: (options.Delay ?? 0d) + options.Random!() * 0.5,
             TwinklePhase: i * 2.399)).ToArray());
    }

    private static ArtSpec ZenithFan(ArtContext context)
    {
        return StandardArt(context);
    }

    private static ArtSpec ZenithHalo(ArtContext context)
    {
        return MergeSpecs(ProtractorHalo(new ArtOptions(Cx: context.Aspect * 0.5, Cy: 0.03, Radius: 0.42, Alpha: 0.7,
             SpokeStep: Math.PI / 18d)), ProtractorHalo(new ArtOptions(Cx: context.Aspect * 0.5, Cy: 0.03, Radius: 0.24,
             Alpha: 0.4, Delay: 0.2)), ScatteredSparks(new ArtOptions(Aspect: context.Aspect, Count: 20d, Random: context.Random,
             Delay: 0.3)));
    }

    private static ArtSpec ZenithDrift(ArtContext context)
    {
        return StandardArt(context);
    }

    private static ArtSpec ZenithTwin(ArtContext context)
    {
        return MergeSpecs(ViewfinderFrame(new ArtOptions(Aspect: context.Aspect, Left: 0.07, Top: 0.21, Right: 0.93,
             Bottom: 0.8, Alpha: 0.32)), ScatteredSparks(new ArtOptions(Aspect: context.Aspect, Count: 18d, Random: context.Random,
             Delay: 0.2)));
    }

    private static ArtSpec ZenithRain(ArtContext context)
    {
        return StandardArt(context);
    }

    private static ArtSpec ZenithWell(ArtContext context)
    {
        return new ArtSpec(Paths: new RawPath[] { new RawPath(Points: Ellipse(context.Aspect * 0.5, 0.8, 0.26,
             0.05), Width: 0.0018, Alpha: 0.7, Delay: 0.1, Span: 0.5), new RawPath(Points: Ellipse(context.Aspect * 0.5,
             0.8, 0.17, 0.032), Width: 0.0012, Alpha: 0.45, Delay: 0.2, Span: 0.4, Dash: new double[] { 0.004,
             0.008 }) }, Nodes: new RawNode[] { new RawNode(At: new double[] { context.Aspect * 0.5, 0.8 }, Size: 0.03,
             Delay: 0.3, TwinklePhase: 0d) });
    }

    private static double[][] Ellipse(double cx, double cy, double rx, double ry, double steps = 96d)
    {
        return ArcPoints(0d, 0d, 1d, 0d, Math.PI * 2d, steps).Select((pair1) => { var x = pair1[0]; var y = pair1[1]; return new double[] { cx + x * rx,
             cy + y * ry }; }).ToArray();
    }

    private static ArtSpec ZenithCrown(ArtContext context)
    {
        return StandardArt(context);
    }

    private static ArtSpec ZenithDescent(ArtContext context)
    {
        return StandardArt(context);
    }

    private static ArtSpec ZenithEmber(ArtContext context)
    {
        return StandardArt(context);
    }

    private static ArtSpec LatticeBlinds(ArtContext context)
    {
        return MergeSpecs(BlindsWindow(new ArtOptions(X: context.Aspect * 0.03, Y: 0.02, W: context.Aspect * 0.16,
             H: 0.26, Slats: 9d, Alpha: 0.5)), Sparks3()(context));
    }

    private static ArtSpec BlindsWindow(ArtOptions options)
    {
        var x = options.X;
        var y = options.Y;
        var w = options.W;
        var h = options.H;
        var slats = options.Slats;
        var delay = options.Delay ?? 0d;
        var alpha = options.Alpha ?? 0.5;
        var paths = new List<RawPath>(new RawPath[] { new RawPath(Points: new double[][] { new double[] { x, y },
             new double[] { x + w, y }, new double[] { x + w, y + h }, new double[] { x, y + h }, new double[] { x,
             y } }, Width: 0.0018, Alpha: alpha, Delay: delay, Span: 0.5) });
        for (var i = 1d; i < slats; i += 1d)
        {
            var sy = y + h * i / slats;
            paths.Add(new RawPath(Points: Line(new double[] { x, sy }, new double[] { x + w, sy }), Width: 0.001,
                 Alpha: alpha * 0.6, Delay: delay + 0.1 + i * 0.03, Span: 0.2));
        }
        return new ArtSpec(Paths: paths.ToArray(), Nodes: new RawNode[] { new RawNode(At: new double[] { x + w,
             y + h }, Size: 0.018, Delay: delay + 0.4, TwinklePhase: 1d) });
    }

    private static Func<ArtContext, ArtSpec> Sparks3(double[]? region = null)
    {
        return (context1) => { var aspect = context1.Aspect; var random = context1.Random; return ScatteredSparks(new ArtOptions(Aspect: aspect,
             Count: 14d, Random: random, Delay: 0.3, Region: region ?? new double[] { 0.3, 0.3, 0.95, 0.9 })); };
    }

    private static ArtSpec LatticeCross(ArtContext context)
    {
        return MergeSpecs(CrossWindow(context.Aspect * 0.8, 0.01, context.Aspect * 0.16, 0.26), Sparks3(new double[] { 0.05,
             0.3, 0.7, 0.9 })(context));
    }

    private static ArtSpec CrossWindow(double x, double y, double w, double h, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Path(new double[][] { new double[] { x, y }, new double[] { x + w,
             y }, new double[] { x + w, y + h }, new double[] { x, y + h }, new double[] { x, y } }, new ArtStyle(Width: 0.002,
             Alpha: 0.55).Overlay(style)), Segment(new double[] { x + w / 2d, y }, new double[] { x + w / 2d, y + h },
             new ArtStyle(Width: 0.0014, Alpha: 0.45, Delay: (style.Delay ?? 0d) + 0.15)), Segment(new double[] { x,
             y + h / 2d }, new double[] { x + w, y + h / 2d }, new ArtStyle(Width: 0.0014, Alpha: 0.45, Delay: (style.Delay ?? 0d) + 0.2)) },
             Nodes: new RawNode[] { Node(new double[] { x + w / 2d, y + h / 2d }, 0.02, (style.Delay ?? 0d) + 0.4) });
    }

    private static RawPath Segment(double[] a, double[] b, ArtStyle style = default)
    {
        return Path(new double[][] { a, b }, style);
    }

    private static RawNode Node(double[] at, double size = 0.018, double delay = 0.4, double twinklePhase = 0d)
    {
        return new RawNode(At: at, Size: size, Delay: delay, TwinklePhase: twinklePhase);
    }

    private static ArtSpec LatticeArch(ArtContext context)
    {
        return MergeSpecs(ArchWindow1(context.Aspect * 0.08, -0.06, context.Aspect * 0.12, 0.32), Sparks3()(context));
    }

    private static ArtSpec ArchWindow1(double x, double y, double w, double h, ArtStyle style = default)
    {
        var r = w / 2d;
        var top = y + r;
        return new ArtSpec(Paths: new RawPath[] { Path((double[][])[new double[] { x, y + h }, new double[] { x,
             top }, .. ArcPoints(x + r, top, r, Math.PI, Math.Tau, 40d), new double[] { x + w, y + h }, new double[] { x,
             y + h }], new ArtStyle(Width: 0.0018, Alpha: 0.55).Overlay(style)), Segment(new double[] { x + r,
             y }, new double[] { x + r, y + h }, new ArtStyle(Width: 0.001, Alpha: 0.35, Delay: (style.Delay ?? 0d) + 0.2)) },
             Nodes: new RawNode[] { Node(new double[] { x + r, y + 0.01 }, 0.018, (style.Delay ?? 0d) + 0.4) });
    }

    private static ArtSpec LatticeRose(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return MergeSpecs(RoseWindow(aspect * 0.5, 0.08, 0.12), ScatteredSparks(new ArtOptions(Aspect: aspect,
             Count: 16d, Random: random, Delay: 0.3)));
    }

    private static ArtSpec RoseWindow(double cx, double cy, double r, ArtStyle style = default)
    {
        return Merge(Concentric(cx, cy, new double[] { r, r * 0.62, r * 0.22 }, new ArtStyle(Width: 0.0016, Alpha: 0.55).Overlay(style)),
             Rays(cx, cy, r * 0.22, r, 12d, 0d, Math.Tau, new ArtStyle(Delay: (style.Delay ?? 0d) + 0.2)), new ArtSpec(Paths: Enumerable.Range(0,
             (int)(12d)).Select((i) => {      var a = i / 12d * Math.Tau;
    return Circle(cx + Math.Cos(a) * r * 0.8, cy + Math.Sin(a) * r * 0.8, r * 0.14, new ArtStyle(Width: 0.0009,
         Alpha: 0.35, Delay: (style.Delay ?? 0d) + 0.35 + i * 0.02)); }).ToArray(), Nodes: new RawNode[] { Node(new double[] { cx,
         cy }, 0.028, (style.Delay ?? 0d) + 0.5) }));
    }

    private static ArtSpec Concentric(double cx, double cy, double[] radii, ArtStyle style = default)
    {
        return new ArtSpec(Paths: radii.Select((r, i) => Circle(cx, cy, r, new ArtStyle(Width: 0.0011, Alpha: 0.45).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + i * 0.06)))).ToArray(),
             Nodes: new RawNode[] {  });
    }

    private static RawPath Circle(double cx, double cy, double r, ArtStyle style = default)
    {
        return Path(EllipsePath(cx, cy, r, r), style);
    }

    private static double[][] EllipsePath(double cx, double cy, double rx, double ry, double rotation = 0d, double startAngle = 0d,
         double endAngle = Math.Tau, double steps = 96d)
    {
        var cos = Math.Cos(rotation);
        var sin = Math.Sin(rotation);
        return ArcPoints(0d, 0d, 1d, startAngle, endAngle, steps).Select((pair1) => { var x = pair1[0]; var y = pair1[1]; return new double[] { cx + x * rx * cos - y * ry * sin,
             cy + x * rx * sin + y * ry * cos }; }).ToArray();
    }

    private static ArtSpec Rays(double cx, double cy, double r0, double r1, double count, double startAngle = 0d,
         double endAngle = Math.Tau, ArtStyle style = default)
    {
        return new ArtSpec(Paths: Enumerable.Range(0, (int)(count)).Select((i) => {      var a = startAngle + (endAngle - startAngle) * (i + (endAngle - startAngle >= Math.Tau - 0.000001 ? 0d : 0.5)) / count;
    return Segment(new double[] { cx + Math.Cos(a) * r0, cy + Math.Sin(a) * r0 }, new double[] { cx + Math.Cos(a) * r1,
         cy + Math.Sin(a) * r1 }, new ArtStyle(Width: 0.001, Alpha: 0.4).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + i / count * 0.3,
         Span: style.Span ?? 0.2))); }).ToArray(), Nodes: new RawNode[] {  });
    }

    private static ArtSpec LatticeSlit(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return MergeSpecs(DoorSlit(aspect * 0.1, 0.08, 0.86, 0.012), ScatteredSparks(new ArtOptions(Aspect: aspect,
             Count: 10d, Random: random, Delay: 0.3, Region: new double[] { 0.2, 0.2, 0.95, 0.9 })));
    }

    private static ArtSpec DoorSlit(double cx, double top, double bottom, double gap, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Segment(new double[] { cx - gap / 2d, top }, new double[] { cx - gap / 2d,
             bottom }, new ArtStyle(Width: 0.0018, Alpha: 0.55).Overlay(style)), Segment(new double[] { cx + gap / 2d,
             top }, new double[] { cx + gap / 2d, bottom }, new ArtStyle(Width: 0.0018, Alpha: 0.55).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + 0.05))),
             Segment(new double[] { cx - gap / 2d - 0.25, bottom }, new double[] { cx + gap / 2d + 0.25, bottom },
             new ArtStyle(Width: 0.001, Alpha: 0.35, Delay: (style.Delay ?? 0d) + 0.2)) }, Nodes: new RawNode[] { Node(new double[] { cx,
             top + 0.02 }, 0.02, (style.Delay ?? 0d) + 0.4) });
    }

    private static ArtSpec LatticeShoji(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return MergeSpecs(GridPanel(aspect * 0.02, 0.06, aspect * 0.18, 0.4, 3d, 5d), ScatteredSparks(new ArtOptions(Aspect: aspect,
             Count: 10d, Random: random, Delay: 0.3)));
    }

    private static ArtSpec GridPanel(double x, double y, double w, double h, double cols, double rows, bool diagonal = false,
         ArtStyle style = default)
    {
        var paths = new List<RawPath>(new RawPath[] { Path(new double[][] { new double[] { x, y }, new double[] { x + w,
             y }, new double[] { x + w, y + h }, new double[] { x, y + h }, new double[] { x, y } }, new ArtStyle(Width: 0.0018,
             Alpha: 0.5).Overlay(style)) });
        var inner = new ArtStyle(Width: 0.0009, Alpha: 0.32, Delay: (style.Delay ?? 0d) + 0.15, Span: 0.25);
        if (diagonal)
        {
            var n = cols + rows;
            for (var i = 1d; i < n; i += 1d)
            {
                var t = i / n;
                paths.Add(Segment(new double[] { x + w * Math.Min(1d, t * 2d), y + h * Math.Max(0d, t * 2d - 1d) },
                     new double[] { x + w * Math.Max(0d, t * 2d - 1d), y + h * Math.Min(1d, t * 2d) }, inner));
                paths.Add(Segment(new double[] { x + w * (1d - Math.Min(1d, t * 2d)), y + h * Math.Max(0d, t * 2d - 1d) },
                     new double[] { x + w * (1d - Math.Max(0d, t * 2d - 1d)), y + h * Math.Min(1d, t * 2d) }, inner));
            }
        }
        else
        {
            for (var i = 1d; i < cols; i += 1d)
            {
                paths.Add(Segment(new double[] { x + w * i / cols, y }, new double[] { x + w * i / cols, y + h }, inner));
            }
            for (var j = 1d; j < rows; j += 1d)
            {
                paths.Add(Segment(new double[] { x, y + h * j / rows }, new double[] { x + w, y + h * j / rows }, inner));
            }
        }
        return new ArtSpec(Paths: paths.ToArray(), Nodes: new RawNode[] {  });
    }

    private static ArtSpec LatticeGrille(ArtContext context)
    {
        return MergeSpecs(GridPanel(context.Aspect * 0.02, 0.02, context.Aspect * 0.16, 0.26, 4d, 4d, true), Sparks3()(context));
    }

    private static ArtSpec LatticeSweep(ArtContext context)
    {
        return MergeSpecs(BlindsWindow(new ArtOptions(X: context.Aspect * 0.03, Y: 0.02, W: context.Aspect * 0.16,
             H: 0.26, Slats: 8d, Alpha: 0.45)), Sparks3()(context));
    }

    private static ArtSpec LatticeKomorebi(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Canopy(aspect, random), ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 12d, Random: random, Delay: 0.3)));
    }

    private static ArtSpec Canopy(double aspect, Func<double> random, ArtStyle style = default)
    {
        var paths = new List<RawPath>(new RawPath[] {  });
        void grow(double x, double y, double angle, double length, double depth, double delay)
        {
            var x1 = x + Math.Cos(angle) * length;
            var y1 = y + Math.Sin(angle) * length;
            paths.Add(Segment(new double[] { x, y }, new double[] { x1, y1 }, new ArtStyle(Width: 0.0008 + depth * 0.0005,
                 Alpha: 0.3 + depth * 0.08, Delay: delay, Span: 0.2)));
            if (depth <= 0d)
            {
                return;
            }
            grow(x1, y1, angle - 0.35 - random() * 0.3, length * 0.72, depth - 1d, delay + 0.08);
            grow(x1, y1, angle + 0.35 + random() * 0.3, length * 0.72, depth - 1d, delay + 0.08);
        }
        Each(new double[] { 0.08, 0.35, 0.65, 0.92 }, (fx, i) => grow(fx * aspect, -0.02, Math.PI / 2d + (random() - 0.5) * 0.6,
             0.14, 4d, (style.Delay ?? 0d) + i * 0.05));
        return new ArtSpec(Paths: paths.ToArray(), Nodes: new RawNode[] {  });
    }

    private static ArtSpec LatticeNave(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return MergeSpecs(TallWindows(aspect * 0.05, aspect * 0.95, -0.08, 0.26, 4d), ScatteredSparks(new ArtOptions(Aspect: aspect,
             Count: 18d, Random: random, Delay: 0.3)));
    }

    private static ArtSpec TallWindows(double x0, double x1, double y, double h, double count, ArtStyle style = default)
    {
        return Merge((ArtSpec[])[.. Enumerable.Range(0, (int)(count)).Select((i) => {      var w = (x1 - x0) / count * 0.45;
    var x = x0 + (x1 - x0) * (i + 0.5) / count - w / 2d;
    return ArchWindow1(x, y, w, h, new ArtStyle(Alpha: 0.45).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + i * 0.07))); }).ToArray()]);
    }

    private static ArtSpec PrismSplit(ArtContext context)
    {
        return MergeSpecs(PrismTriangle(new ArtOptions(Cx: context.Aspect * 0.42, Cy: 0.42, Size: 0.2, Alpha: 0.8)), Sparks1(context));
    }

    private static ArtSpec PrismTriangle(ArtOptions options)
    {
        var cx = options.Cx;
        var cy = options.Cy;
        var size = options.Size;
        var h = size * Math.Sqrt(3d) / 2d;
        var top = new double[] { cx, cy - h * 2d / 3d };
        var left = new double[] { cx - size / 2d, cy + h / 3d };
        var right = new double[] { cx + size / 2d, cy + h / 3d };
        var alpha = options.Alpha ?? 0.7;
        var delay = options.Delay ?? 0d;
        return new ArtSpec(Paths: new RawPath[] { new RawPath(Points: new double[][] { top, right, left, top },
             Width: 0.0022, Alpha: alpha, Delay: delay, Span: 0.5), new RawPath(Points: new double[][] { top, new double[] { cx,
             cy + h / 3d } }, Width: 0.0008, Alpha: alpha * 0.4, Delay: delay + 0.3, Span: 0.3, Dash: new double[] { 0.004,
             0.008 }) }, Nodes: new double[][] { top, left, right }.Select((at, i) => new RawNode(At: at, Size: 0.02,
             Delay: delay + 0.4 + i * 0.05, TwinklePhase: i * 1.3)).ToArray());
    }

    private static ArtSpec Sparks1(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 16d, Random: random, Delay: 0.3));
    }

    private static ArtSpec PrismBand(ArtContext context)
    {
        return StandardArt(context);
    }

    private static ArtSpec PrismFringe(ArtContext context)
    {
        return StandardArt(context);
    }

    private static ArtSpec PrismShard(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Shards(aspect, random, 8d), ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 18d, Random: random, Delay: 0.3)));
    }

    private static ArtSpec Shards(double aspect, Func<double> random, double count, ArtStyle style = default)
    {
        return new ArtSpec(Paths: Enumerable.Range(0, (int)(count)).Select((i) => {      var cx = (0.1 + random() * 0.8) * aspect;
    var cy = 0.12 + random() * 0.76;
    var r = 0.025 + random() * 0.05;
    var a = random() * Math.Tau;
    var points = new double[] { 0d, 1d, 2d, 0d }.Select((k) => new double[] { cx + Math.Cos(a + k * Math.Tau / 3d) * r,
         cy + Math.Sin(a + k * Math.Tau / 3d) * r * (0.7 + random() * 0.6) }).ToArray();
    return Path(points, new ArtStyle(Width: 0.0014, Alpha: 0.5).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + i * 0.04,
         Span: 0.25))); }).ToArray(), Nodes: new RawNode[] {  });
    }

    private static ArtSpec PrismLines(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(SpectrumLines(aspect * 0.12, aspect * 0.88, 0.84, 0.16, random, 18d), ScatteredSparks(new ArtOptions(Aspect: aspect,
             Count: 10d, Random: random, Delay: 0.3)));
    }

    private static ArtSpec SpectrumLines(double x0, double x1, double y, double h, Func<double> random, double count, ArtStyle style = default)
    {
        return new ArtSpec(Paths: (RawPath[])[Segment(new double[] { x0, y + h / 2d }, new double[] { x1, y + h / 2d },
             new ArtStyle(Width: 0.001, Alpha: 0.35).Overlay(style)), .. Enumerable.Range(0, (int)(count)).Select((i) => {      var x = x0 + (x1 - x0) * (0.05 + 0.9 * random());
    var k = 0.3 + random() * 0.7;
    return Segment(new double[] { x, y + h / 2d }, new double[] { x, y + h / 2d - h * k }, new ArtStyle(Width: 0.0012 + random() * 0.0012,
         Alpha: 0.4 + k * 0.3, Delay: (style.Delay ?? 0d) + 0.1 + i * 0.03, Span: 0.2)); }).ToArray()], Nodes: new RawNode[] {  });
    }

    private static ArtSpec PrismMerge(ArtContext context)
    {
        return MergeSpecs(PrismTriangle(new ArtOptions(Cx: context.Aspect * 0.34, Cy: 0.46, Size: 0.12, Alpha: 0.6)), Sparks1(context));
    }

    private static ArtSpec PrismCube(ArtContext context)
    {
        return Merge(CubeSplitter(context.Aspect * 0.42, 0.34, 0.08), ScatteredSparks(new ArtOptions(Aspect: context.Aspect,
             Count: 12d, Random: context.Random, Delay: 0.3)));
    }

    private static ArtSpec CubeSplitter(double cx, double cy, double size, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Path(new double[][] { new double[] { cx - size / 2d, cy - size / 2d },
             new double[] { cx + size / 2d, cy - size / 2d }, new double[] { cx + size / 2d, cy + size / 2d },
             new double[] { cx - size / 2d, cy + size / 2d }, new double[] { cx - size / 2d, cy - size / 2d } },
             new ArtStyle(Width: 0.002, Alpha: 0.6).Overlay(style)), Segment(new double[] { cx - size / 2d, cy + size / 2d },
             new double[] { cx + size / 2d, cy - size / 2d }, new ArtStyle(Width: 0.0012, Alpha: 0.45, Delay: (style.Delay ?? 0d) + 0.2)) },
             Nodes: new RawNode[] { Node(new double[] { cx, cy }, 0.022, (style.Delay ?? 0d) + 0.35) });
    }

    private static ArtSpec PrismWheel(ArtContext context)
    {
        return MergeSpecs(PrismTriangle(new ArtOptions(Cx: context.Aspect * 0.5, Cy: 0.1, Size: 0.1, Alpha: 0.6)), Sparks1(context));
    }

    private static ArtSpec PrismDroplet(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(RainbowArcs(aspect * 0.5, 1.02, 0.62), ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 12d,
             Random: random, Delay: 0.3)));
    }

    private static ArtSpec RainbowArcs(double cx, double cy, double r, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Path(ArcPoints(cx, cy, r, Math.PI * 1.08, Math.PI * 1.92, 72d),
             new ArtStyle(Width: 0.0018, Alpha: 0.5).Overlay(style)), Path(ArcPoints(cx, cy, r * 1.18, Math.PI * 1.1,
             Math.PI * 1.9, 72d), new ArtStyle(Width: 0.001, Alpha: 0.3, Delay: (style.Delay ?? 0d) + 0.15, Dash: new double[] { 0.006,
             0.01 })), Circle(cx, cy - r * 0.4, 0.03, new ArtStyle(Width: 0.0012, Alpha: 0.45, Delay: (style.Delay ?? 0d) + 0.3)) },
             Nodes: new RawNode[] {  });
    }

    private static ArtSpec PrismSweep(ArtContext context)
    {
        return StandardArt(context);
    }

    private static ArtSpec CausticPool(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return new ArtSpec(Paths: new RawPath[] { new RawPath(Points: Ellipse(aspect * 0.5, 0.82, aspect * 0.42,
             0.14), Width: 0.0014, Alpha: 0.4, Delay: 0.1, Span: 0.6) }, Nodes: Sparks4()(new ArtOptions(Aspect: aspect,
             Random: random)).Nodes);
    }

    private static Func<ArtContext, ArtSpec> Sparks4(double count = 10d)
    {
        return (context1) => { var aspect = context1.Aspect; var random = context1.Random; return ScatteredSparks(new ArtOptions(Aspect: aspect,
             Count: count, Random: random, Delay: 0.3)); };
    }

    private static ArtSpec CausticCup(ArtContext context)
    {
        return Merge(GlassCup(context.Aspect * 0.24, 0.52, 0.1, 0.2), Sparks4()(context));
    }

    private static ArtSpec GlassCup(double cx, double top, double w, double h, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Path(EllipsePath(cx, top, w / 2d, w * 0.12), new ArtStyle(Width: 0.0016,
             Alpha: 0.5).Overlay(style)), Path(new double[][] { new double[] { cx - w / 2d, top }, new double[] { cx - w * 0.4,
             top + h }, new double[] { cx + w * 0.4, top + h }, new double[] { cx + w / 2d, top } }, new ArtStyle(Width: 0.0016,
             Alpha: 0.5, Delay: (style.Delay ?? 0d) + 0.1)), Path(EllipsePath(cx, top + h, w * 0.4, w * 0.09, 0d,
             0d, Math.PI), new ArtStyle(Width: 0.001, Alpha: 0.35, Delay: (style.Delay ?? 0d) + 0.2)) }, Nodes: new RawNode[] { Node(new double[] { cx - w * 0.3,
             top + h * 0.3 }, 0.016, (style.Delay ?? 0d) + 0.35) });
    }

    private static ArtSpec CausticRipple(ArtContext context)
    {
        return Merge(Ripples(context.Aspect * 0.5, 0.8, 0.34, 5d), Sparks4()(context));
    }

    private static ArtSpec Ripples(double cx, double cy, double r, double count, ArtStyle style = default)
    {
        return new ArtSpec(Paths: Enumerable.Range(0, (int)(count)).Select((i) => Path(EllipsePath(cx, cy, r * (i + 1d) / count,
             r * 0.3 * (i + 1d) / count), new ArtStyle(Width: 0.0012, Alpha: 0.5 - i * 0.07).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + i * 0.08)))).ToArray(),
             Nodes: new RawNode[] { Node(new double[] { cx, cy }, 0.02, (style.Delay ?? 0d) + 0.3) });
    }

    private static ArtSpec CausticSurface(ArtContext context)
    {
        return Merge(Waterline(context.Aspect, 0.1, 0.012, 7d), Sparks4(14d)(context));
    }

    private static ArtSpec Waterline(double aspect, double y, double amplitude, double waves, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Path(Enumerable.Range(0, (int)(121d)).Select((i) => {      return new double[] { i / 120d * aspect,
             y + Math.Sin(i / 120d * waves * Math.Tau) * amplitude }; }).ToArray(), new ArtStyle(Width: 0.0014,
             Alpha: 0.45).Overlay(style).Overlay(new ArtStyle(Span: 0.6))) }, Nodes: new RawNode[] {  });
    }

    private static ArtSpec CausticRing(ArtContext context)
    {
        return Merge(new ArtSpec(Paths: new RawPath[] { Circle(context.Aspect * 0.5, 0.5, 0.36, new ArtStyle(Width: 0.0024,
             Alpha: 0.6)), Circle(context.Aspect * 0.5, 0.5, 0.32, new ArtStyle(Width: 0.0009, Alpha: 0.3, Delay: 0.1)) },
             Nodes: new RawNode[] {  }), Sparks4()(context));
    }

    private static ArtSpec CausticBurn(ArtContext context)
    {
        return Merge(Magnifier(context.Aspect * 0.5, 0.2, 0.1), Sparks4(12d)(context));
    }

    private static ArtSpec Magnifier(double cx, double cy, double r, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Circle(cx, cy, r, new ArtStyle(Width: 0.0022, Alpha: 0.6).Overlay(style)),
             Circle(cx, cy, r * 0.9, new ArtStyle(Width: 0.0009, Alpha: 0.3, Delay: (style.Delay ?? 0d) + 0.1)),
             Segment(new double[] { cx + r * 0.7, cy + r * 0.7 }, new double[] { cx + r * 1.6, cy + r * 1.6 },
             new ArtStyle(Width: 0.004, Alpha: 0.5, Delay: (style.Delay ?? 0d) + 0.2)) }, Nodes: new RawNode[] {  });
    }

    private static ArtSpec CausticShimmer(ArtContext context)
    {
        return Merge(Waterline(context.Aspect, 0.86, 0.008, 9d), Sparks4()(context));
    }

    private static ArtSpec CausticCrystal(ArtContext context)
    {
        return Merge(Crystal(context.Aspect * 0.5, 0.26, 0.05), Sparks4(14d)(context));
    }

    private static ArtSpec Crystal(double cx, double cy, double r, ArtStyle style = default)
    {
        var outer = Enumerable.Range(0, (int)(7d)).Select((i) => new double[] { cx + Math.Cos(i * Math.Tau / 6d) * r,
             cy + Math.Sin(i * Math.Tau / 6d) * r * 1.3 }).ToArray();
        return new ArtSpec(Paths: (RawPath[])[Path(outer, new ArtStyle(Width: 0.002, Alpha: 0.55).Overlay(style)),
             .. new double[] { 0d, 1d, 2d }.Select((i) => Segment(outer[(int)(i)], outer[(int)(i + 3d)], new ArtStyle(Width: 0.0009,
             Alpha: 0.3, Delay: (style.Delay ?? 0d) + 0.15 + i * 0.05))).ToArray()], Nodes: outer[0..6].Where((_,
             i) => i % 2d == 0d).ToArray().Select((at, i) => Node(at, 0.016, (style.Delay ?? 0d) + 0.4, i)).ToArray());
    }

    private static ArtSpec CausticDrift(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        const double count = 8d;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: count, Random: random, Delay: 0.3));
    }

    private static ArtSpec CausticStorm(ArtContext context)
    {
        return Merge(Ripples(context.Aspect * 0.5, 0.82, 0.5, 4d), Sparks4(14d)(context));
    }

    private static ArtSpec OpticsConvex(ArtContext context)
    {
        return Merge((ArtSpec[])[Lens(context.Aspect * 0.42, .4, 0.3, true, context.Aspect), .. new double[] { 0.3,
             0.4, 0.5 }.Select((y, i) => RayArt(context.Aspect, new double[][] { new double[] { 0.02, y }, new double[] { 0.42,
             y }, new double[] { 0.7, .4 }, new double[] { 0.92, .4 + (.4 - y) * 0.8 } }, 0.2 + i * 0.08)).ToArray(),
             FocusMark(context.Aspect * 0.7, .4, new ArtStyle(Delay: 0.5)), Sparks2(context)]);
    }

    private static ArtSpec Lens(double cx, double cy, double h, bool convex, double aspect, ArtStyle style = default)
    {
        var bulge = h * 0.18;
        var top = new double[] { cx, cy - h / 2d };
        var bottom = new double[] { cx, cy + h / 2d };
        double[][] side(double sign) => CubicPoints(top, new double[] { cx + sign * (convex ? bulge : -bulge * 0.2) + (convex ? 0d : sign * bulge * 0.6),
             cy - h / 4d }, new double[] { cx + sign * (convex ? bulge : -bulge * 0.2) + (convex ? 0d : sign * bulge * 0.6),
             cy + h / 4d }, bottom, 32d);
        var outline = convex ? (double[][])[.. side(1d), .. side(-1d).Reverse().ToArray()] : (double[][])[new double[] { cx - bulge * 0.7,
             cy - h / 2d }, new double[] { cx + bulge * 0.7, cy - h / 2d }, .. CubicPoints(new double[] { cx + bulge * 0.7,
             cy - h / 2d }, new double[] { cx + bulge * 0.1, cy - h / 4d }, new double[] { cx + bulge * 0.1, cy + h / 4d },
             new double[] { cx + bulge * 0.7, cy + h / 2d }, 24d), new double[] { cx - bulge * 0.7, cy + h / 2d },
             .. CubicPoints(new double[] { cx - bulge * 0.7, cy + h / 2d }, new double[] { cx - bulge * 0.1, cy + h / 4d },
             new double[] { cx - bulge * 0.1, cy - h / 4d }, new double[] { cx - bulge * 0.7, cy - h / 2d }, 24d)];
        return new ArtSpec(Paths: new RawPath[] { Path(outline, new ArtStyle(Width: 0.002, Alpha: 0.6).Overlay(style)),
             Segment(new double[] { aspect * 0.05, cy }, new double[] { aspect * 0.95, cy }, new ArtStyle(Width: 0.0009,
             Alpha: 0.3, Delay: (style.Delay ?? 0d) + 0.1, Dash: new double[] { 0.008, 0.008 }, Span: 0.5)) },
             Nodes: new RawNode[] {  });
    }

    private static double[][] CubicPoints(double[] p0, double[] p1, double[] p2, double[] p3, double steps = 40d)
    {
        return Enumerable.Range(0, (int)(steps + 1d)).Select((i) => {      var t = i / steps;
    var u = 1d - t;
    var a = u * u * u;
    var b = 3d * u * u * t;
    var c = 3d * u * t * t;
    var d = t * t * t;
    return new double[] { a * p0[(int)(0d)] + b * p1[(int)(0d)] + c * p2[(int)(0d)] + d * p3[(int)(0d)], a * p0[(int)(1d)] + b * p1[(int)(1d)] + c * p2[(int)(1d)] + d * p3[(int)(1d)] }; }).ToArray();
    }

    private static ArtSpec RayArt(double aspect, double[][] points, double delay = 0.2)
    {
        return RayPath(points.Select((pair1) => { var x = pair1[0]; var y = pair1[1]; return new double[] { x * aspect,
             y }; }).ToArray(), new ArtStyle(Delay: delay));
    }

    private static ArtSpec RayPath(double[][] points, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Path(points, new ArtStyle(Width: 0.0014, Alpha: 0.6, Span: 0.5).Overlay(style)) },
             Nodes: new RawNode[] { Node(points[(int)(points.Length - 1d)], 0.016, (style.Delay ?? 0d) + (style.Span ?? 0.5),
             points.Length) });
    }

    private static ArtSpec FocusMark(double x, double y, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Segment(new double[] { x - 0.012, y }, new double[] { x + 0.012,
             y }, new ArtStyle(Width: 0.0012, Alpha: 0.55).Overlay(style)), Segment(new double[] { x, y - 0.012 },
             new double[] { x, y + 0.012 }, new ArtStyle(Width: 0.0012, Alpha: 0.55).Overlay(style)) }, Nodes: new RawNode[] { Node(new double[] { x,
             y }, 0.024, (style.Delay ?? 0d) + 0.3) });
    }

    private static ArtSpec Sparks2(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d, Random: random, Delay: 0.3, Region: new double[] { 0.05,
             0.05, 0.95, 0.6 }));
    }

    private static ArtSpec OpticsConcave(ArtContext context)
    {
        return Merge((ArtSpec[])[Lens(context.Aspect * 0.42, .4, 0.28, false, context.Aspect), .. new double[] { 0.32,
             0.48 }.Select((y, i) => Merge(RayArt(context.Aspect, new double[][] { new double[] { 0.02, y }, new double[] { 0.42,
             y }, new double[] { 0.62, y + (y - .4) * 2.2 } }, 0.2 + i * 0.1), new ArtSpec(Paths: new RawPath[] { Segment(new double[] { context.Aspect * 0.42,
             y }, new double[] { context.Aspect * 0.26, .4 }, new ArtStyle(Width: 0.0009, Alpha: 0.35, Delay: 0.5,
             Dash: new double[] { 0.005, 0.006 })) }, Nodes: new RawNode[] {  }))).ToArray(), FocusMark(context.Aspect * 0.26,
             .4, new ArtStyle(Delay: 0.6)), Sparks2(context)]);
    }

    private static ArtSpec OpticsMirror(ArtContext context)
    {
        return Merge(Mirror(context.Aspect * 0.5, 0.6, 0.6, 0d), RayArt(context.Aspect, new double[][] { new double[] { 0.12,
             0.08 }, new double[] { 0.5, 0.6 }, new double[] { 0.88, 0.08 } }), Sparks2(context));
    }

    private static ArtSpec Mirror(double cx, double cy, double length, double angle, ArtStyle style = default)
    {
        var dx = Math.Cos(angle) * length / 2d;
        var dy = Math.Sin(angle) * length / 2d;
        var nx = -Math.Sin(angle);
        var ny = Math.Cos(angle);
        var hatches = Enumerable.Range(0, (int)(10d)).Select((i) => {      var t = -0.45 + i / 9d * 0.9;
    var bx = cx + dx * 2d * t;
    var by = cy + dy * 2d * t;
    return Segment(new double[] { bx, by }, new double[] { bx + nx * 0.015 - dx * 0.04, by + ny * 0.015 - dy * 0.04 },
         new ArtStyle(Width: 0.0008, Alpha: 0.3, Delay: (style.Delay ?? 0d) + 0.2 + i * 0.01, Span: 0.1)); }).ToArray();
        return new ArtSpec(Paths: (RawPath[])[Segment(new double[] { cx - dx, cy - dy }, new double[] { cx + dx,
             cy + dy }, new ArtStyle(Width: 0.003, Alpha: 0.6).Overlay(style)), .. hatches, Segment(new double[] { cx,
             cy }, new double[] { cx - nx * length * 0.5, cy - ny * length * 0.5 }, new ArtStyle(Width: 0.0009,
             Alpha: 0.35, Delay: (style.Delay ?? 0d) + 0.25, Dash: new double[] { 0.006, 0.006 })), Path(ArcPoints(cx,
             cy, length * 0.12, Math.Atan2(-ny, -nx) - 0.5, Math.Atan2(-ny, -nx) + 0.5, 20d), new ArtStyle(Width: 0.0009,
             Alpha: 0.4, Delay: (style.Delay ?? 0d) + 0.35))], Nodes: new RawNode[] {  });
    }

    private static ArtSpec OpticsRefract(ArtContext context)
    {
        return Merge(InterfaceLine(context.Aspect, 0.5), RayArt(context.Aspect, new double[][] { new double[] { 0.18,
             0.05 }, new double[] { 0.46, 0.5 }, new double[] { 0.58, 0.98 } }), new ArtSpec(Paths: new RawPath[] { Segment(new double[] { context.Aspect * 0.46,
             0.18 }, new double[] { context.Aspect * 0.46, 0.82 }, new ArtStyle(Width: 0.0009, Alpha: 0.35, Delay: 0.4,
             Dash: new double[] { 0.006, 0.006 })) }, Nodes: new RawNode[] {  }), Sparks2(context));
    }

    private static ArtSpec InterfaceLine(double aspect, double y, ArtStyle style = default)
    {
        return new ArtSpec(Paths: (RawPath[])[Segment(new double[] { aspect * 0.06, y }, new double[] { aspect * 0.94,
             y }, new ArtStyle(Width: 0.002, Alpha: 0.55).Overlay(style).Overlay(new ArtStyle(Span: 0.5))), .. Enumerable.Range(0,
             (int)(24d)).Select((i) => {      var x = aspect * (0.08 + i / 23d * 0.84);
    return Segment(new double[] { x, y + 0.01 }, new double[] { x - 0.02, y + 0.04 }, new ArtStyle(Width: 0.0008,
         Alpha: 0.22, Delay: (style.Delay ?? 0d) + 0.2 + i * 0.01, Span: 0.1)); }).ToArray()], Nodes: new RawNode[] {  });
    }

    private static ArtSpec OpticsBench(ArtContext context)
    {
        return Merge((ArtSpec[])[.. new double[] { 0.3, 0.5, 0.7 }.Select((x, i) => Lens(context.Aspect * x, .4,
             0.16 + i % 2d * 0.04, i != 1d, context.Aspect, new ArtStyle(Delay: i * 0.1))).ToArray(), Ruler(context.Aspect * 0.06,
             context.Aspect * 0.94, 0.58, 40d, new ArtStyle(Delay: 0.3)), Sparks2(context)]);
    }

    private static ArtSpec Ruler(double x0, double x1, double y, double ticks, ArtStyle style = default)
    {
        return new ArtSpec(Paths: (RawPath[])[Segment(new double[] { x0, y }, new double[] { x1, y }, new ArtStyle(Width: 0.0016,
             Alpha: 0.5).Overlay(style).Overlay(new ArtStyle(Span: 0.5))), .. Enumerable.Range(0, (int)(ticks + 1d)).Select((i) => {      var x = x0 + (x1 - x0) * i / ticks;
    var longStroke = i % 5d == 0d;
    return Segment(new double[] { x, y }, new double[] { x, y + (longStroke ? 0.02 : 0.01) }, new ArtStyle(Width: 0.0008,
         Alpha: 0.4, Delay: (style.Delay ?? 0d) + 0.2 + i * 0.005, Span: 0.08)); }).ToArray()], Nodes: new RawNode[] {  });
    }

    private static ArtSpec OpticsPeriscope(ArtContext context)
    {
        return Merge(Mirror(context.Aspect * 0.3, 0.14, 0.14, Math.PI / 4d), Mirror(context.Aspect * 0.3, 0.84,
             0.14, Math.PI / 4d, new ArtStyle(Delay: 0.1)), RayArt(context.Aspect, new double[][] { new double[] { 0.98,
             0.14 }, new double[] { 0.3, 0.14 }, new double[] { 0.3, 0.84 }, new double[] { 0.98, 0.84 } }), Sparks2(context));
    }

    private static ArtSpec OpticsFiber(ArtContext context)
    {
        return Merge(Fiber(new double[][] { new double[] { context.Aspect * 0.04, 0.86 }, new double[] { context.Aspect * 0.4,
             0.95 }, new double[] { context.Aspect * 0.5, 0.1 }, new double[] { context.Aspect * 0.84, 0.2 } },
             0.012), Sparks2(context));
    }

    private static ArtSpec Fiber(double[][] points, double thickness, ArtStyle style = default)
    {
        var center = CubicPoints(points[0], points[1], points[2], points[3], 60d);
        double[][] offset(double sign) => center.Select((pair1, i) => { var x = pair1[0]; var y = pair1[1];     var coords2 = center[(int)(Math.Max(0d,
             i - 1d))];
    var nx0 = coords2[0];
    var ny0 = coords2[1];
    var coords3 = center[(int)(Math.Min(center.Length - 1d, i + 1d))];
    var nx1 = coords3[0];
    var ny1 = coords3[1];
    var dx = nx1 - nx0;
    var dy = ny1 - ny0;
    var len = Nonzero(Length(dx, dy), 1d);
    return new double[] { x - dy / len * thickness * sign, y + dx / len * thickness * sign }; }).ToArray();
        return new ArtSpec(Paths: new RawPath[] { Path(offset(1d), new ArtStyle(Width: 0.0014, Alpha: 0.5).Overlay(style).Overlay(new ArtStyle(Span: 0.6))),
             Path(offset(-1d), new ArtStyle(Width: 0.0014, Alpha: 0.5).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + 0.05,
             Span: 0.6))) }, Nodes: new RawNode[] { Node(center[(int)(center.Length - 1d)], 0.024, (style.Delay ?? 0d) + 0.6) });
    }

    private static ArtSpec OpticsPinhole(ArtContext context)
    {
        return Merge(PinholeBox(context.Aspect * 0.45 + 0.15, .4, 0.3, 0.3), Sparks2(context));
    }

    private static ArtSpec PinholeBox(double cx, double cy, double w, double h, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Path(new double[][] { new double[] { cx - w / 2d, cy - h / 2d },
             new double[] { cx + w / 2d, cy - h / 2d }, new double[] { cx + w / 2d, cy + h / 2d }, new double[] { cx - w / 2d,
             cy + h / 2d }, new double[] { cx - w / 2d, cy - h / 2d } }, new ArtStyle(Width: 0.0018, Alpha: 0.5).Overlay(style)),
             Segment(new double[] { cx - w / 2d - 0.25, cy - h * 0.35 }, new double[] { cx - w / 2d - 0.25, cy + h * 0.35 },
             new ArtStyle(Width: 0.0016, Alpha: 0.45, Delay: (style.Delay ?? 0d) + 0.1)), Segment(new double[] { cx + w / 2d - 0.02,
             cy + h * 0.28 }, new double[] { cx + w / 2d - 0.02, cy - h * 0.28 }, new ArtStyle(Width: 0.0014, Alpha: 0.4,
             Delay: (style.Delay ?? 0d) + 0.3, Dash: new double[] { 0.005, 0.005 })), Segment(new double[] { cx - w / 2d - 0.25,
             cy - h * 0.35 }, new double[] { cx + w / 2d - 0.02, cy + h * 0.28 }, new ArtStyle(Width: 0.0008, Alpha: 0.3,
             Delay: (style.Delay ?? 0d) + 0.2)), Segment(new double[] { cx - w / 2d - 0.25, cy + h * 0.35 }, new double[] { cx + w / 2d - 0.02,
             cy - h * 0.28 }, new ArtStyle(Width: 0.0008, Alpha: 0.3, Delay: (style.Delay ?? 0d) + 0.2)) }, Nodes: new RawNode[] { Node(new double[] { cx - w / 2d,
             cy }, 0.02, (style.Delay ?? 0d) + 0.3) });
    }

    private static ArtSpec OpticsTelescope(ArtContext context)
    {
        return Merge((ArtSpec[])[Lens(context.Aspect * 0.28, .4, 0.36, true, context.Aspect), Lens(context.Aspect * 0.72,
             .4, 0.12, true, context.Aspect, new ArtStyle(Delay: 0.1)), .. new double[] { 0.3, 0.5 }.Select((y,
             i) => RayArt(context.Aspect, new double[][] { new double[] { 0.02, y }, new double[] { 0.28, y },
             new double[] { 0.62, .4 }, new double[] { 0.72, .4 - (y - .4) * 0.3 }, new double[] { 0.98, .4 - (y - .4) * 0.3 } },
             0.2 + i * 0.1)).ToArray(), FocusMark(context.Aspect * 0.62, .4, new ArtStyle(Delay: 0.5)), Sparks2(context)]);
    }

    private static ArtSpec OpticsRaytrace(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        var art = new List<ArtSpec>(new ArtSpec[] {  });
        for (var k = 0d; k < 4d; k += 1d)
        {
            var points = Enumerable.Range(0, (int)(6d)).Select((i) => new double[] { 0.05 + i / 5d * 0.9, 0.08 + random() * 0.6 }).ToArray();
            art.Add(RayArt(aspect, points, 0.1 + k * 0.1));
        }
        return Merge((ArtSpec[])[.. art, ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 16d, Random: random, Delay: 0.3))]);
    }

    private static ArtSpec WaveSlits(ArtContext context)
    {
        return MergeSpecs(SlitBarrier(new ArtOptions(Cx: context.Aspect * 0.5, Y: 0.3, Width: context.Aspect * 0.5,
             Gap: 0.012, Separation: 0.08)), ViewfinderFrame(new ArtOptions(Aspect: context.Aspect, Left: 0.2,
             Top: 0.52, Right: 0.8, Bottom: 0.92, Delay: 0.2, Alpha: 0.28)), Sparks(context));
    }

    private static ArtSpec SlitBarrier(ArtOptions options)
    {
        var cx = options.Cx;
        var y = options.Y;
        var width = options.Width;
        var gap = options.Gap;
        var separation = options.Separation;
        var alpha = options.Alpha ?? 0.6;
        var delay = options.Delay ?? 0d;
        var a = cx - separation / 2d;
        var b = cx + separation / 2d;
        return new ArtSpec(Paths: new double[][] { new double[] { cx - width / 2d, a - gap / 2d }, new double[] { a + gap / 2d,
             b - gap / 2d }, new double[] { b + gap / 2d, cx + width / 2d } }.Select((pair1, i) => { var startAngle = pair1[0]; var endAngle = pair1[1]; return new RawPath(Points: Line(new double[] { startAngle,
             y }, new double[] { endAngle, y }), Width: 0.0026, Alpha: alpha, Delay: delay + i * 0.08, Span: 0.3); }).ToArray(),
             Nodes: new double[] { a, b }.Select((x, i) => new RawNode(At: new double[] { x, y }, Size: 0.022,
             Delay: delay + 0.35 + i * 0.05, TwinklePhase: i * 2d)).ToArray());
    }

    private static ArtSpec Sparks(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 12d, Random: random, Delay: 0.3));
    }

    private static ArtSpec WaveNewton(ArtContext context)
    {
        return Merge(Rings(context.Aspect * 0.5, 0.5, 0.4, 6d), Sparks(context));
    }

    private static ArtSpec Rings(double cx, double cy, double r, double count, ArtStyle style = default)
    {
        return Concentric(cx, cy, Enumerable.Range(0, (int)(count)).Select((i) => r * Math.Sqrt((i + 1d) / count)).ToArray(), style);
    }

    private static ArtSpec WaveAiry(ArtContext context)
    {
        return Merge(Rings(context.Aspect * 0.5, 0.4, 0.3, 4d, new ArtStyle(Alpha: 0.3)), Sparks(context));
    }

    private static ArtSpec WaveGrating(ArtContext context)
    {
        return Merge(Grating(context.Aspect * 0.5, 0.3, context.Aspect * 0.4, 16d), Sparks(context));
    }

    private static ArtSpec Grating(double cx, double y, double width, double slits, ArtStyle style = default)
    {
        return new ArtSpec(Paths: (RawPath[])[Segment(new double[] { cx - width / 2d, y }, new double[] { cx + width / 2d,
             y }, new ArtStyle(Width: 0.0022, Alpha: 0.55).Overlay(style)), .. Enumerable.Range(0, (int)(slits)).Select((i) => {      var x = cx - width * 0.3 + width * 0.6 * i / Math.Max(1d,
             slits - 1d);
    return Segment(new double[] { x, y - 0.01 }, new double[] { x, y + 0.01 }, new ArtStyle(Width: 0.0008, Alpha: 0.4,
         Delay: (style.Delay ?? 0d) + 0.15 + i * 0.01, Span: 0.1)); }).ToArray()], Nodes: new RawNode[] {  });
    }

    private static ArtSpec WaveSources(ArtContext context)
    {
        return Merge(TwoSources(context.Aspect * 0.5, 0.5, 0.14, 0.3), Sparks(context));
    }

    private static ArtSpec TwoSources(double cx, double cy, double separation, double r, ArtStyle style = default)
    {
        return Merge(Concentric(cx - separation / 2d, cy, new double[] { r * 0.25, r * 0.5, r * 0.75, r }, new ArtStyle(Alpha: 0.3).Overlay(style)),
             Concentric(cx + separation / 2d, cy, new double[] { r * 0.25, r * 0.5, r * 0.75, r }, new ArtStyle(Alpha: 0.3).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + 0.1))),
             new ArtSpec(Paths: new RawPath[] {  }, Nodes: new RawNode[] { Node(new double[] { cx - separation / 2d,
             cy }, 0.024, 0.3), Node(new double[] { cx + separation / 2d, cy }, 0.024, 0.35, 1d) }));
    }

    private static ArtSpec WaveMoire(ArtContext context)
    {
        return Merge(Moire(context.Aspect * 0.5, 0.32, 0.4, 24d, 0.08), Sparks(context));
    }

    private static ArtSpec Moire(double cx, double cy, double size, double count, double rotation, ArtStyle style = default)
    {
        RawPath[] set(double angle, double delay) => Enumerable.Range(0, (int)(count)).Select((i) => {      var t = -0.5 + i / (count - 1d);
    var ox = Math.Cos(angle + Math.PI / 2d) * t * size;
    var oy = Math.Sin(angle + Math.PI / 2d) * t * size;
    return Segment(new double[] { cx + ox - Math.Cos(angle) * size / 2d, cy + oy - Math.Sin(angle) * size / 2d },
         new double[] { cx + ox + Math.Cos(angle) * size / 2d, cy + oy + Math.Sin(angle) * size / 2d }, new ArtStyle(Width: 0.0008,
         Alpha: 0.3).Overlay(style).Overlay(new ArtStyle(Delay: delay + i * 0.008, Span: 0.15))); }).ToArray();
        return new ArtSpec(Paths: (RawPath[])[.. set(0d, style.Delay ?? 0d), .. set(rotation, (style.Delay ?? 0d) + 0.2)],
             Nodes: new RawNode[] {  });
    }

    private static ArtSpec WaveFilm(ArtContext context)
    {
        return Merge(new ArtSpec(Paths: new RawPath[] { Circle(context.Aspect * 0.5, 0.4, 0.3, new ArtStyle(Width: 0.0016,
             Alpha: 0.45)), Circle(context.Aspect * 0.5 - 0.08, 0.3, 0.06, new ArtStyle(Width: 0.001, Alpha: 0.3,
             Delay: 0.2)) }, Nodes: new RawNode[] {  }), Sparks(context));
    }

    private static ArtSpec WavePolar(ArtContext context)
    {
        return Merge(Polarizers(context.Aspect * 0.5, 0.36, 0.1, 0.24, Math.PI / 3d), Sparks(context));
    }

    private static ArtSpec Polarizers(double cx, double cy, double r, double gap, double rotation, ArtStyle style = default)
    {
        RawPath[] disc(double x, double angle, double delay) => (RawPath[])[Circle(x, cy, r, new ArtStyle(Width: 0.0016,
             Alpha: 0.5).Overlay(style).Overlay(new ArtStyle(Delay: delay))), .. Enumerable.Range(0, (int)(7d)).Select((i) => {      var t = -0.75 + i / 6d * 1.5;
    var half = Math.Sqrt(Math.Max(0d, 1d - t * t)) * r;
    var ox = -Math.Sin(angle) * t * r;
    var oy = Math.Cos(angle) * t * r;
    return Segment(new double[] { x + ox - Math.Cos(angle) * half, cy + oy - Math.Sin(angle) * half }, new double[] { x + ox + Math.Cos(angle) * half,
         cy + oy + Math.Sin(angle) * half }, new ArtStyle(Width: 0.0008, Alpha: 0.3, Delay: delay + 0.15 + i * 0.02,
         Span: 0.15)); }).ToArray()];
        return new ArtSpec(Paths: (RawPath[])[.. disc(cx - gap / 2d, 0d, style.Delay ?? 0d), .. disc(cx + gap / 2d,
             rotation, (style.Delay ?? 0d) + 0.2)], Nodes: new RawNode[] {  });
    }

    private static ArtSpec WaveStanding(ArtContext context)
    {
        return Merge(StandingWave(context.Aspect * 0.08, context.Aspect * 0.92, 0.34, 0.07, 6d), Sparks(context));
    }

    private static ArtSpec StandingWave(double x0, double x1, double y, double amplitude, double loops, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new double[] { -1d, -0.5, 0.5, 1d }.Select((k, j) => Path(Enumerable.Range(0,
             (int)(121d)).Select((i) => {      var t = i / 120d;
    return new double[] { x0 + (x1 - x0) * t, y + Math.Sin(t * loops * Math.PI) * amplitude * k }; }).ToArray(),
         new ArtStyle(Width: 0.0012, Alpha: 0.35 + Math.Abs(k) * 0.2).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + j * 0.06,
         Span: 0.5)))).ToArray(), Nodes: Enumerable.Range(0, (int)(loops + 1d)).Select((i) => Node(new double[] { x0 + (x1 - x0) * i / loops,
         y }, 0.014, (style.Delay ?? 0d) + 0.5, i)).ToArray());
    }

    private static ArtSpec WaveHolo(ArtContext context)
    {
        return Merge(GridPanel(context.Aspect * 0.3, 0.15, context.Aspect * 0.4, 0.7, 6d, 8d, true, new ArtStyle(Alpha: 0.3)), Sparks(context));
    }

    private static ArtSpec BotanySprout(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return MergeSpecs(Sprout(new ArtOptions(Cx: aspect * 0.5, BaseY: 0.78, Size: 0.22, Alpha: 1d)), ProtractorHalo(new ArtOptions(Cx: aspect * 0.5,
             Cy: 0.02, Radius: 0.22, Alpha: 0.35, Delay: 0.2)), ViewfinderFrame(new ArtOptions(Aspect: aspect,
             Left: 0.07, Top: 0.22, Right: 0.93, Bottom: 0.8, Delay: 0.25, Alpha: 0.22)), ScatteredSparks(new ArtOptions(Aspect: aspect,
             Count: 12d, Random: random, Delay: 0.35, Region: new double[] { 0.2, 0.3, 0.8, 0.9 })));
    }

    private static ArtSpec Sprout(ArtOptions options)
    {
        var cx = options.Cx;
        var baseY = options.BaseY;
        var size = options.Size;
        var delay = options.Delay ?? 0d;
        var alpha = options.Alpha ?? 0.55;
        var open = options.Open ?? 1d;
        var paths = new List<RawPath>(new RawPath[] { new RawPath(Points: CubicPoints(new double[] { cx, 1.04 },
             new double[] { cx + 0.01, 0.94 }, new double[] { cx - 0.008, baseY + 0.08 }, new double[] { cx, baseY }),
             Width: 0.0016, Alpha: alpha, Delay: delay, Span: 0.3) });
        var nodes = new List<RawNode>(new RawNode[] {  });
        void leaf(double side, double index)
        {
            var lean = (0.2 + 0.2 * open) * Math.PI;
            var d = new double[] { Math.Sin(lean) * side, -Math.Cos(lean) };
            var n = new double[] { -d[(int)(1d)], d[(int)(0d)] };
            var basis = new double[] { cx, baseY };
            var tip = new double[] { basis[(int)(0d)] + d[(int)(0d)] * size, basis[(int)(1d)] + d[(int)(1d)] * size - size * 0.12 };
            var bulge = size * 0.34;
            double[] at(double along, double across) => new double[] { basis[(int)(0d)] + d[(int)(0d)] * size * along + n[(int)(0d)] * across,
                 basis[(int)(1d)] + d[(int)(1d)] * size * along + n[(int)(1d)] * across - size * 0.12 * along * along };
            var leafDelay = delay + 0.22 + index * 0.08;
            paths.Add(new RawPath(Points: CubicPoints(basis, at(0.3, bulge), at(0.78, bulge * 0.9), tip, 48d),
                 Width: 0.0026, Alpha: alpha, Delay: leafDelay, Span: 0.35));
            paths.Add(new RawPath(Points: CubicPoints(basis, at(0.3, -bulge * 0.95), at(0.8, -bulge * 0.6), tip,
                 48d), Width: 0.0026, Alpha: alpha, Delay: leafDelay + 0.04, Span: 0.35));
            paths.Add(new RawPath(Points: CubicPoints(basis, at(0.35, bulge * 0.08), at(0.7, bulge * 0.05), tip,
                 32d), Width: 0.0011, Alpha: alpha * 0.7, Delay: leafDelay + 0.12, Span: 0.3));
            for (var v = 1d; v <= 4d; v += 1d)
            {
                var f = v / 5.2;
                var start = at(f, bulge * 0.04);
                foreach (var s in new double[] { 1d, -1d })
                {
                    var end = at(f + 0.14, s * bulge * (0.72 - f * 0.35));
                    paths.Add(new RawPath(Points: CubicPoints(start, at(f + 0.04, s * bulge * 0.25), at(f + 0.1,
                         s * bulge * 0.5), end, 16d), Width: 0.0008, Alpha: alpha * 0.45, Delay: leafDelay + 0.2 + v * 0.03,
                         Span: 0.18));
                }
            }
            nodes.Add(new RawNode(At: tip, Size: 0.03, Delay: leafDelay + 0.3, TwinklePhase: index * 2.1));
            nodes.Add(new RawNode(At: at(0.45, bulge * 0.86), Size: 0.014, Delay: leafDelay + 0.33, TwinklePhase: index * 2.1 + 1d));
            nodes.Add(new RawNode(At: at(0.6, -bulge * 0.8), Size: 0.012, Delay: leafDelay + 0.36, TwinklePhase: index * 2.1 + 2d));
        }
        leaf(-1d, 0d);
        leaf(1d, 1d);
        nodes.Add(new RawNode(At: new double[] { cx, baseY }, Size: 0.02, Delay: delay + 0.3, TwinklePhase: 0.5));
        return new ArtSpec(Paths: paths.ToArray(), Nodes: nodes.ToArray());
    }

    private static ArtSpec BotanyVeins(ArtContext context)
    {
        return Merge(BigLeaf(context.Aspect * 0.52, 0.42, 0.62, -0.45), Sparks5(context));
    }

    private static ArtSpec BigLeaf(double cx, double cy, double length, double angle, ArtStyle style = default)
    {
        var d = new double[] { Math.Cos(angle), Math.Sin(angle) };
        var n = new double[] { -d[(int)(1d)], d[(int)(0d)] };
        double[] at(double along, double across) => new double[] { cx + d[(int)(0d)] * length * (along - 0.5) + n[(int)(0d)] * across,
             cy + d[(int)(1d)] * length * (along - 0.5) + n[(int)(1d)] * across };
        var bulge = length * 0.3;
        var paths = new List<RawPath>(new RawPath[] { Path(CubicPoints(at(0d, 0d), at(0.3, bulge), at(0.75, bulge * 0.8),
             at(1d, 0d), 48d), new ArtStyle(Width: 0.002, Alpha: 0.6).Overlay(style).Overlay(new ArtStyle(Span: 0.4))),
             Path(CubicPoints(at(0d, 0d), at(0.3, -bulge), at(0.75, -bulge * 0.8), at(1d, 0d), 48d), new ArtStyle(Width: 0.002,
             Alpha: 0.6).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + 0.05, Span: 0.4))), Path(new double[][] { at(-0.12,
             0d), at(1d, 0d) }, new ArtStyle(Width: 0.0014, Alpha: 0.5, Delay: (style.Delay ?? 0d) + 0.15, Span: 0.4)) });
        for (var v = 1d; v <= 6d; v += 1d)
        {
            var f = v / 7.5;
            foreach (var s in new double[] { 1d, -1d })
            {
                paths.Add(Path(CubicPoints(at(f, 0d), at(f + 0.05, s * bulge * 0.3), at(f + 0.1, s * bulge * 0.55),
                     at(f + 0.15, s * bulge * (0.8 - f * 0.35)), 16d), new ArtStyle(Width: 0.0009, Alpha: 0.4,
                     Delay: (style.Delay ?? 0d) + 0.25 + v * 0.05, Span: 0.18)));
            }
        }
        return new ArtSpec(Paths: paths.ToArray(), Nodes: new RawNode[] { Node(at(1d, 0d), 0.026, (style.Delay ?? 0d) + 0.6) });
    }

    private static ArtSpec Sparks5(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 12d, Random: random, Delay: 0.3));
    }

    private static ArtSpec BotanyCanopy(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Canopy(aspect, random), ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 16d, Random: random, Delay: 0.3)));
    }

    private static ArtSpec BotanyFern(ArtContext context)
    {
        return Merge(FernCurl(context.Aspect * 0.28, 0.42, 0.16), Sparks5(context));
    }

    private static ArtSpec FernCurl(double cx, double cy, double r, ArtStyle style = default)
    {
        var spiral = Enumerable.Range(0, (int)(140d)).Select((i) => {      var t = i / 139d;
    var a = t * Math.Tau * 2.2;
    var rr = r * Math.Exp(-t * 2.4);
    return new double[] { cx + Math.Cos(a) * rr, cy + Math.Sin(a) * rr }; }).ToArray();
        var stem = new double[][] { new double[] { cx + r, cy }, new double[] { cx + r, cy + r * 2.2 } };
        var leaflets = Enumerable.Range(0, (int)(9d)).Select((i) => {      var coords1 = spiral[(int)(Math.Floor(i / 9d * 90d))];
    var x = coords1[0];
    var y = coords1[1];
    return Circle(x, y, 0.008 + (1d - i / 9d) * 0.01, new ArtStyle(Width: 0.0008, Alpha: 0.35, Delay: (style.Delay ?? 0d) + 0.4 + i * 0.03,
         Span: 0.1)); }).ToArray();
        return new ArtSpec(Paths: (RawPath[])[Path(stem, new ArtStyle(Width: 0.0016, Alpha: 0.5).Overlay(style)),
             Path(spiral, new ArtStyle(Width: 0.0016, Alpha: 0.55).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + 0.1,
             Span: 0.5))), .. leaflets], Nodes: new RawNode[] {  });
    }

    private static ArtSpec BotanySeed(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(SeedRoots(aspect * 0.5, 0.7, random), ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d,
             Random: random, Delay: 0.3)));
    }

    private static ArtSpec SeedRoots(double cx, double cy, Func<double> random, ArtStyle style = default)
    {
        return new ArtSpec(Paths: (RawPath[])[Path(EllipsePath(cx, cy, 0.025, 0.035, 0.3), new ArtStyle(Width: 0.002,
             Alpha: 0.6).Overlay(style)), .. Enumerable.Range(0, (int)(6d)).Select((i) => {      var spread = (i - 2.5) * 0.05;
    return Path(CubicPoints(new double[] { cx, cy + 0.03 }, new double[] { cx + spread * 0.4, cy + 0.08 }, new double[] { cx + spread,
         cy + 0.12 }, new double[] { cx + spread * 1.4 + (random() - 0.5) * 0.04, cy + 0.2 + random() * 0.06 },
         24d), new ArtStyle(Width: 0.0009, Alpha: 0.4, Delay: (style.Delay ?? 0d) + 0.2 + i * 0.05, Span: 0.35)); }).ToArray()],
         Nodes: new RawNode[] { Node(new double[] { cx, cy - 0.04 }, 0.03, (style.Delay ?? 0d) + 0.2) });
    }

    private static ArtSpec BotanyBloom(ArtContext context)
    {
        return Merge(Bloom(context.Aspect * 0.5, 0.42, 0.2, 8d), Sparks5(context));
    }

    private static ArtSpec Bloom(double cx, double cy, double r, double petals, ArtStyle style = default)
    {
        return new ArtSpec(Paths: (RawPath[])[.. Enumerable.Range(0, (int)(petals)).Select((i) => {      var a = i / petals * Math.Tau;
    var d = new double[] { Math.Cos(a), Math.Sin(a) };
    var n = new double[] { -d[(int)(1d)], d[(int)(0d)] };
    var tip = new double[] { cx + d[(int)(0d)] * r, cy + d[(int)(1d)] * r };
    var w = r * 0.35;
    return Path((double[][])[.. CubicPoints(new double[] { cx, cy }, new double[] { cx + d[(int)(0d)] * r * 0.4 + n[(int)(0d)] * w,
         cy + d[(int)(1d)] * r * 0.4 + n[(int)(1d)] * w }, new double[] { cx + d[(int)(0d)] * r * 0.9 + n[(int)(0d)] * w * 0.6,
         cy + d[(int)(1d)] * r * 0.9 + n[(int)(1d)] * w * 0.6 }, tip, 20d), .. CubicPoints(tip, new double[] { cx + d[(int)(0d)] * r * 0.9 - n[(int)(0d)] * w * 0.6,
         cy + d[(int)(1d)] * r * 0.9 - n[(int)(1d)] * w * 0.6 }, new double[] { cx + d[(int)(0d)] * r * 0.4 - n[(int)(0d)] * w,
         cy + d[(int)(1d)] * r * 0.4 - n[(int)(1d)] * w }, new double[] { cx, cy }, 20d)], new ArtStyle(Width: 0.0016,
         Alpha: 0.5).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + i * 0.05, Span: 0.3))); }).ToArray(),
         Circle(cx, cy, r * 0.12, new ArtStyle(Width: 0.0012, Alpha: 0.5, Delay: (style.Delay ?? 0d) + 0.4))],
         Nodes: new RawNode[] { Node(new double[] { cx, cy }, 0.03, (style.Delay ?? 0d) + 0.5) });
    }

    private static ArtSpec BotanyVine(ArtContext context)
    {
        return Merge(Vine(context.Aspect * 0.72, 1.02, 0.08, 0.05, 4d), Sparks5(context));
    }

    private static ArtSpec Vine(double x, double bottom, double top, double amplitude, double turns, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Path(Enumerable.Range(0, (int)(161d)).Select((i) => {      var t = i / 160d;
    return new double[] { x + Math.Sin(t * turns * Math.Tau) * amplitude * (1d - t * 0.4), bottom + (top - bottom) * t }; }).ToArray(),
         new ArtStyle(Width: 0.0016, Alpha: 0.55).Overlay(style).Overlay(new ArtStyle(Span: 0.7))), Segment(new double[] { x,
         bottom }, new double[] { x, top }, new ArtStyle(Width: 0.0008, Alpha: 0.25, Delay: (style.Delay ?? 0d) + 0.1,
         Dash: new double[] { 0.005, 0.008 }, Span: 0.5)) }, Nodes: new RawNode[] { Node(new double[] { x, top },
         0.024, (style.Delay ?? 0d) + 0.7) });
    }

    private static ArtSpec BotanyChloro(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Cells(aspect * 0.5, 0.45, 0.36, random, 22d), ScatteredSparks(new ArtOptions(Aspect: aspect,
             Count: 8d, Random: random, Delay: 0.3)));
    }

    private static ArtSpec Cells(double cx, double cy, double r, Func<double> random, double count, ArtStyle style = default)
    {
        return new ArtSpec(Paths: (RawPath[])[Circle(cx, cy, r, new ArtStyle(Width: 0.0022, Alpha: 0.5).Overlay(style)),
             .. Enumerable.Range(0, (int)(count)).Select((i) => {      var a = random() * Math.Tau;
    var d = Math.Sqrt(random()) * r * 0.8;
    return Path(EllipsePath(cx + Math.Cos(a) * d, cy + Math.Sin(a) * d, 0.012 + random() * 0.012, 0.008 + random() * 0.008,
         random() * Math.PI), new ArtStyle(Width: 0.0009, Alpha: 0.4, Delay: (style.Delay ?? 0d) + 0.15 + i * 0.02,
         Span: 0.15)); }).ToArray()], Nodes: new RawNode[] {  });
    }

    private static ArtSpec BotanyFormula(ArtContext context)
    {
        return Merge(Molecule(context.Aspect * 0.24, 0.3, 0.06), Molecule(context.Aspect * 0.78, 0.74, 0.05, new ArtStyle(Delay: 0.2)),
             ProtractorHalo(new ArtOptions(Cx: context.Aspect * 0.5, Cy: 0.03, Radius: 0.28, Alpha: 0.5)), Sparks5(context));
    }

    private static ArtSpec Molecule(double cx, double cy, double r, ArtStyle style = default)
    {
        var hex = Enumerable.Range(0, (int)(7d)).Select((i) => new double[] { cx + Math.Cos(i * Math.Tau / 6d + Math.PI / 6d) * r,
             cy + Math.Sin(i * Math.Tau / 6d + Math.PI / 6d) * r }).ToArray();
        return new ArtSpec(Paths: (RawPath[])[Path(hex, new ArtStyle(Width: 0.0018, Alpha: 0.55).Overlay(style)),
             Circle(cx, cy, r * 0.55, new ArtStyle(Width: 0.001, Alpha: 0.35, Delay: (style.Delay ?? 0d) + 0.2)),
             .. new double[] { 0d, 2d, 4d }.Select((k, i) => {      var coords1 = hex[(int)(k)];
    var x = coords1[0];
    var y = coords1[1];
    return Segment(new double[] { x, y }, new double[] { x + (x - cx) * 0.8, y + (y - cy) * 0.8 }, new ArtStyle(Width: 0.0012,
         Alpha: 0.45, Delay: (style.Delay ?? 0d) + 0.3 + i * 0.05)); }).ToArray()], Nodes: new double[] { 0d, 2d,
         4d }.Select((k, i) => {      var coords2 = hex[(int)(k)];
    var x = coords2[0];
    var y = coords2[1];
    return Node(new double[] { x + (x - cx) * 0.8, y + (y - cy) * 0.8 }, 0.02, (style.Delay ?? 0d) + 0.45, i); }).ToArray());
    }

    private static ArtSpec BotanyPollen(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 12d, Random: random, Delay: 0.3));
    }

    private static ArtSpec AstralEclipse(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Corona(aspect * 0.5, 0.34, 0.13, random), Sparks6(new ArtOptions(Aspect: aspect, Random: random)));
    }

    private static ArtSpec Corona(double cx, double cy, double r, Func<double> random, ArtStyle style = default)
    {
        return new ArtSpec(Paths: (RawPath[])[Circle(cx, cy, r, new ArtStyle(Width: 0.0024, Alpha: 0.65).Overlay(style)),
             .. Enumerable.Range(0, (int)(40d)).Select((i) => {      var a = i / 40d * Math.Tau + random() * 0.05;
    var len = r * (0.25 + random() * 0.9);
    return Segment(new double[] { cx + Math.Cos(a) * r * 1.05, cy + Math.Sin(a) * r * 1.05 }, new double[] { cx + Math.Cos(a) * (r + len),
         cy + Math.Sin(a) * (r + len) }, new ArtStyle(Width: 0.0008, Alpha: 0.25 + random() * 0.3, Delay: (style.Delay ?? 0d) + 0.2 + i / 40d * 0.3,
         Span: 0.15)); }).ToArray()], Nodes: new RawNode[] { Node(new double[] { cx + r * 0.7, cy - r * 0.7 },
         0.03, (style.Delay ?? 0d) + 0.5) });
    }

    private static ArtSpec Sparks6(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 20d, Random: random, Delay: 0.3));
    }

    private static ArtSpec AstralOrbit(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Orbits(aspect * 0.5, 0.42, new double[] { 0.12, 0.2, 0.3, 0.42 }, -0.18, 0.34, random), Sparks6(new ArtOptions(Aspect: aspect,
             Random: random)));
    }

    private static ArtSpec Orbits(double cx, double cy, double[] radii, double tilt, double flatten, Func<double> random,
         ArtStyle style = default)
    {
        return new ArtSpec(Paths: radii.Select((r, i) => Path(EllipsePath(cx, cy, r, r * flatten, tilt), new ArtStyle(Width: 0.0012,
             Alpha: 0.45).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + i * 0.07, Span: 0.5)))).ToArray(),
             Nodes: (RawNode[])[Node(new double[] { cx, cy }, 0.04, (style.Delay ?? 0d) + 0.2), .. radii.Select((r,
             i) => {      var a = random() * Math.Tau;
    var coords1 = EllipsePath(cx, cy, r, r * flatten, tilt, a, a, 1d)[(int)(0d)];
    var x = coords1[0];
    var y = coords1[1];
    return Node(new double[] { x, y }, 0.018 + random() * 0.012, (style.Delay ?? 0d) + 0.5 + i * 0.05, i); }).ToArray()]);
    }

    private static ArtSpec AstralTrail(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(StarTrails(aspect * 0.72, 0.12, random, 60d, 0.9));
    }

    private static ArtSpec StarTrails(double cx, double cy, Func<double> random, double count, double maxR, ArtStyle style = default)
    {
        return new ArtSpec(Paths: Enumerable.Range(0, (int)(count)).Select((i) => {      var r = maxR * (0.1 + random() * 0.9);
    var a = random() * Math.Tau;
    var span = 0.4 + random() * 0.8;
    return Path(ArcPoints(cx, cy, r, a, a + span, 24d), new ArtStyle(Width: 0.0008 + random() * 0.0008, Alpha: 0.25 + random() * 0.3).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + i / count * 0.4,
         Span: 0.3))); }).ToArray(), Nodes: new RawNode[] { Node(new double[] { cx, cy }, 0.03, (style.Delay ?? 0d) + 0.1) });
    }

    private static ArtSpec AstralSextant(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Sextant(aspect * 0.4, 0.14, 0.32), Sparks6(new ArtOptions(Aspect: aspect, Random: random)));
    }

    private static ArtSpec Sextant(double cx, double cy, double r, ArtStyle style = default)
    {
        return Merge(new ArtSpec(Paths: new RawPath[] { Path(ArcPoints(cx, cy, r, Math.PI * 0.33, Math.PI * 0.67,
             48d), new ArtStyle(Width: 0.002, Alpha: 0.6).Overlay(style)), Segment(new double[] { cx, cy }, new double[] { cx + Math.Cos(Math.PI * 0.33) * r,
             cy + Math.Sin(Math.PI * 0.33) * r }, new ArtStyle(Width: 0.0014, Alpha: 0.5, Delay: (style.Delay ?? 0d) + 0.1)),
             Segment(new double[] { cx, cy }, new double[] { cx + Math.Cos(Math.PI * 0.67) * r, cy + Math.Sin(Math.PI * 0.67) * r },
             new ArtStyle(Width: 0.0014, Alpha: 0.5, Delay: (style.Delay ?? 0d) + 0.12)), Segment(new double[] { cx,
             cy }, new double[] { cx + Math.Cos(Math.PI * 0.45) * r * 1.1, cy + Math.Sin(Math.PI * 0.45) * r * 1.1 },
             new ArtStyle(Width: 0.001, Alpha: 0.45, Delay: (style.Delay ?? 0d) + 0.3, Dash: new double[] { 0.006,
             0.006 })), Segment(new double[] { cx - r * 0.9, cy - r * 0.2 }, new double[] { cx + r * 0.2, cy - r * 0.05 },
             new ArtStyle(Width: 0.0009, Alpha: 0.35, Delay: (style.Delay ?? 0d) + 0.35, Dash: new double[] { 0.004,
             0.006 })) }, Nodes: new RawNode[] { Node(new double[] { cx, cy }, 0.022, (style.Delay ?? 0d) + 0.3) }),
             Rays(cx, cy, r * 0.94, r, 30d, Math.PI * 0.33, Math.PI * 0.67, new ArtStyle(Delay: (style.Delay ?? 0d) + 0.2,
             Alpha: 0.4)));
    }

    private static ArtSpec AstralConstellation(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Constellation(aspect, random, 8d, new double[] { 0.1, 0.1, 0.9, 0.42 }), Constellation(aspect,
             random, 5d, new double[] { 0.6, 0.62, 0.95, 0.9 }, new ArtStyle(Delay: 0.3)));
    }

    private static ArtSpec Constellation(double aspect, Func<double> random, double count, double[] region, ArtStyle style = default)
    {
        var coords1 = region;
        var x0 = coords1[0];
        var y0 = coords1[1];
        var x1 = coords1[2];
        var y1 = coords1[3];
        var stars = Enumerable.Range(0, (int)(count)).Select((unusedIndex) => new double[] { (x0 + random() * (x1 - x0)) * aspect,
             y0 + random() * (y1 - y0) }).ToArray();
        SortBy(stars, (a, b) => a[(int)(0d)] - b[(int)(0d)]);
        return new ArtSpec(Paths: stars[1..].Select((star, i) => Segment(stars[(int)(i)], star, new ArtStyle(Width: 0.001,
             Alpha: 0.4).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + 0.2 + i * 0.06, Span: 0.2)))).ToArray(),
             Nodes: stars.Select((at, i) => Node(at, 0.018 + random() * 0.016, (style.Delay ?? 0d) + i * 0.05,
             i)).ToArray());
    }

    private static ArtSpec AstralCorona(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Corona(aspect * 0.5, 0.12, 0.1, random), Sparks6(new ArtOptions(Aspect: aspect, Random: random)));
    }

    private static ArtSpec AstralMoon(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Crescent(aspect * 0.82, 0.12, 0.07), Sparks6(new ArtOptions(Aspect: aspect, Random: random)));
    }

    private static ArtSpec Crescent(double cx, double cy, double r, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Path(ArcPoints(cx, cy, r, Math.PI * 0.35, Math.PI * 1.65, 60d),
             new ArtStyle(Width: 0.002, Alpha: 0.6).Overlay(style)), Path(ArcPoints(cx + r * 0.45, cy, r * 0.85,
             Math.PI * 0.58, Math.PI * 1.42, 60d), new ArtStyle(Width: 0.0012, Alpha: 0.4, Delay: (style.Delay ?? 0d) + 0.15)) },
             Nodes: new RawNode[] {  });
    }

    private static ArtSpec AstralNebula(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 20d, Random: random, Delay: 0.3));
    }

    private static ArtSpec AstralArmillary(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Armillary(aspect * 0.5, 0.42, 0.26), Sparks6(new ArtOptions(Aspect: aspect, Random: random)));
    }

    private static ArtSpec Armillary(double cx, double cy, double r, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Circle(cx, cy, r, new ArtStyle(Width: 0.002, Alpha: 0.55).Overlay(style)),
             Path(EllipsePath(cx, cy, r, r * 0.3, 0d), new ArtStyle(Width: 0.0014, Alpha: 0.45, Delay: (style.Delay ?? 0d) + 0.1)),
             Path(EllipsePath(cx, cy, r, r * 0.3, 0.41), new ArtStyle(Width: 0.0014, Alpha: 0.45, Delay: (style.Delay ?? 0d) + 0.15)),
             Path(EllipsePath(cx, cy, r * 0.3, r, 0d), new ArtStyle(Width: 0.0012, Alpha: 0.4, Delay: (style.Delay ?? 0d) + 0.2)),
             Segment(new double[] { cx - Math.Sin(0.41) * r * 1.25, cy - Math.Cos(0.41) * r * 1.25 }, new double[] { cx + Math.Sin(0.41) * r * 1.25,
             cy + Math.Cos(0.41) * r * 1.25 }, new ArtStyle(Width: 0.0012, Alpha: 0.45, Delay: (style.Delay ?? 0d) + 0.3)) },
             Nodes: new RawNode[] { Node(new double[] { cx, cy }, 0.03, (style.Delay ?? 0d) + 0.3) });
    }

    private static ArtSpec AstralMeteor(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Meteors(aspect, random, 6d), Sparks6(new ArtOptions(Aspect: aspect, Random: random)));
    }

    private static ArtSpec Meteors(double aspect, Func<double> random, double count, ArtStyle style = default)
    {
        var paths = new List<RawPath>(new RawPath[] {  });
        var nodes = new List<RawNode>(new RawNode[] {  });
        for (var i = 0d; i < count; i += 1d)
        {
            var x = (0.2 + random() * 0.8) * aspect;
            var y = random() * 0.5;
            var len = 0.12 + random() * 0.25;
            var head = new double[] { x - len * 0.8, y + len * 0.6 };
            paths.Add(Segment(new double[] { x, y }, head, new ArtStyle(Width: 0.0012 + random() * 0.001, Alpha: 0.45).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + i * 0.08,
                 Span: 0.2))));
            nodes.Add(Node(head, 0.02, (style.Delay ?? 0d) + i * 0.08 + 0.2, i));
        }
        return new ArtSpec(Paths: paths.ToArray(), Nodes: nodes.ToArray());
    }

    private static ArtSpec StageSpot(ArtContext context, BeamPosition[] beamPositions) => LampsArt(context, beamPositions);

    private static ArtSpec LampsArt(ArtContext context, BeamPosition[] beams)
    {
        return Merge((ArtSpec[])[.. beams.Select((beam, i) => LampHead(beam.X * context.Aspect, beam.Y, beam.Angle,
             0.035, new ArtStyle(Delay: i * 0.05))).ToArray(), ScatteredSparks(new ArtOptions(Aspect: context.Aspect,
             Count: 10d, Random: context.Random, Delay: 0.3))]);
    }

    private static ArtSpec LampHead(double x, double y, double angle, double size, ArtStyle style = default)
    {
        var d = new double[] { Math.Cos(angle), Math.Sin(angle) };
        var n = new double[] { -d[(int)(1d)], d[(int)(0d)] };
        var back = new double[] { x - d[(int)(0d)] * size, y - d[(int)(1d)] * size };
        var corners = new double[][] { new double[] { back[(int)(0d)] + n[(int)(0d)] * size * 0.35, back[(int)(1d)] + n[(int)(1d)] * size * 0.35 },
             new double[] { x + n[(int)(0d)] * size * 0.6, y + n[(int)(1d)] * size * 0.6 }, new double[] { x - n[(int)(0d)] * size * 0.6,
             y - n[(int)(1d)] * size * 0.6 }, new double[] { back[(int)(0d)] - n[(int)(0d)] * size * 0.35, back[(int)(1d)] - n[(int)(1d)] * size * 0.35 } };
        return new ArtSpec(Paths: new RawPath[] { Path((double[][])[.. corners, corners[(int)(0d)]], new ArtStyle(Width: 0.0018,
             Alpha: 0.55, Span: 0.3).Overlay(style)) }, Nodes: new RawNode[] {  });
    }

    private static ArtSpec StageCross(ArtContext context, BeamPosition[] beamPositions) => LampsArt(context, beamPositions);

    private static ArtSpec StageSearch(ArtContext context, BeamPosition[] beamPositions) => LampsArt(context, beamPositions);

    private static ArtSpec StageFootlight(ArtContext context, BeamPosition[] beamPositions) => LampsArt(context, beamPositions);

    private static ArtSpec StageBacklight(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 18d, Random: random, Delay: 0.3));
    }

    private static ArtSpec StagePinspot(ArtContext context, BeamPosition[] beamPositions) => LampsArt(context, beamPositions);

    private static ArtSpec StageStrobe(ArtContext context, BeamPosition[] beamPositions) => LampsArt(context, beamPositions);

    private static ArtSpec StageCurtain(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Curtains(aspect, 0.06), ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 8d, Random: random,
             Delay: 0.3, Region: new double[] { 0.3, 0.2, 0.7, 0.9 })));
    }

    private static ArtSpec Curtains(double aspect, double gap, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new double[] { -1d, 1d }.SelectMany((side) => Enumerable.Range(0, (int)(6d)).Select((i) => {      var basis = aspect / 2d + side * (gap / 2d + i * 0.05);
    return Path(Enumerable.Range(0, (int)(41d)).Select((k) => {      var t = k / 40d;
    return new double[] { basis + Math.Sin(t * 5d + i) * 0.008 * side, -0.02 + t * 1.04 }; }).ToArray(), new ArtStyle(Width: 0.001 + (5d - i) * 0.0002,
         Alpha: 0.2 + (5d - i) * 0.05).Overlay(style).Overlay(new ArtStyle(Delay: (style.Delay ?? 0d) + i * 0.05,
         Span: 0.5))); }).ToArray()).ToArray(), Nodes: new RawNode[] {  });
    }

    private static ArtSpec StageLaser(ArtContext context, BeamPosition[] beamPositions) => LampsArt(context, beamPositions);

    private static ArtSpec StageProjector(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Projector(aspect * 0.12, 0.4, 0.1), ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d,
             Random: random, Delay: 0.3)));
    }

    private static ArtSpec Projector(double x, double y, double size, ArtStyle style = default)
    {
        return new ArtSpec(Paths: new RawPath[] { Path(new double[][] { new double[] { x - size, y - size * 0.3 },
             new double[] { x, y - size * 0.3 }, new double[] { x, y + size * 0.3 }, new double[] { x - size, y + size * 0.3 },
             new double[] { x - size, y - size * 0.3 } }, new ArtStyle(Width: 0.0018, Alpha: 0.55).Overlay(style)),
             Circle(x - size * 0.75, y - size * 0.65, size * 0.33, new ArtStyle(Width: 0.0014, Alpha: 0.5, Delay: (style.Delay ?? 0d) + 0.1)),
             Circle(x - size * 0.25, y - size * 0.65, size * 0.33, new ArtStyle(Width: 0.0014, Alpha: 0.5, Delay: (style.Delay ?? 0d) + 0.15)),
             Path(new double[][] { new double[] { x, y - size * 0.12 }, new double[] { x + size * 0.18, y - size * 0.18 },
             new double[] { x + size * 0.18, y + size * 0.18 }, new double[] { x, y + size * 0.12 } }, new ArtStyle(Width: 0.0014,
             Alpha: 0.5, Delay: (style.Delay ?? 0d) + 0.2)) }, Nodes: new RawNode[] { Node(new double[] { x + size * 0.18,
             y }, 0.024, (style.Delay ?? 0d) + 0.3) });
    }

    private static ArtSpec MotesDust(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d, Random: random, Delay: 0.3));
    }

    private static ArtSpec MotesFirefly(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d, Random: random, Delay: 0.3));
    }

    private static ArtSpec MotesSmoke(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d, Random: random, Delay: 0.3));
    }

    private static ArtSpec MotesEmbers(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d, Random: random, Delay: 0.3));
    }

    private static ArtSpec MotesSnow(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d, Random: random, Delay: 0.3));
    }

    private static ArtSpec MotesBokeh(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d, Random: random, Delay: 0.3));
    }

    private static ArtSpec MotesMist(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return Merge(Horizon(aspect, 0.64), ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 8d, Random: random,
             Delay: 0.3, Region: new double[] { 0.05, 0.05, 0.95, 0.55 })));
    }

    private static ArtSpec Horizon(double aspect, double y, ArtStyle style = default)
    {
        return new ArtSpec(Paths: (RawPath[])[Segment(new double[] { 0d, y }, new double[] { aspect, y }, new ArtStyle(Width: 0.0014,
             Alpha: 0.4).Overlay(style).Overlay(new ArtStyle(Span: 0.6))), .. Enumerable.Range(0, (int)(16d)).Select((i) => Segment(new double[] { aspect * (i + 0.5) / 16d,
             y }, new double[] { aspect * (i + 0.5) / 16d, y + 0.012 }, new ArtStyle(Width: 0.0008, Alpha: 0.3,
             Delay: (style.Delay ?? 0d) + 0.3 + i * 0.01, Span: 0.08))).ToArray()], Nodes: new RawNode[] {  });
    }

    private static ArtSpec MotesSwarm(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d, Random: random, Delay: 0.3));
    }

    private static ArtSpec MotesDissolve(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d, Random: random, Delay: 0.3));
    }

    private static ArtSpec MotesAurora(ArtContext context)
    {
        var aspect = context.Aspect;
        var random = context.Random;
        return ScatteredSparks(new ArtOptions(Aspect: aspect, Count: 10d, Random: random, Delay: 0.3));
    }
}
