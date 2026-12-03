using System;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaHanabiProgram
{
    internal sealed class Timeline
    {
        internal sealed record Timing(double Start, double End, double WorldY, double LaunchAt, double EnterAt,
            double ExitAt, double ExitDuration, double Drift, double Spin, double SpinDrift, double WindowStart, double WindowEnd)
        {
            internal double Mid => (Start + End) / 2;
        }
        internal readonly record struct Offset(double Scale, double Rotation, double Dx, double Dy);
        private readonly record struct Blend(int Left, int Right, double T)
        {
            internal double Mix(double a, double b) => Left == Right ? a : a + (b - a) * T;
        }
        private readonly FoliaHanabiCameraStyle[] _camera;
        private readonly Paragraph _paragraph;
        private readonly double _height;
        private readonly double[] _swings;
        internal Timing[] Shots { get; }

        internal Timeline(Paragraph paragraph, string songSeed, double height, CancellationToken token)
        {
            _paragraph = paragraph;
            _height = height;
            int count = paragraph.Shots.Length;
            Shots = new Timing[count];
            _swings = new double[count];
            _camera = new FoliaHanabiCameraStyle[count];
            var angles = new double[count];
            var drifts = new double[count];
            int initialDirection = Direction(songSeed), direction = initialDirection;
            var rng = new FoliaNativeStageText.Random(FoliaShotParagraphs.Hash(songSeed + ":" + paragraph.Id + ":spin"));
            double worldY = 0;
            for (int i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                var shot = paragraph.Shots[i];
                _camera[i] = FoliaHanabiProfiles.Find(shot.Kind).Camera;
                double duration = shot.End - shot.Start;
                if (i > 0)
                {
                    bool last = i + 1 == count;
                    double roll = rng.Next();
                    if (direction != initialDirection ? last || roll < .5 : !last && roll < .2) direction = -direction;
                }
                double cruise = direction * Math.Min(.2, .85 / Math.Max(duration, .5));
                drifts[i] = cruise;
                double before = 0, after = 0;
                double enter = shot.IsBridge ? shot.Start : shot.Start - .4;
                if (i > 0)
                {
                    double swing = direction * (.6 + .8 * rng.Next());
                    var prev = paragraph.Shots[i - 1];
                    angles[i] = angles[i - 1] + (drifts[i - 1] * (prev.End - prev.Start) + cruise * duration) / 2 + swing;
                    worldY -= Math.Clamp(_camera[i].Rise, 0, 1.2) * height;
                    before = Math.Min(.6, .45 * Math.Max(.05, prev.End - prev.Start));
                    after = Math.Min(.6, .35 * Math.Max(.05, duration));
                    enter = Math.Max(enter, Math.Max(shot.Start - before, Shots[i - 1].EnterAt + .1));
                }
                Shots[i] = new(shot.Start, shot.End, worldY, enter - .45, enter, 0, 0,
                    height * Math.Min(.03, .15 / Math.Max(.05, duration)), angles[i], cruise, shot.Start - before, shot.Start + after);
            }
            for (int i = 0; i < count; i++)
            {
                var shot = paragraph.Shots[i];
                var t = Shots[i];
                double sungEnd = shot.IsBridge ? t.End : shot.LyricEnd;
                double exit, length;
                if (i + 1 < count)
                {
                    // Window endpoints in this formula use the current shot end, including on short shots.
                    double before = Math.Min(.6, .45 * Math.Max(.05, t.End - t.Start));
                    var next = Shots[i + 1];
                    double after = Math.Min(.6, .35 * Math.Max(.05, next.End - next.Start));
                    exit = Math.Min(t.End - .15, Math.Max(t.End - before, sungEnd));
                    length = Math.Clamp(t.End + after - exit, .35, .9);
                }
                else if (paragraph.TransitionOut is { } boundary)
                {
                    exit = Math.Min(Math.Max(sungEnd, boundary.Start), paragraph.End - .2);
                    length = Math.Clamp(paragraph.End - exit, .25, .7);
                }
                else { exit = paragraph.End; length = .5; }
                Shots[i] = t with { ExitAt = Math.Max(exit, t.EnterAt + .3), ExitDuration = length };
                if (i > 0) _swings[i] = t.Spin - Shots[i - 1].Spin - SpinDrift(i, t.Mid);
            }
        }

        private Blend BlendAt(double time)
        {
            int selected = 0;
            for (int i = 1; i < Shots.Length; i++)
            {
                var t = Shots[i];
                if (time >= t.WindowStart && time <= t.WindowEnd)
                    return new(i - 1, i, EaseSwing((time - t.WindowStart) / Math.Max(t.WindowEnd - t.WindowStart, .001)));
                if (t.Start <= time) selected = i;
            }
            return new(selected, selected, 0);
        }

        internal double Rise(double time)
        {
            if (Shots.Length == 0) return 0;
            var b = BlendAt(time);
            double a = Height(Shots[b.Left]), c = Height(Shots[b.Right]);
            return b.Mix(a, c);
            double Height(Timing t) => -t.WorldY + t.Drift * (time - t.Mid);
        }

        private double SpinDrift(int i, double time)
        {
            var prev = Shots[i - 1];
            var t = Shots[i];
            double ramp = Math.Max(t.WindowEnd - t.WindowStart, .001);
            double x = (time - t.WindowStart) / ramp;
            double switched = x <= 0 ? 0 : x >= 1 ? ramp / 2 + (time - t.WindowEnd)
                : ramp * (Math.Pow(x, 5) * (7 + x * (-14 + x * (10 - 2.5 * x))));
            return prev.SpinDrift * (time - prev.Mid) + (t.SpinDrift - prev.SpinDrift) * switched;
        }

        internal double Spin(double time)
        {
            if (Shots.Length == 0) return 0;
            if (time > Shots[0].Mid)
            {
                for (int i = 1; i < Shots.Length; i++)
                {
                    var t = Shots[i];
                    if (time < t.Mid)
                        return Shots[i - 1].Spin + SpinDrift(i, time) +
                            _swings[i] * EaseSwing((time - t.WindowStart) / Math.Max(t.WindowEnd - t.WindowStart, .001));
                }
            }
            var last = time <= Shots[0].Mid ? Shots[0] : Shots[^1];
            return last.Spin + last.SpinDrift * (time - last.Mid);
        }

        internal Offset Camera(double time)
        {
            if (Shots.Length == 0) return new(1, 0, 0, 0);
            var b = BlendAt(time);
            double scale = b.Mix(Push(b.Left), Push(b.Right)), rotation = b.Mix(Roll(b.Left), Roll(b.Right));
            double dx = 0, dy = 0;
            for (int i = 0; i < Shots.Length; i++)
            {
                double age = time - (Shots[i].EnterAt + .08), punch = _camera[i].Punch;
                if (age < 0 || age > .9 || punch <= 0 || _paragraph.Shots[i].IsBridge) continue;
                double amp = punch * Math.Exp(-age / .16) * Smooth(age / .05);
                dx += amp * .012 * _height * Math.Sin(age * 70 + i);
                dy += amp * .016 * _height * Math.Cos(age * 55 + i * 2);
                scale *= 1 + amp * .03;
            }
            return new(scale, rotation, dx, dy);
            double Push(int i) => 1 + _camera[i].Push * Smooth((time - Shots[i].Start) / Math.Max(.05, Shots[i].End - Shots[i].Start));
            double Roll(int i) => _camera[i].Roll * Math.Sin((time - Shots[i].Start) * .9 + i * 1.3);
        }

        internal Vector4[] SampleCamera(int index, double from, double to, CancellationToken token)
        {
            int count = Math.Max(2, (int)Math.Ceiling((to - from) * 30) + 1);
            var result = new Vector4[count];
            var t = Shots[index];
            for (int i = 0; i < count; i++)
            {
                if ((i & 63) == 0) token.ThrowIfCancellationRequested();
                double time = from + (to - from) * i / (count - 1);
                var c = Camera(time);
                double angle = Spin(time) + c.Rotation, rise = c.Scale * (t.WorldY + Rise(time));
                result[i] = new(FoliaPlanNumber.ToSingle(c.Dx - Math.Sin(angle) * rise),
                    FoliaPlanNumber.ToSingle(c.Dy + Math.Cos(angle) * rise), FoliaPlanNumber.ToSingle(c.Scale), FoliaPlanNumber.ToSingle(angle - t.Spin));
            }
            return result;
        }
    }

    private static double SwingPrimitive(double u)
    {
        ReadOnlySpan<double> coefficients = [1d, -4d/3, 6d/5, -4d/7, 1d/9];
        double u2 = u * u, power = u, sum = 0;
        foreach (double k in coefficients) { sum += k * power; power *= u2; }
        return sum;
    }
    private static readonly double SwingHalf = SwingPrimitive(1);
    private static double EaseSwing(double v) => .5 + SwingPrimitive(2 * Math.Clamp(v, 0, 1) - 1) / (2 * SwingHalf);
    private static double Smooth(double value)
    {
        double t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
