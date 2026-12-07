using WinExSpectrumTest.Model;
using System;
using System.Numerics;
using WinExSpectrumTest.Audio;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaFume
{
    private readonly record struct BackgroundShape(string Kind, Vector2 Position, float Width, float Rotation,
        float Speed, float Stroke, float Alpha, bool Accent, float Depth, int AudioBand, float Gap, float GapSize);
    private BackgroundShape[] _shapes = [];
    private Vector2 _world;
    private readonly float[] _audio = new float[5];

    internal void SetAudio(ReadOnlySpan<float> features, bool playing, FoliaAudioProfile response)
    {
        if (!playing || !response.Enabled)
        {
            _audio.AsSpan().Clear();
            return;
        }
        _audio[0] = response.Curve(AudioLevel(features[FeatureIndex.Bass]));
        _audio[1] = response.Curve(AudioLevel(features[FeatureIndex.LowMid]));
        _audio[2] = response.Curve(AudioLevel(features[FeatureIndex.Mid]));
        _audio[3] = response.Curve(AudioLevel((features[FeatureIndex.Mid] + features[FeatureIndex.HighMid] + features[FeatureIndex.Presence]) / 3));
        _audio[4] = response.Curve(AudioLevel((features[FeatureIndex.Brilliance] + features[FeatureIndex.Air]) * .5f));
    }

    private static float AudioLevel(float band) => Math.Clamp((band * 255 - 10) / 190, 0, 1);
    private static readonly Vector2[] Cross = [new(-.3f,-.5f),new(.3f,-.5f),new(.3f,-.3f),new(.5f,-.3f),new(.5f,.3f),new(.3f,.3f),new(.3f,.5f),new(-.3f,.5f),new(-.3f,.3f),new(-.5f,.3f),new(-.5f,-.3f),new(-.3f,-.3f)];
    private static readonly Vector2[] Spark = [new(0,-.5f),new(.13f,-.13f),new(.5f,0),new(.13f,.13f),new(0,.5f),new(-.13f,.13f),new(-.5f,0),new(-.13f,-.13f)];
    private static readonly Vector2[] Square = [new(-.5f,-.5f),new(.5f,-.5f),new(.5f,.5f),new(-.5f,.5f)];
    private static (Vector2 World, BackgroundShape[] Shapes) PlanBackground(Article article, double viewportWidth, double viewportHeight, string seed)
    {
        double width = Math.Max(article.Width, viewportWidth * 1.2), height = Math.Max(article.Height, viewportHeight * 1.2);
        double unit = Math.Clamp(Math.Min(viewportWidth, viewportHeight) * .72, 320, 760);
        var bounds = article.Bounds;
        var paper = new PaperBounds(Math.Clamp(Math.Min(bounds.Left, bounds.Right), 0, width), Math.Clamp(Math.Min(bounds.Top, bounds.Bottom), 0, height),
            Math.Clamp(Math.Max(bounds.Left, bounds.Right), 0, width), Math.Clamp(Math.Max(bounds.Top, bounds.Bottom), 0, height));
        int baseCount = width > height ? 8 : 7, sparkCount = width > height ? 12 : 9;
        var ordered = new (int Order, BackgroundShape Shape)[baseCount + sparkCount];
        string key = FormattableString.Invariant($"{seed}:{width:R}:{height:R}");
        for (int i = 0; i < baseCount; i++)
        {
            string local = FormattableString.Invariant($"{key}:{i}");
            string kind = (i % 3) switch { 0 => "ring", 1 => "square", _ => "cross" };
            double size = unit * Mix(.82, 1.36, Seeded(local + ":size"));
            var position = HaloAnchor(paper, width, height, size, local);
            float gap = kind == "ring" ? (float)Mix(-Math.PI, Math.PI, Seeded(local + ":gap-start")) : -.18f * MathF.PI;
            float gapSize = kind == "ring" ? (float)Mix(Math.PI * .12, Math.PI * .24, Seeded(local + ":gap-size")) : .2f * MathF.PI;
            ordered[i] = (i, new(kind, position, (float)size,
                (float)Mix(-Math.PI * .2, Math.PI * .2, Seeded(local + ":rotation")), (float)Mix(-.045, .045, Seeded(local + ":rotation-speed")),
                (float)Mix(.25, 2.1, Seeded(local + ":stroke-width")), (float)Mix(.01, .16, Seeded(local + ":opacity")),
                Seeded(local + ":color") > .5, (float)Seeded(local + ":depth"), -1, gap, gapSize));
        }

        double left = width * .2, right = width * .8, top = height * .18, bottom = height * .82;
        int columns = (int)Math.Ceiling(Math.Sqrt(sparkCount * (width / Math.Max(height, 1))));
        double cellWidth = (right - left) / columns, cellHeight = (bottom - top) / Math.Ceiling((double)sparkCount / columns);
        ReadOnlySpan<int> bands = [4, 3, 2, 4, 1];
        for (int i = 0; i < sparkCount; i++)
        {
            string local = FormattableString.Invariant($"{key}:spark:{i}");
            double size = unit * Mix(.1, .24, Seeded(local + ":size"));
            double jitterX = Mix(-.32, .32, Seeded(local + ":jitter-x")) * cellWidth;
            double jitterY = Mix(-.32, .32, Seeded(local + ":jitter-y")) * cellHeight;
            double x = Math.Clamp(left + (i % columns + .5) * cellWidth + jitterX, left, right);
            double y = Math.Clamp(top + (i / columns + .5) * cellHeight + jitterY, top, bottom);
            int order = baseCount + i;
            ordered[order] = (order, new("spark", new((float)x, (float)y), (float)size,
                (float)Mix(-Math.PI, Math.PI, Seeded(local + ":rotation")), (float)Mix(-.18, .18, Seeded(local + ":rotation-speed")),
                (float)Mix(.75, 1.7, Seeded(local + ":stroke-width")), (float)Mix(.08, .22, Seeded(local + ":opacity")),
                Seeded(local + ":color") > .5, (float)Seeded(local + ":depth"), bands[i % bands.Length], -.18f * MathF.PI, .2f * MathF.PI));
        }
        Array.Sort(ordered, static (a, b) => a.Shape.Depth == b.Shape.Depth ? a.Order.CompareTo(b.Order) : a.Shape.Depth.CompareTo(b.Shape.Depth));
        var shapes = new BackgroundShape[ordered.Length];
        for (int i = 0; i < ordered.Length; i++)
            shapes[i] = ordered[i].Shape;
        return (new((float)width, (float)height), shapes);
    }

    private static Vector2 HaloAnchor(in PaperBounds bounds, double width, double height, double size, string key)
    {
        double x, y;
        if (Seeded(key + ":inside-chance") < .22)
        {
            x = Mix(bounds.Left + size * .12, bounds.Right - size * .12, Seeded(key + ":inside-x"));
            y = Mix(bounds.Top + size * .12, bounds.Bottom - size * .12, Seeded(key + ":inside-y"));
        }
        else
        {
            int side = (int)Math.Floor(Seeded(key + ":side") * 4) % 4;
            if (side < 2)
            {
                double overflow = size * Mix(.16, .24, Seeded(key + ":overflow-x"));
                double jitter = size * Mix(-.18, .18, Seeded(key + ":span-jitter-y"));
                x = side == 0 ? bounds.Left - overflow : bounds.Right + overflow;
                y = Mix(bounds.Top - size * .12, bounds.Bottom + size * .12, Seeded(key + ":y")) + jitter;
            }
            else
            {
                double overflow = size * Mix(.16, .24, Seeded(key + ":overflow-y"));
                double jitter = size * Mix(-.18, .18, Seeded(key + ":span-jitter-x"));
                x = Mix(bounds.Left - size * .12, bounds.Right + size * .12, Seeded(key + ":x")) + jitter;
                y = side == 2 ? bounds.Top - overflow : bounds.Bottom + overflow;
            }
        }
        return new((float)Math.Clamp(x, 0, width), (float)Math.Clamp(y, 0, height));
    }

    private static double Mix(double a, double b, double amount) => a + (b - a) * amount;

    private void WriteBackground(AppSettings settings, ref FoliaPainter p, Vector3 camera, double time, Vector3 secondary, Vector3 accent)
    {
        var center = _world * .5f;
        var view = new Vector2(center.X + (camera.X - center.X) * .9f,
            center.Y + (camera.Y - center.Y) * .74f - Math.Clamp(p.Height * .22f / Math.Max(camera.Z, .001f), 48, 180));
        float scale = Math.Clamp(camera.Z * .94f, .22f, 2.24f);
        foreach (ref readonly var shape in _shapes.AsSpan())
        {
            var parallax = (view - center) * ((1 - (.58f + .58f * shape.Depth)) * .72f);
            var position = new Vector2(p.Width * .5f, p.Height * .5f) + (shape.Position + parallax - view) * scale;
            float audio = shape.AudioBand >= 0 ? _audio[shape.AudioBand] : 0;
            float size = shape.Width * (shape.AudioBand >= 0 ? .95f + .5f * audio : 1) * scale;
            if (position.X + size < 0 || position.Y + size < 0 || position.X - size > p.Width || position.Y - size > p.Height)
                continue;
            float rotation = shape.Rotation + (float)time * shape.Speed, cos = MathF.Cos(rotation), sin = MathF.Sin(rotation);
            float alpha = settings.FoliaFumeGeometryOpacity * 2 * shape.Alpha * (shape.AudioBand >= 0 ? .85f + .7f * audio : 1);
            var points = shape.Kind == "spark" ? Spark : shape.Kind == "cross" ? Cross : Square;
            int segments = shape.Kind == "ring" ? 96 : points.Length;
            for (int segment = 0; segment < segments; segment++)
            {
                Vector2 a, b;
                if (shape.Kind == "ring")
                {
                    float angle = shape.Gap + shape.GapSize, sweep = MathF.Tau - shape.GapSize;
                    float start = angle + sweep * segment / segments, end = angle + sweep * (segment + 1) / segments;
                    a = new Vector2(MathF.Cos(start), MathF.Sin(start)) * .5f;
                    b = new Vector2(MathF.Cos(end), MathF.Sin(end)) * .5f;
                }
                else
                {
                    a = points[segment];
                    b = points[(segment + 1) % points.Length];
                }
                int pieces = shape.Kind == "spark" ? 1 : Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(a, b) * size / 18));
                for (int piece = 0; piece < pieces; piece++)
                {
                    Vector2 from = Vector2.Lerp(a, b, (float)piece / pieces), to = Vector2.Lerp(a, b, (float)(piece + 1) / pieces);
                    var midpoint = (from + to) * .5f;
                    Vector3 color;
                    float opacity;
                    if (shape.Kind == "spark")
                    {
                        color = shape.Accent ? accent : secondary;
                        opacity = alpha;
                    }
                    else
                    {
                        float t = Math.Clamp(.5f + Vector2.Dot(midpoint, new(.55f, .28f)) / (2 * (.55f * .55f + .28f * .28f)), 0, 1);
                        float amount = t < .28f ? t / .28f * .24f : t < .54f ? .24f + (t - .28f) / .26f * .38f : .62f + (t - .54f) / .46f * .38f;
                        float gain = t < .28f ? .18f + t / .28f * .4f : t < .54f ? .58f + (t - .28f) / .26f * .34f : .92f - (t - .54f) / .46f * .22f;
                        color = Vector3.Lerp(secondary, accent, amount);
                        opacity = alpha * gain;
                    }
                    var x = position + new Vector2(from.X * cos - from.Y * sin, from.X * sin + from.Y * cos) * size;
                    var y = position + new Vector2(to.X * cos - to.Y * sin, to.X * sin + to.Y * cos) * size;
                    if (shape.Kind != "spark")
                        p.Line(x.X, x.Y, y.X, y.Y, color, opacity * .56f, Math.Max(shape.Stroke * .28f, .14f) * scale);
                    p.Line(x.X, x.Y, y.X, y.Y, color, opacity, (shape.Kind == "spark" ? shape.Stroke : Math.Max(shape.Stroke * .92f, .78f)) * scale);
                }
            }
        }
    }
}
