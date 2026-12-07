using WinExSpectrumTest.Model;
using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaLumiere
{
    private void WriteWindow(AppSettings settings, ref FoliaPainter p, FoliaTextAtlas atlas, double time)
    {
        _window.BeginFrame(time);
        WriteBursts(ref p, atlas, time);
        // Lay the flight trails behind the lit ink.
        if (settings.FoliaLumiereTrails && settings.FoliaLumiereDecay > 0)
        {
            for (int line = _window.Low; line <= _window.High; line++)
            {
                _window.BeginLine(line);
                int firstTrail = p.Count;
                _window.WriteTrails(ref p, _lit, _effectKeyLight);
                p.FadeFrom(firstTrail, settings.FoliaLumiereDecay);
            }
        }
        for (int line = _window.Low; line <= _window.High; line++)
        {
            _window.BeginLine(line);
            var glyphs = atlas.Lines[line].Glyphs;
            float focus = _window.LineFocus;
            for (int i = 0; i < glyphs.Length; i++)
            {
                var pose = _window.Resolve(i);
                float alpha = pose.Alpha * FoliaPainter.Ease((float)time / .6f);
                if (alpha <= .003f)
                    continue;
                float x = pose.Position.X, y = pose.Position.Y, font = pose.Font, rotation = pose.Rotation, flying = pose.Flying;
                ref readonly var glyph = ref glyphs[i];
                float lit = FoliaPainter.Ease((float)((time - glyph.Start) / Math.Max(.3, glyph.End - glyph.Start)));
                float age = (float)(time - glyph.Start);
                float flash = age <= 0 ? 0 : age < .15f ? FoliaPainter.Ease(age / .15f) : MathF.Exp(-(age - .15f) / .45f);
                float illumination = Illumination(x / p.Height, y / p.Height);
                float heat = Math.Clamp(illumination * 1.3f + flash * .2f, 0, 1);
                float revealed = Math.Min(1, settings.FoliaLumiereUnlitOpacity + illumination * .45f + flying * .4f);
                float opacity = alpha * (revealed * (1 - lit) + lit * Math.Min(1, .55f + .4f * heat + .3f * flying));
                Vector3 hot = Vector3.Lerp(_lit, Vector3.One, Math.Clamp(.08f * illumination + .1f * flash + .25f * flying, 0, 1));
                if (glyph.ActiveColor is { } keyword) hot = KeywordLight(hot, keyword, .6f);
                Vector3 cold = Vector3.Lerp(_unlit, _lit, illumination * .35f);
                Vector3 color = Vector3.Lerp(cold, hot * _faceTone, lit);
                float faceEmission = _textKeyLight > 0 ? focus * lit * (_textKeyLight + .12f * illumination) : 0;
                var star = _window.Star(i);
                p.LumiereGlyph(glyph.Glyph, x, y, font, color, opacity, rotation, faceEmission,
                    _window.LightAnchor(i), focus * flash, font * .19f * star.W, star.Z, _effectKeyLight);
            }
        }
    }
    internal static Vector3 KeywordLight(Vector3 light, Vector3 keyword, float amount)
    {
        float peak = Math.Max(keyword.X, Math.Max(keyword.Y, keyword.Z));
        Vector3 hue = peak > .0001f ? keyword / peak : Vector3.One;
        Vector3 mixed = Vector3.Lerp(light, hue, amount);
        float mixedPeak = Math.Max(mixed.X, Math.Max(mixed.Y, mixed.Z));
        float target = Math.Max(light.X, Math.Max(light.Y, light.Z));
        return mixedPeak > .0001f ? mixed * (target / mixedPeak) : light;
    }
    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
