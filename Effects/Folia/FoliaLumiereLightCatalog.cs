using System;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaLumiereLightCatalog
{
    internal readonly record struct Quad(double X, double Y, double Z, double W);
    internal readonly record struct Beam(Quad Origin, Quad Spread, Quad Streak, Quad Tint, Quad Gobo, Quad Sway, Quad Pulse);
    internal sealed record Lighting(Beam[] Beams, Quad FogA, Quad FogB, Quad Glare, double GlareStreak,
        Quad Caustic, Quad Floor, double FloorStrength, Quad Wave, Quad WaveArea, double Shield, double ArtGain);

    internal static Lighting Build(string kind, string seed, double aspect)
    {
        var template = Templates[kind];
        switch (kind)
        {
            case "prism-shard": return PrismShards(template, seed);
            case "prism-cube":
            {
                var beam = template.Beams[0];
                return template with { Beams = [beam with { Pulse = beam.Pulse with { W = .44 * aspect } }, template.Beams[1], template.Beams[2]] };
            }
            case "wave-polar":
            {
                var first = template.Beams[0];
                var second = template.Beams[1];
                double x = aspect * .5 + .12;
                return template with { Beams = [first with { Pulse = first.Pulse with { W = x + .02 * aspect } }, second with { Origin = second.Origin with { X = x / aspect } }] };
            }
            case "astral-eclipse": return Radiate(template, aspect, .13, eclipse: true);
            case "astral-corona": return Radiate(template, aspect, .1, eclipse: false);
            case "optics-raytrace": return Trace(template, seed, aspect);
            case "optics-pinhole":
            {
                var beam = template.Beams[0];
                double distance = (.45 + .02) * aspect;
                return template with { Beams = [beam with { Spread = beam.Spread with { X = -Math.Atan(.15 / distance) }, Pulse = beam.Pulse with { W = distance + .3 } }] };
            }
            case "optics-convex":
            case "optics-concave":
            case "optics-mirror":
            case "optics-refract":
            case "optics-bench":
            case "optics-periscope":
            case "optics-telescope": return SetOpticalPaths(template, kind, aspect);
            case "stage-spot":
            case "stage-cross":
            case "stage-pinspot":
            case "stage-strobe": return AimStage(template, aspect, kind == "stage-strobe" ? .6 : .56);
            default: return template;
        }
    }

    private static Lighting PrismShards(Lighting template, string seed)
    {
        var rng = FoliaLumiereShotPlanner.Random(seed);
        var beams = new Beam[template.Beams.Length];
        for (int i = 0; i < beams.Length; i++)
        {
            var beam = template.Beams[i];
            double x = .15 + rng.Next() * .7, y = .15 + rng.Next() * .5;
            double angle = rng.Next() * Math.PI * 2;
            double reach = .5 + rng.Next() * .3, phase = rng.Next();
            beams[i] = beam with { Origin = beam.Origin with { X = x, Y = y, Z = angle }, Pulse = beam.Pulse with { W = reach }, Sway = beam.Sway with { Z = phase } };
        }
        return template with { Beams = beams };
    }

    private static Lighting Radiate(Lighting template, double aspect, double radius, bool eclipse)
    {
        var beams = new Beam[template.Beams.Length];
        for (int i = 0; i < beams.Length; i++)
        {
            var beam = template.Beams[i];
            beams[i] = beam with { Origin = beam.Origin with { X = .5 + Math.Cos(beam.Origin.Z) * radius / aspect } };
        }
        var glare = eclipse ? template.Glare with { X = .5 + .13 * Math.Cos(-.8) / aspect } : template.Glare;
        return template with { Beams = beams, Glare = glare };
    }

    private static Lighting Trace(Lighting template, string seed, double aspect)
    {
        var rng = FoliaLumiereShotPlanner.Random(seed);
        Span<(double X, double Y)> points = stackalloc (double, double)[7];
        for (int i = 0; i < points.Length; i++)
            points[i] = (.05 + i / 6d * .9, .1 + rng.Next() * .55);
        var beams = new Beam[template.Beams.Length];
        for (int i = 0; i < beams.Length; i++)
        {
            var beam = template.Beams[i];
            var (x, y) = points[i];
            beam = beam with { Origin = beam.Origin with { X = x, Y = y } };
            beams[i] = Aim(beam, points[i + 1].X, points[i + 1].Y, aspect, open: false);
        }
        return template with { Beams = beams, Glare = template.Glare with { X = points[0].X, Y = points[0].Y } };
    }

    private static Lighting SetOpticalPaths(Lighting template, string kind, double aspect)
    {
        const double axis = .4;
        var beams = new Beam[template.Beams.Length];
        for (int i = 0; i < beams.Length; i++)
        {
            var beam = template.Beams[i];
            double y = beam.Origin.Y;
            var (x, endY, open) = kind switch
            {
                "optics-convex" => i % 2 == 0 ? (.42, y, false) : (.7, axis, true),
                "optics-concave" => i % 2 == 0 ? (.42, y, false) : (.58, y + (y - axis) * 1.6, true),
                "optics-mirror" => i == 0 ? (.5, .6, false) : (.88, .08, true),
                "optics-refract" => i switch { 0 => (.46, .5, false), 1 => (.58, 1.05, true), _ => (.74, .05, true) },
                "optics-bench" => i switch { 0 => (.3, axis, false), 1 => (.5, axis, false), 2 => (.7, axis, false), _ => (1.02, axis, true) },
                "optics-periscope" => i switch { 0 => (.3, .14, false), 1 => (.3, .84, false), _ => (1.02, .84, true) },
                _ => (i % 3) switch { 0 => (.28, y, false), 1 => (.62, axis, false), _ => (1.02, y, true) },
            };
            beams[i] = Aim(beam, x, endY, aspect, open);
        }
        return template with { Beams = beams };
    }

    private static Beam Aim(in Beam beam, double x, double y, double aspect, bool open)
    {
        double dx = (x - beam.Origin.X) * aspect, dy = y - beam.Origin.Y;
        return beam with
        {
            Origin = beam.Origin with { Z = Math.Atan2(dy, dx) },
            Pulse = beam.Pulse with { W = open ? 0 : Math.Sqrt(dx * dx + dy * dy) + .02 },
        };
    }

    private static Lighting AimStage(Lighting template, double aspect, double y)
    {
        var beams = new Beam[template.Beams.Length];
        for (int i = 0; i < beams.Length; i++)
        {
            var beam = template.Beams[i];
            beams[i] = beam with { Origin = beam.Origin with { Z = Math.Atan2(y - beam.Origin.Y, (.5 - beam.Origin.X) * aspect) } };
        }
        return template with { Beams = beams };
    }
}
