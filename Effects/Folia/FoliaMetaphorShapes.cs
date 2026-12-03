using System;
using System.Collections.Generic;
using System.Threading;
using Rect = WinExSpectrumTest.Effects.Folia.FoliaMetaphorLayout.Rect;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Metaphor ink fields and collisions from Folia 6ee9404f (AGPL-3.0).</summary>
internal static class FoliaMetaphorShapes
{
    internal const int Blob = 0, Ring = 1, Bar = 2, Arc = 3, Wave = 4;
    private const double CollisionApproach = 2.6, CollisionLife = 6.5;

    internal readonly record struct Shape(int Kind, double X = 0, double Y = 0, double SizeX = 1, double SizeY = 1,
        double Parameter = 0, double Born = 0, double Rotation = 0, double Ink = 0, double Tone = 0, double Accent = 0,
        double DriftX = 0, double DriftY = 0, double FrequencyX = 0, double FrequencyY = 0, double PhaseX = 0,
        double PhaseY = 0, int Parent = -1, double Orbit = 0, double OrbitSpeed = 0, bool Steady = false, double Pulse = 0);
    internal readonly record struct Fragment(double Direction, double Curl, double Range, double Size, double Life);
    internal sealed record Collision(double Time, double X, double Y, double Angle, double Unit, Fragment[] Fragments);
    private readonly record struct Stage(double HalfWidth, double HalfHeight)
    {
        internal double Reach => Math.Max(Math.Max(HalfWidth, HalfHeight), 2);
    }

    internal static Shape[] Plan(Rect bounds, bool interlude, ref FoliaNativeStageText.Random rng)
    {
        var stage = new Stage(bounds.Width / 2, bounds.Height / 2);
        double w = stage.HalfWidth, h = stage.HalfHeight, reach = stage.Reach;
        double scale = interlude ? 1.5 : 1;
        var shapes = new List<Shape>();
        for (int index = Count(4, scale, ref rng); index > 0; index--)
        {
            double radius = rng.Between(.5, 1.4) * reach;
            var (x, y) = Around(stage, reach * .5, reach * 2.4, ref rng);
            shapes.Add(Moving(new(Blob, x, y, radius, radius, Tone: rng.Between(.5, 1), DriftX: rng.Between(.3, 1.2),
                DriftY: rng.Between(.3, 1), Pulse: .5), ref rng));
        }
        int parents = interlude ? Math.Min(2, Count(1.2, scale, ref rng)) : Count(3, scale, ref rng);
        for (int index = 0; index < parents; index++)
        {
            double radius = (interlude ? rng.Between(.1, .24) : rng.Between(.25, .7)) * reach;
            double ampX = rng.Between(.2, .9), ampY = rng.Between(.2, .8);
            var (x, y) = interlude ? Around(stage, reach * .2, reach * 1.6, ref rng)
                : Outside(stage, radius * 1.4 + .2 + Math.Max(ampX, ampY) * 2, reach, ref rng);
            int parent = shapes.Count;
            shapes.Add(Moving(new(Blob, x, y, radius, radius, Ink: 1, Tone: .6, DriftX: ampX, DriftY: ampY, Pulse: 1), ref rng));
            for (int drop = 2 + (int)(rng.Next() * 2); drop > 0; drop--)
            {
                double small = radius * rng.Between(.12, .3);
                shapes.Add(Moving(new(Blob, SizeX: small, SizeY: small, Ink: 1, Parent: parent, Orbit: radius * rng.Between(.55, .85),
                    OrbitSpeed: rng.Sign() * rng.Between(.08, .22), Pulse: .4), ref rng));
            }
        }
        if (!interlude)
        {
            for (int index = Count(4, scale, ref rng); index > 0; index--)
            {
                double radius = rng.Between(.18, .45);
                int side = (int)(rng.Next() * 4);
                double along = rng.Between(-1, 1), outside = rng.Between(.35, .9);
                double x = side < 2 ? along * w : (side == 2 ? -1 : 1) * (w + outside);
                double y = side < 2 ? (side == 0 ? -1 : 1) * (h + outside) : along * h;
                shapes.Add(Moving(new(Blob, x, y, radius, radius, Ink: 1, DriftX: rng.Between(.1, .45),
                    DriftY: rng.Between(.1, .45), Pulse: .8), ref rng));
            }
        }
        for (int index = Count(1.6, scale, ref rng); index > 0; index--)
        {
            double radius = rng.Between(.9, 1.5) * Math.Min(1.6, Math.Max(.45, Math.Min(w, h) * .9));
            shapes.Add(Moving(new(Blob, rng.Between(-.9, .9) * w, rng.Between(-.9, .9) * h, radius, radius,
                Accent: 1, Tone: .4, DriftX: rng.Between(.3, .9) * Math.Min(1.5, w), DriftY: rng.Between(.2, .6) * Math.Min(1.5, h),
                Pulse: 1), ref rng));
        }
        for (int index = Count(.8, scale, ref rng); index > 0; index--)
        {
            double radius = rng.Between(.5, 1.5) * reach;
            bool accented = rng.Next() < .35;
            var (x, y) = Around(stage, 0, reach * 2, ref rng);
            shapes.Add(Moving(new(Ring, x, y, radius, radius, Ink: accented ? 0 : 1, Accent: accented ? 1 : 0,
                DriftX: rng.Between(0, .4), DriftY: rng.Between(0, .4)), ref rng));
        }
        return shapes.ToArray();
    }

    internal static Shape[] Join(List<Shape> backdrop, Shape[] ink, List<Shape> figures)
    {
        var shapes = new Shape[backdrop.Count + ink.Length + figures.Count];
        backdrop.CopyTo(shapes);
        int offset = backdrop.Count;
        for (int i = 0; i < ink.Length; i++) shapes[offset + i] = WithParentOffset(ink[i], offset);
        offset += ink.Length;
        for (int i = 0; i < figures.Count; i++) shapes[offset + i] = WithParentOffset(figures[i], offset);
        return shapes;

        static Shape WithParentOffset(Shape shape, int offset) =>
            shape.Parent >= 0 && offset > 0 ? shape with { Parent = shape.Parent + offset } : shape;
    }

    internal static Collision[] Collisions(FoliaMetaphorProgram.Cue cue, FoliaMetaphorLayout.Layout layout,
        ref FoliaNativeStageText.Random rng, CancellationToken token)
    {
        bool interlude = cue.LineIndex < 0;
        Span<double> times = stackalloc double[12];
        int count = 0;
        if (interlude)
        {
            double end = cue.Loop > 0 ? cue.Start + cue.Loop : cue.End;
            for (double at = cue.Start + CollisionApproach; at < end - CollisionLife && count < times.Length; at += 5 + rng.Next() * 4)
                times[count++] = at;
        }
        else
        {
            var unique = new SortedSet<double>();
            foreach (var word in layout.Words) unique.Add(word.Start);
            int first = (int)(rng.Next() * Math.Min(3, unique.Count));
            int index = 0;
            foreach (double onset in unique)
            {
                if (index >= first && (index - first) % 3 == 0)
                {
                    times[count++] = onset;
                    if (count == 3) break;
                }
                index++;
            }
        }

        var collisions = new Collision[count];
        var stage = new Stage(layout.Bounds.Width / 2, layout.Bounds.Height / 2);
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            double unit = Math.Max(1, stage.Reach * .32) * rng.Between(.8, 1.2);
            var (x, y) = interlude ? (rng.Between(-.5, .5) * stage.HalfWidth, rng.Between(-.5, .5) * stage.HalfHeight)
                : Outside(stage, unit * .9, stage.Reach * .5, ref rng);
            var fragments = new Fragment[Math.Max(3, Round(rng.Between(5, 9)))];
            for (int j = 0; j < fragments.Length; j++)
            {
                double size = rng.Between(.05, .15);
                fragments[j] = new(rng.Next() * Math.Tau, rng.Sign() * rng.Between(.5, 1.2) * (.16 / (size + .04)),
                    unit * rng.Between(1.2, 3.2), unit * size, rng.Between(3.5, CollisionLife));
            }
            collisions[i] = new(times[i], x, y, rng.Next() * Math.Tau, unit, fragments);
        }
        return collisions;
    }

    private static int Count(double basis, double scale, ref FoliaNativeStageText.Random rng) =>
        Round(basis * scale + rng.Next() * .6 * Math.Min(1, scale));

    private static int Round(double value)
    {
        double lower = Math.Floor(value);
        return (int)(value - lower >= .5 ? lower + 1 : lower);
    }

    private static Shape Moving(Shape patch, ref FoliaNativeStageText.Random rng) => patch with
    {
        FrequencyX = .06 + rng.Next() * .1,
        FrequencyY = .06 + rng.Next() * .1,
        PhaseX = rng.Next() * Math.Tau,
        PhaseY = rng.Next() * Math.Tau,
    };

    private static (double X, double Y) Around(Stage stage, double min, double max, ref FoliaNativeStageText.Random rng)
    {
        double angle = rng.Next() * Math.Tau;
        double radius = rng.Between(min, max);
        return (Math.Cos(angle) * radius * (stage.HalfWidth / stage.Reach + .6),
            Math.Sin(angle) * radius * (stage.HalfHeight / stage.Reach + .6));
    }

    private static (double X, double Y) Outside(Stage stage, double pad, double far, ref FoliaNativeStageText.Random rng)
    {
        double angle = rng.Next() * Math.Tau;
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        double edge = Math.Min((stage.HalfWidth + pad) / Math.Max(.001, Math.Abs(cos)),
            (stage.HalfHeight + pad) / Math.Max(.001, Math.Abs(sin)));
        double radius = edge + rng.Next() * far;
        return (cos * radius, sin * radius);
    }
}
