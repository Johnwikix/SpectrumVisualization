using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class WenflashLyricStage
{
    // The declaration order is the order in Zilux2's wenflashLineStyles.ts.
    private enum StrokeStyle
    {
        TwinComet, StarDust, LongDash, FineDots, BreathingDash, CornerFrame, CornerPulse, EdgeTicks,
        Vernier, SineRibbon, TwinSine, StandingWave, Helix, ScanBeam, DoubleScan, Radar, Echo,
        MirrorFrame, CometDust, Embers, Constellation, MarchDots, Ladder, Morse, GradientDash,
        Parallel, Braid, Halo, Zigzag, Taper
    }

    private readonly record struct ArtBox(float X, float Y, float Width, float Height)
    {
        internal float Right => X + Width;
        internal float Bottom => Y + Height;
        internal float Perimeter => (Width + Height) * 2;
        internal ArtBox Inflate(float amount) => new(X - amount, Y - amount, Width + amount * 2, Height + amount * 2);
    }
    private readonly record struct Art(Camera Camera, ArtBox Box, Vector3 Color, float Font, float Width,
        float Alpha, float Phase, float Cycles, bool Frame);

    private static void DrawLineArt(ref FoliaPainter painter, in Camera camera, Shot shot, double time, bool flashes)
    {
        double age = time - shot.Start;
        if (age < 0) return;
        double exitAge = time - shot.Exit;
        PaintAt(shot.Seed, 0, exitAge, flashes, out float exitAlpha);
        var bounds = new ArtBox(shot.Minimum.X, shot.Minimum.Y, shot.Maximum.X - shot.Minimum.X, shot.Maximum.Y - shot.Minimum.Y);
        float font = shot.MaximumFont;
        Vector3 color = shot.Letters[0].Color;
        float alpha = Clamp(age / .42) * (1 - Clamp(exitAge / .42)) * exitAlpha;
        if (alpha > .002f)
        {
            float cycles = Cycles(age, 1.4f, 1, .9f);
            float travel = .5f - .5f * MathF.Cos(MathF.Tau * cycles);
            float length = Math.Max(4, bounds.Width * .52f);
            var line = new ArtBox(bounds.X + Math.Max(0, bounds.Width - length) * travel,
                bounds.Bottom + font * .4f - .5f, length, 1);
            var art = new Art(camera, line, color, font, Math.Max(.5f, font * .05f), alpha,
                cycles - MathF.Floor(cycles), cycles, false);
            DrawStrokeWithGlow(ref painter, shot.Stroke, art, .82f);
        }
        if (Roll(shot.Seed, 0, 7331) >= .25) return;
        float reveal = Smooth(Clamp((age - .08) / .32));
        float retract = Clamp(exitAge / .32);
        alpha = reveal * (1 - retract) * exitAlpha;
        if (alpha <= .002f) return;
        var box = bounds.Inflate(font * .1f);
        var pivot = new Vector2(box.X + box.Width * .5f, box.Y + box.Height * .5f);
        float zoom = (1 + .4f * (1 - reveal)) * (1 + .4f * retract);
        var rolled = new Camera(camera.Project(pivot), pivot, camera.Zoom * zoom, camera.Angle + shot.Tilt);
        float orbit = Cycles(age - .08, 1.6f, .8f, 1);
        DrawStrokeWithGlow(ref painter, shot.Stroke, new(rolled, box, color, font, Math.Max(.6f, font * .065f),
            alpha, orbit - MathF.Floor(orbit), orbit, true), .9f);
    }

    private static float Cycles(double age, float period, float run, float brake)
    {
        if (age <= run) return (float)Math.Max(0, age) / period;
        float tail = 1 - Clamp((age - run) / brake);
        return (run + brake * (1 - tail * tail * tail) / 3) / period;
    }

    private static void DrawStrokeWithGlow(ref FoliaPainter painter, StrokeStyle style, in Art art, float glow)
    {
        DrawStroke(ref painter, style, art with { Width = art.Width * 4.5f, Alpha = art.Alpha * .22f * glow });
        DrawStroke(ref painter, style, art);
    }

    private static void DrawStroke(ref FoliaPainter painter, StrokeStyle style, in Art art)
    {
        var box = art.Box;
        float phase = art.Phase, path = box.Perimeter, y = box.Y + box.Height * .5f;
        float phaseSin = MathF.Sin(phase * MathF.Tau);
        float span = art.Frame ? .1f : .52f;
        switch (style)
        {
            case StrokeStyle.TwinComet:
            case StrokeStyle.Taper:
            case StrokeStyle.CometDust:
                bool dust = style == StrokeStyle.CometDust;
                float length = (art.Frame ? path : box.Width) * span * (dust ? .8f : 1);
                float taper = style == StrokeStyle.Taper ? art.Frame ? 1.4f : 1.6f : 1;
                float head = path * phase;
                Comet(ref painter, art, head, length, taper);
                if (!dust && art.Frame)
                    Comet(ref painter, style == StrokeStyle.Taper
                        ? art with { Width = art.Width * .7f, Alpha = art.Alpha * .6f } : art,
                        head + path * .5f, length * (style == StrokeStyle.Taper ? .65f : 1), taper);
                if (dust)
                    for (int i = 0, count = art.Frame ? 14 : 12; i < count; i++)
                        Dot(ref painter, art, PerimeterPoint(box, head - i * 6),
                            Math.Max(.5f, art.Width * .4f * (1 - i / (float)count)), .5f - i * .03f);
                break;
            case StrokeStyle.StarDust:
            case StrokeStyle.MarchDots:
                bool star = style == StrokeStyle.StarDust;
                for (int i = 0, count = art.Frame ? star ? 28 : 20 : star ? 24 : 18; i < count; i++)
                {
                    float progress = i / (float)count + phase;
                    Vector2 point = art.Frame ? PerimeterPoint(box, path * i / count + phase * (star ? path : 24))
                        : new(box.X + box.Width * (progress % 1), y);
                    Dot(ref painter, art, point, Math.Max(.7f, art.Width * (star ? .55f : .6f)));
                }
                break;
            case StrokeStyle.LongDash:
                Dashes(ref painter, art, art.Frame ? Math.Max(14, path * span * .5f) : Math.Max(18, box.Width * .12f), art.Frame ? 22 : 12, phase * 76);
                break;
            case StrokeStyle.FineDots:
                Dashes(ref painter, art.Frame ? art with { Width = Math.Max(.8f, art.Width * .7f) } : art, 3, 7, phase * 10);
                break;
            case StrokeStyle.BreathingDash:
                Dashes(ref painter, art, Math.Max(3, 8 + 8 * phaseSin), 12, 0);
                break;
            case StrokeStyle.CornerFrame:
            case StrokeStyle.CornerPulse:
                bool pulse = style == StrokeStyle.CornerPulse;
                float arm = art.Frame ? Math.Min(box.Width, box.Height) * span * (pulse ? .75f + .35f * phaseSin : 1)
                    : pulse ? Math.Min(40, box.Width * (.1f + .05f * phaseSin)) : Math.Min(28, box.Width * .12f);
                for (int xSign = -1; xSign <= 1; xSign += 2)
                {
                    float x = xSign == -1 ? box.X : box.Right;
                    if (!art.Frame) Stroke(ref painter, art, new(x, y), new(x - xSign * arm, y));
                    else for (int ySign = -1; ySign <= 1; ySign += 2)
                    {
                        Vector2 corner = new(x, ySign == -1 ? box.Y : box.Bottom);
                        Stroke(ref painter, art, corner, corner - new Vector2(xSign * arm, 0));
                        Stroke(ref painter, art, corner, corner - new Vector2(0, ySign * arm));
                    }
                }
                break;
            case StrokeStyle.EdgeTicks:
            case StrokeStyle.Vernier:
            case StrokeStyle.Ladder:
                bool vernier = style == StrokeStyle.Vernier;
                float step = style == StrokeStyle.Ladder ? art.Frame ? 26 : 12 : vernier ? art.Frame ? 22 : 20 : art.Frame ? 18 : 16;
                float lengthTick = style == StrokeStyle.Ladder ? 14 : vernier ? art.Frame ? 7 : 6 : 8;
                for (float d = phase * step; d < (art.Frame ? path : box.Width); d += step)
                {
                    Vector2 a = art.Frame ? PerimeterPoint(box, d) : new(box.X + d, y - lengthTick * .5f);
                    Vector2 axis = !art.Frame ? Vector2.UnitY : a.X <= box.X + 1 ? Vector2.UnitX
                        : a.X >= box.Right - 1 ? -Vector2.UnitX : a.Y <= box.Y + 1 ? Vector2.UnitY : -Vector2.UnitY;
                    Stroke(ref painter, art, a, a + axis * lengthTick * (art.Frame ? .55f : 1), vernier ? .7f : 1);
                }
                if (vernier)
                {
                    Vector2 headPoint = art.Frame ? PerimeterPoint(box, phase * path) : new(box.X + box.Width * phase, y - 12);
                    Stroke(ref painter, art with { Width = art.Width * 1.5f }, headPoint, headPoint + new Vector2(0, art.Frame ? 18 : 24));
                }
                break;
            case StrokeStyle.SineRibbon:
            case StrokeStyle.TwinSine:
            case StrokeStyle.StandingWave:
            case StrokeStyle.Helix:
            case StrokeStyle.Braid:
                float first = art.Frame ? style == StrokeStyle.Braid ? y : style == StrokeStyle.TwinSine ? box.Y + box.Height * .25f
                    : style == StrokeStyle.StandingWave ? box.Bottom : box.Y : y;
                float last = art.Frame ? style == StrokeStyle.Braid ? y : style == StrokeStyle.TwinSine ? box.Y + box.Height * .75f : box.Bottom : y;
                float amplitude = style switch
                {
                    StrokeStyle.SineRibbon => art.Frame ? art.Font * .16f : Math.Min(art.Font * .5f, 18),
                    StrokeStyle.TwinSine => art.Font * (art.Frame ? .12f : .3f),
                    StrokeStyle.StandingWave => Math.Abs(MathF.Sin(phase * MathF.PI)) * art.Font * (art.Frame ? .18f : .42f),
                    StrokeStyle.Helix => art.Font * (art.Frame ? .1f : .35f),
                    _ => art.Font * (art.Frame ? .2f : .45f)
                };
                int waves = style == StrokeStyle.TwinSine ? 2 : style == StrokeStyle.StandingWave ? 4 : 3;
                Wave(ref painter, art, first, amplitude, waves, phase);
                if (style is not StrokeStyle.StandingWave && (art.Frame || style != StrokeStyle.SineRibbon))
                    Wave(ref painter, art, last, amplitude, waves, phase + .5f, style == StrokeStyle.Braid ? .55f : .65f);
                break;
            case StrokeStyle.ScanBeam:
            case StrokeStyle.DoubleScan:
                Scan(ref painter, art, phase, 1);
                if (style == StrokeStyle.DoubleScan) Scan(ref painter, art, 1 - phase, .65f);
                break;
            case StrokeStyle.Radar:
                float expansion = (1 - phase) * (art.Frame ? art.Font * .5f : 20);
                var radar = art with { Box = box.Inflate(expansion), Alpha = art.Alpha * Math.Max(.3f, phase) };
                if (art.Frame) Dashes(ref painter, radar, 10, 12, 0);
                else Stroke(ref painter, radar, new(box.X - expansion, y), new(box.Right + expansion, y));
                break;
            case StrokeStyle.Echo:
                for (int i = 0; i < 3; i++)
                {
                    var echo = art with { Width = art.Width * (1 - i * .25f), Alpha = art.Alpha * (1 - i * .32f) };
                    if (art.Frame) Dashes(ref painter, echo with { Box = box.Inflate(i * (3 + art.Width)) }, 12, 10, phase * 22);
                    else
                    {
                        float offset = (i + 1) * (2 + art.Width * .6f);
                        Stroke(ref painter, echo, new(box.X, y - offset), new(box.Right, y - offset));
                    }
                }
                break;
            case StrokeStyle.Parallel:
            case StrokeStyle.MirrorFrame:
                bool mirror = style == StrokeStyle.MirrorFrame;
                float above = art.Frame ? box.Y : mirror ? y : y - 2 - art.Width;
                float below = art.Frame ? box.Bottom : mirror ? y : y + 2 + art.Width;
                float middle = (box.X + box.Right) * .5f;
                Stroke(ref painter, art, new(box.X, above), new(mirror && !art.Frame ? middle : box.Right, above));
                Stroke(ref painter, art, new(mirror && !art.Frame ? middle : box.X, below), new(box.Right, below), mirror ? .3f : .55f);
                break;
            case StrokeStyle.Embers:
                for (int i = 0, count = art.Frame ? 16 : 22; i < count; i++)
                {
                    float random = F(1, i, 9101);
                    float t = (art.Cycles * (.35f + random * .4f) + random) % 1;
                    Dot(ref painter, art, new(box.X + box.Width * (.04f + random * .92f),
                        y - t * (art.Frame ? art.Font * 1.4f : 34)), Math.Max(.7f, art.Width * .5f), .9f);
                }
                break;
            case StrokeStyle.Constellation:
                Vector2 previous = default;
                for (int i = 0, count = art.Frame ? 9 : 10; i < count; i++)
                {
                    Vector2 next = art.Frame ? new(box.X + box.Width * F(7, i, 313), box.Y + box.Height * F(7, i, 617))
                        : new(box.X + box.Width * F(3, i, 811), y - 10 + 12 * F(3, i, 823));
                    if (i > 0) Stroke(ref painter, art with { Width = art.Width * .5f }, previous, next, .35f);
                    Dot(ref painter, art, next, Math.Max(.7f, art.Width * .5f));
                    previous = next;
                }
                break;
            case StrokeStyle.Morse:
                if (art.Frame)
                {
                    ReadOnlySpan<float> pattern = [40, 16, 16, 16, 40, 16, 16];
                    float at = phase * 120;
                    foreach (float duration in pattern)
                    {
                        if (duration > 20) Path(ref painter, art, at, duration);
                        at += duration + 10;
                    }
                }
                else
                {
                    float at = phase * 120 % 40;
                    for (int i = 0; at < box.Width && painter.Remaining > 0; i++)
                    {
                        float duration = i % 3 == 0 ? 20 : 6;
                        Path(ref painter, art, at, duration);
                        at += duration + 10;
                    }
                }
                break;
            case StrokeStyle.GradientDash:
                for (int i = 0, count = art.Frame ? 16 : 14; i < count; i++)
                {
                    float increment = (art.Frame ? path : box.Width) / count;
                    Path(ref painter, art with { Alpha = art.Alpha * (.2f + .8f * i / count) },
                        i * increment + phase * (art.Frame ? path : increment), increment * .52f);
                }
                break;
            case StrokeStyle.Halo:
                float breathe = .5f + .5f * phaseSin;
                var halo = art with { Width = art.Width * (3 + 2 * breathe), Alpha = art.Alpha * .16f };
                if (art.Frame)
                {
                    Dashes(ref painter, halo, 8, 4, 0);
                    Dashes(ref painter, art with { Width = art.Width * .7f }, 8, 4, 0);
                }
                else
                {
                    Path(ref painter, halo, 0, box.Width);
                    Path(ref painter, art with { Width = art.Width * .7f }, 0, box.Width);
                }
                break;
            case StrokeStyle.Zigzag:
                Zigzag(ref painter, art, art.Frame ? box.Y : y);
                if (art.Frame) Zigzag(ref painter, art, box.Bottom);
                break;
        }
    }

    private static void Zigzag(ref FoliaPainter painter, in Art art, float y)
    {
        float step = art.Box.Width / (art.Frame ? 16 : 18);
        float amplitude = art.Frame ? Math.Min(6, art.Box.Height * .06f) : 4;
        Vector2 before = new(art.Box.X + art.Phase * step * 2, y + amplitude);
        for (int i = 1, count = art.Frame ? 16 : 18; i <= count; i++)
        {
            Vector2 after = new(before.X + step, y + (i % 2 == 0 ? amplitude : -amplitude));
            Stroke(ref painter, art, before, after);
            before = after;
        }
    }

    private static void Wave(ref FoliaPainter painter, in Art art, float y, float amplitude, int waves, float phase, float alpha = 1)
    {
        Vector2 before = new(art.Box.X, y + MathF.Sin(phase * MathF.Tau) * amplitude);
        for (int i = 1; i <= 48; i++)
        {
            float t = i / 48f;
            Vector2 after = new(art.Box.X + t * art.Box.Width, y + MathF.Sin((t * waves + phase) * MathF.Tau) * amplitude);
            Stroke(ref painter, art, before, after, alpha);
            before = after;
        }
    }

    private static void Scan(ref FoliaPainter painter, in Art art, float phase, float alpha)
    {
        float x = art.Box.X + art.Box.Width * phase;
        float height = art.Frame ? art.Box.Height : art.Width * 2;
        float y = art.Box.Y + art.Box.Height * .5f;
        float trail = Math.Max(art.Frame ? 8 : 6, art.Box.Width * (art.Frame ? .22f : .2f));
        for (int i = 0; i < 8; i++)
            Rect(ref painter, art.Camera, new(x - trail * (i - .5f) / 8, y), new(trail / 8, height), art.Color,
                art.Alpha * alpha * .25f * (1 - i / 8f));
        Rect(ref painter, art.Camera, new(x, y), new(Math.Max(1, art.Width), art.Frame ? height : art.Width * 3.2f),
            art.Color, art.Alpha * alpha);
    }

    private static void Dashes(ref FoliaPainter painter, in Art art, float length, float gap, float offset)
    {
        float stride = Math.Max(2, length + gap);
        float limit = art.Frame ? art.Box.Perimeter : art.Box.Width;
        for (float at = art.Frame ? offset % stride : art.Phase * stride; at < limit && painter.Remaining > 0; at += stride)
            Path(ref painter, art, at, Math.Min(length, limit - at));
    }

    private static void Comet(ref FoliaPainter painter, in Art art, float head, float length, float taper)
    {
        for (int i = 0; i < 10; i++)
        {
            float t = i * .1f;
            Stroke(ref painter, art with { Width = art.Width * (1 - .85f * t) },
                PerimeterPoint(art.Box, head + length * t), PerimeterPoint(art.Box, head + length * (t + .1f)), MathF.Pow(1 - t, taper));
        }
    }

    private static void Path(ref FoliaPainter painter, in Art art, float at, float length)
    {
        if (length <= 0) return;
        if (!art.Frame)
        {
            float y = art.Box.Y + art.Box.Height * .5f;
            Stroke(ref painter, art, new(art.Box.X + at, y), new(art.Box.X + Math.Min(art.Box.Width, at + length), y));
            return;
        }
        int count = Math.Max(2, (int)MathF.Ceiling(length / 6));
        Vector2 first = PerimeterPoint(art.Box, at);
        for (int i = 1; i <= count && painter.Remaining > 0; i++)
        {
            Vector2 end = PerimeterPoint(art.Box, at + length * i / count);
            Stroke(ref painter, art, first, end);
            first = end;
        }
    }

    private static Vector2 PerimeterPoint(in ArtBox box, float distance)
    {
        float d = (distance % box.Perimeter + box.Perimeter) % box.Perimeter;
        if (d <= box.Width) return new(box.X + d, box.Y);
        d -= box.Width;
        if (d <= box.Height) return new(box.Right, box.Y + d);
        d -= box.Height;
        if (d <= box.Width) return new(box.Right - d, box.Bottom);
        return new(box.X, box.Bottom - (d - box.Width));
    }

    private static void Stroke(ref FoliaPainter painter, in Art art, Vector2 a, Vector2 b, float alpha = 1) =>
        LineStroke(ref painter, art.Camera, a, b, art.Width, art.Color, art.Alpha * alpha);

    private static void Dot(ref FoliaPainter painter, in Art art, Vector2 center, float radius, float alpha = 1) =>
        Rect(ref painter, art.Camera, center, new(radius * 2), art.Color, art.Alpha * alpha, 12);
}
