using System;
using System.Globalization;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaHanabiProgram
{
    internal readonly record struct Frame(float Alpha, float Scale, float Blur, float Y, float Rotation);
    internal sealed record TransitionTrack(double Start, double Boundary, double End, Frame[] Lead, Frame[] Leave, Frame[] Enter);
    private readonly record struct Layer(double Alpha, double Scale, double Blur, double Y, double Rotation);
    private static readonly Layer Idle = new(1, 1, 0, 0, 0), Hidden = new(0, 1, 0, 0, 0);

    private static string ChooseTransition(string seed, int index, string? previous)
    {
        string key = FormattableString.Invariant($"{seed}:{index}:hanabi-transition");
        int hash = 0;
        for (int i = 0; i < key.Length; i += StringInfo.GetNextTextElementLength(key.AsSpan(i)))
            hash = unchecked(hash * 31 + key[i]);
        long roll = Math.Abs((long)hash);
        if (previous != "ascend" && roll % 2 == 0) return "ascend";
        if (previous == "flash") return "bloom";
        if (previous == "bloom") return "flash";
        return (roll >> 1) % 2 == 0 ? "flash" : "bloom";
    }

    internal static TransitionTrack? SampleTransition(Score score, int paragraph, int direction)
    {
        if (score.Paragraphs[paragraph].TransitionOut is not { } boundary || paragraph + 1 >= score.Paragraphs.Length) return null;
        double enterEnd = boundary.End + EnterDuration(boundary);
        return new(boundary.Start, boundary.End, enterEnd, Sample(boundary.Start, boundary.End, paragraph, true),
            Sample(boundary.End, enterEnd, paragraph, false), Sample(boundary.End, enterEnd, paragraph + 1, false));

        Frame[] Sample(double start, double end, int wanted, bool exclusive)
        {
            var frames = new Frame[17];
            for (int i = 0; i <= 16; i++)
            {
                double time = start + (end - start) * i / 16 - (i == 16 && exclusive ? 1e-8 : 0);
                Layer f = LayerAt(score.Paragraphs, time, wanted);
                frames[i] = new(FoliaPlanNumber.ToSingle(f.Alpha), FoliaPlanNumber.ToSingle(f.Scale),
                    FoliaPlanNumber.ToSingle(f.Blur), FoliaPlanNumber.ToSingle(f.Y), FoliaPlanNumber.ToSingle(f.Rotation * direction));
            }
            return frames;
        }
    }

    private static double EnterDuration(Boundary b) => b.Kind == "flash"
        ? Math.Clamp(b.End - b.Start, .2, .45) : Math.Clamp(b.End - b.Start, .4, .9);

    private static Layer LayerAt(Paragraph[] paragraphs, double time, int wanted)
    {
        int active = paragraphs.Length - 1;
        while (active > 0 && time < paragraphs[active].Start) active--;
        Layer current = Leaving(paragraphs[active].TransitionOut, false);
        if (active > 0 && paragraphs[active - 1].TransitionOut is { } prev)
        {
            double progress = (time - paragraphs[active].Start) / EnterDuration(prev);
            if (progress >= 0 && progress < 1)
            {
                double weight = Smooth(progress);
                if (wanted == active - 1)
                {
                    var leave = Leaving(prev, true);
                    double alpha = leave.Alpha * (1 - weight);
                    return alpha > .002 ? leave with { Alpha = alpha } : Hidden;
                }
                if (wanted != active) return Hidden;
                var enter = ResolveLayer(prev.Kind, false, progress);
                return new(Math.Min(enter.Alpha, weight) * current.Alpha, enter.Scale * current.Scale,
                    Math.Max(enter.Blur, current.Blur), enter.Y + current.Y, enter.Rotation + current.Rotation);
            }
        }
        return wanted == active ? current : Hidden;

        Layer Leaving(Boundary? b, bool beyond)
        {
            if (b is null || time < b.Start) return Idle;
            double p = (time - b.Start) / Math.Max(b.End - b.Start, .001);
            return ResolveLayer(b.Kind, true, beyond ? p : Math.Min(p, 1));
        }
    }

    private static Layer ResolveLayer(string kind, bool exit, double progress)
    {
        double p = Math.Max(0, exit ? progress : Math.Min(1, progress));
        if (kind == "ascend")
        {
            double t = exit ? p : 1 - p;
            double k = t <= 0 ? 0 : t >= 1 ? 1 + 2 * (t - 1) : t * t * t * (2 - t);
            return exit ? new(1 - .7 * Ease((p - .5) / .5), 1, 10 * Math.Min(k, 1), .32 * k, .55 * k)
                : new(1 - .7 * k, 1, 10 * k, -.26 * k, -.5 * k);
        }
        double near = exit ? Ease(p) : 1 - Ease(p);
        if (kind == "flash")
            return new(1 - .55 * near * near, 1 + .05 * near, 9 * near * near, 0, (exit ? .12 : -.12) * near);
        return exit ? new(1 - near, 1 + .18 * near, 5 * near, 0, .3 * near)
            : new(1 - near, 1 - .08 * near, 4 * near, 0, -.25 * near);
    }

    private static double Ease(double value)
    {
        double t = Math.Clamp(value, 0, 1);
        return Math.Pow(t, 4) * (35 + t * (-84 + t * (70 - 20 * t)));
    }
}
