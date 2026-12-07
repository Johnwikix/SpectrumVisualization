using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaLumiere
{
    private readonly record struct Burst(int Line, int Glyph, double Time, float Size, float Offset, Vector3 Tint);
    private Burst[] _bursts = [];
    private bool _hasOpening;
    private float _sceneIntensity = 1;

    private float BurstBoost(double time)
    {
        float boost = 0;
        foreach (ref readonly var burst in _bursts.AsSpan())
        {
            double age = time - burst.Time;
            if (age >= 0 && age <= .6)
                boost += .18f * MathF.Exp(-(float)age / .1f);
        }
        return Math.Min(boost, .45f);
    }

    private void WriteBursts(ref FoliaPainter painter, FoliaTextAtlas atlas, double time)
    {
        int count = 0;
        foreach (ref readonly var burst in _bursts.AsSpan())
        {
            float age = (float)(time - burst.Time);
            if (age < 0 || age > .6f || burst.Line < _window.Low || burst.Line > _window.High)
                continue;
            _window.BeginLine(burst.Line);
            if (_window.LightAnchor(burst.Glyph) == Vector2.Zero)
                continue;
            var anchor = _window.Resolve(burst.Glyph);
            float opacity = anchor.Alpha * FoliaPainter.Ease((float)time / .6f);
            if (opacity <= .003f)
                continue;
            if (++count > 14)
                break;
            var center = _window.LightAnchorPosition(burst.Glyph, anchor);
            float length = anchor.Font * burst.Size * .66f;
            float x = center.X, y = center.Y;
            float rotation = anchor.Rotation + .2f * burst.Offset;
            Vector3 color = Vector3.Lerp(_light, burst.Tint, .85f);
            if (atlas.Lines[burst.Line].Glyphs[burst.Glyph].ActiveColor is { } keyword)
                color = Vector3.Lerp(color, KeywordLight(_light, keyword, .7f), .8f);
            Vector3 core = Vector3.Lerp(color, Vector3.One, .75f);
            float envelope = opacity * Math.Clamp(age / .03f, 0, 1) * MathF.Exp(-Math.Max(0, age - .03f) / .16f);
            float spread = 1 + 2 * age;
            float vertical = Math.Max(1, length * OutExpo(age / .08f));
            float horizontal = Math.Max(1, length * .62f * OutExpo((age - .02f) / .1f));
            float horizontalAlpha = Math.Clamp((age - .02f) / .03f, 0, 1);
            float ring = 1 - MathF.Pow(1 - Math.Clamp(age / .4f, 0, 1), 3);
            float scatter = _effectKeyLight * .25f;
            Sprite(ref painter, 19, x, y, length * .9f * ring, length * .9f * ring,
                color, opacity * .35f * (1 - ring) * Math.Clamp(age / .03f, 0, 1), coveredEmission: scatter);
            Sprite(ref painter, 26, x, y, vertical, length * .1f * spread, color, .6f * envelope,
                rotation + MathF.PI / 2, coveredEmission: scatter);
            Sprite(ref painter, 26, x, y, horizontal, length * .09f * spread, color,
                .55f * envelope * horizontalAlpha, rotation, coveredEmission: scatter);
            Sprite(ref painter, 26, x, y, vertical, length * .02f * spread, core, envelope, rotation + MathF.PI / 2, .7f);
            Sprite(ref painter, 26, x, y, horizontal, length * .018f * spread, core, .95f * envelope * horizontalAlpha, rotation, emission: .7f);
            float flash = length * (.35f + .8f * age);
            Sprite(ref painter, 17, x, y, flash, flash, core, opacity * MathF.Exp(-age / .07f), emission: 1);
        }
    }
    private static float OutExpo(float t) => t >= 1 ? 1 : 1 - MathF.Pow(2, -10 * Math.Clamp(t, 0, 1));
    private static void Sprite(ref FoliaPainter painter, int kind, float x, float y, float width, float height,
        Vector3 color, float alpha, float rotation = 0, float emission = 0, float coveredEmission = 0)
        => painter.Shape(kind, x - width * .5f, y - height * .5f, width, height, color, alpha, rotation,
            emission: emission, coveredEmission: coveredEmission);
}
