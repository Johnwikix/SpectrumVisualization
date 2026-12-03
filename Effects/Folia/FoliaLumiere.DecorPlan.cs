using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaLumiere
{
    private sealed record DecorPlan(MoteField Motes, MoteField? Front, Echo[] Echoes, float EchoSize,
        bool HasOpening, float Opening, float Brightness, float[][] Stars, float[][] Drops, Burst[] Bursts);

    private static DecorPlan PlanDecor(FoliaLumiereShotPlanner.Program program, FoliaLumiereGeometry.DecorInput[] text,
        string seed, double aspect, CancellationToken token)
    {
        var lead = program.Shots[program.Lead].Profile;
        var motes = PlanMotes(lead.Motes, seed + ":motes", aspect, token);
        var front = lead.Front is { } spec ? PlanMotes(spec, seed + ":front", aspect, token) : null;
        var echoes = PlanEchoes(text, seed, token);
        var (stars, drops, opening, brightness) = PlanStars(lead.Stars, seed, aspect, program.Start, program.End, token);
        var bursts = PlanBursts(text, program.Shots, seed, token);
        return new(motes, front, echoes, Single(lead.EchoSize), lead.Stars.HasValue && program.End - program.Start >= 2,
            opening, brightness, stars, drops, bursts);
    }

    private static MoteField PlanMotes(in FoliaLumiereProfiles.Motes spec, string seed, double aspect, CancellationToken token)
    {
        var rng = FoliaLumiereShotPlanner.Random(seed);
        var items = new float[checked((int)spec.Count * 2)][];
        for (int i = 0; i < items.Length; i++)
        {
            if ((i & 127) == 0)
                token.ThrowIfCancellationRequested();
            double depth = rng.Next();
            double x = rng.Next() * (aspect + .16) - .08, y = rng.Next() * 1.16 - .08;
            items[i] = [Single(x), Single(y), Single(depth), Single(spec.Min + (spec.Max - spec.Min) * depth * depth),
                Single(rng.Next() * Math.PI * 2), Single(rng.Next() * Math.PI * 2), Single(.6 + rng.Next() * .8),
                Single(.5 + rng.Next() * .9), Single(rng.Next() * Math.PI * 2), Single(.8 + rng.Next() * 2.2)];
        }
        return new(Single(spec.DriftX), Single(spec.DriftY), Single(spec.Swirl), Single(spec.Period), Single(spec.Twinkle),
            Single(spec.Ambient), Single(spec.Gain), items);
    }

    private static Echo[] PlanEchoes(FoliaLumiereGeometry.DecorInput[] text, string seed, CancellationToken token)
    {
        var echoes = new List<Echo>();
        var rng = FoliaLumiereShotPlanner.Random(seed + ":echo");
        for (int li = 0; li < text.Length; li++)
        {
            token.ThrowIfCancellationRequested();
            var line = text[li];
            foreach (var word in line.Words)
            {
                int end = Math.Min(word.End, line.Timeline.Length);
                if (word.Blank || end <= word.Start)
                    continue;
                float across = Single((rng.Next() - .5) * 2.8), speed = Single(.7 + rng.Next() * .7);
                float scale = Single(.4 + rng.Next() * .6), rotation = Single((rng.Next() - .5) * .9);
                float stretch = Single(.75 + rng.Next() * .7), shear = Single((rng.Next() - .5) * .12), spin = Single((rng.Next() - .5) * .08);
                var glyphs = new Vector4[end - word.Start];
                for (int i = 0; i < glyphs.Length; i++)
                {
                    double angle = rng.Next() * Math.PI * 2;
                    glyphs[i] = new(Single(Math.Cos(angle)), Single(Math.Sin(angle)), Single(.3 + rng.Next() * .9), Single((rng.Next() - .5) * .5));
                }
                echoes.Add(new(li, word.Start, end, line.Timeline[word.Start].Start, across, speed, scale, rotation, stretch, shear, spin, glyphs));
            }
        }
        return echoes.ToArray();
    }

    private static (float[][] Stars, float[][] Drops, float Opening, float Brightness) PlanStars(FoliaLumiereProfiles.Stars? settings,
        string seed, double aspect, double start, double end, CancellationToken token)
    {
        if (settings is not { } spec)
            return ([], [], 0, 0);
        double opening = end - start >= 2 ? Math.Min(spec.Opening, Math.Max(.8, (end - start) * .4)) : spec.Opening;
        float displayOpening = Math.Min(Single(opening), Math.Max(.8f, (Single(end) - Single(start)) * .4f));
        var rng = FoliaLumiereShotPlanner.Random(seed + ":starfall");
        var stars = new float[(int)spec.Count][];
        for (int i = 0; i < stars.Length; i++)
        {
            if ((i & 127) == 0)
                token.ThrowIfCancellationRequested();
            bool bright = rng.Next() < .08;
            stars[i] = [Single(rng.Next() * aspect), Single(.02 + Math.Pow(rng.Next(), 1.7) * .9), Single(-.05 - rng.Next() * .25),
                Single(opening * (.02 + .7 * Math.Pow(rng.Next(), 1.4))), Single(.45 + rng.Next() * .7),
                Single(bright ? .018 + rng.Next() * .02 : .003 + rng.Next() * .006), bright ? 1 : 0,
                Single(rng.Next() * Math.PI * 2), Single(.4 + rng.Next() * 1.8)];
        }
        var drops = new float[(int)spec.Rain][];
        for (int i = 0; i < drops.Length; i++)
        {
            double spread = (rng.Next() + rng.Next() + rng.Next() - 1.5) / 1.5;
            drops[i] = [Single(aspect * (.5 + spread * spec.Spread * .5)), Single(1.25 / Math.Max(spec.Speed, .01) * (.7 + rng.Next() * .6)),
                Single(rng.Next()), Single(.003 + rng.Next() * .005), Single((rng.Next() - .5) * .02)];
        }
        return (stars, drops, displayOpening, Single(spec.Brightness));
    }

    private static Burst[] PlanBursts(FoliaLumiereGeometry.DecorInput[] text, FoliaLumiereShotPlanner.Shot[] shots,
        string seed, CancellationToken token)
    {
        var bursts = new List<(Burst Value, int Order)>();
        for (int si = 0; si < shots.Length; si++)
        {
            token.ThrowIfCancellationRequested();
            var shot = shots[si];
            if (shot.Profile.Burst is not { } spec)
                continue;
            var tint = new Vector3(Single(spec.Tint.X), Single(spec.Tint.Y), Single(spec.Tint.Z));
            foreach (int li in shot.Lines)
            {
                var line = text[li];
                var eligible = new List<int>(line.Timeline.Length);
                for (int i = 0; i < line.Timeline.Length; i++)
                {
                    if (i >= line.ReferenceTimeline.Length)
                        throw new InvalidOperationException("Lumiere burst layout has no reference timing for a glyph.");
                    if (!FoliaLyricLayoutWords.Trim(line.ReferenceTimeline[i].Text).IsEmpty)
                        eligible.Add(i);
                }
                if (li < spec.Offset || (li - spec.Offset) % Math.Max(1, spec.Every) != 0 || eligible.Count == 0)
                    continue;
                var rng = FoliaLumiereShotPlanner.Random(FormattableString.Invariant($"{seed}:{si}:burst:{li}"));
                var selected = new List<int>();
                foreach (int i in eligible)
                    if (rng.Next() < spec.Density)
                        selected.Add(i);
                if (selected.Count == 0)
                    selected.Add(eligible[(int)Math.Floor(rng.Next() * eligible.Count)]);
                double start = line.Timeline[eligible[0]].Start;
                for (int i = 0; i < selected.Count; i++)
                {
                    int glyph = selected[i];
                    double time = spec.Sweep ? start + i * .07 : line.Timeline[glyph].Start;
                    float size = Single((.7 + rng.Next() * .6) * spec.Size);
                    float dy = Single((rng.Next() - .5) * .9);
                    bursts.Add((new(li, glyph, time, size, dy, tint), bursts.Count));
                }
            }
        }
        bursts.Sort(static (a, b) => a.Value.Time == b.Value.Time ? a.Order.CompareTo(b.Order) : a.Value.Time.CompareTo(b.Value.Time));
        var result = new Burst[bursts.Count];
        for (int i = 0; i < result.Length; i++)
            result[i] = bursts[i].Value;
        return result;
    }

    private static float Single(double value) => FoliaPlanNumber.ToSingle(value);
}
