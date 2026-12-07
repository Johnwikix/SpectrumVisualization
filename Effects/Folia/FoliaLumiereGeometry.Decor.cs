using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaLumiereGeometry
{
    internal Vector4 Star(int index) => _lines[_activeLine].Glyphs[index].Star;

    internal void WriteTrails(ref FoliaPainter p, Vector3 color, float keyLight)
    {
        double time = _time, start = _slideStart;
        if (!double.IsFinite(start) || time > start + 1.5 + .45)
            return;
        double from = Math.Max(start, time - .45);
        if (time - from < .001)
            return;
        var line = _lines[_activeLine];
        var timedGlyphs = _lyrics[_activeLine].Glyphs;
        bool flying = false;
        // Most slides do not fly. Inspect the small transform history before resolving every
        // glyph at 21 sample times; those discarded poses were the dominant CPU frame cost.
        for (int sample = 0; sample <= 20 && !flying; sample++)
        {
            var transform = ComputeTransform(_activeLine, from + (time - from) * sample / 20);
            for (int m = 0; m < transform.Moves; m++)
                flying |= _moves[m].Fly;
        }
        if (!flying)
        {
            _transform = ComputeTransform(_activeLine, time);
            return;
        }
        for (int sample = 0; sample <= 20; sample++)
        {
            _time = from + (time - from) * sample / 20;
            _transform = ComputeTransform(_activeLine, _time);
            for (int m = 0; m < _transform.Moves; m++)
                flying |= _moves[m].Fly;
            for (int glyph = 0; glyph < timedGlyphs.Length; glyph++)
            {
                if (line.Glyphs[glyph].LightAnchor == Vector2.Zero)
                    continue;
                var pose = Resolve(glyph);
                float wobble = MathF.Sin(sample * .9f + line.Glyphs[glyph].Wobble + (float)_time * 6) * _hero * .02f * (1 - sample / 20f);
                _trailPoints[glyph * 21 + sample] = LightAnchorPosition(glyph, pose) + new Vector2(wobble, -wobble * .6f);
            }
        }
        _time = time;
        _transform = ComputeTransform(_activeLine, time);
        if (!flying)
            return;
        float trailLight = keyLight * (.35f + .65f * _transform.Focus);
        for (int glyph = 0; glyph < timedGlyphs.Length; glyph++)
        {
            if (line.Glyphs[glyph].LightAnchor == Vector2.Zero)
                continue;
            var points = _trailPoints.AsSpan(glyph * 21, 21);
            float length = 0;
            for (int sample = 1; sample < points.Length; sample++)
                length += Vector2.Distance(points[sample - 1], points[sample]);
            float strength = Math.Min(1, length / (_hero * 3));
            if (strength <= .05f)
                continue;
            var pose = Resolve(glyph);
            float alpha = pose.Alpha * .55f * strength;
            float sung = FoliaPainter.Ease((float)(time - timedGlyphs[glyph].Start) / .15f);
            Vector3 tint = timedGlyphs[glyph].ActiveColor is { } keyword
                ? Vector3.Lerp(color, FoliaLumiere.KeywordLight(color, keyword, .6f), sung) : color;
            for (int sample = 1; sample < points.Length; sample++)
            {
                float head = sample / 20f;
                p.Line(points[sample - 1].X, points[sample - 1].Y, points[sample].X, points[sample].Y, tint,
                    alpha * head, .75f + .55f * head, coveredEmission: trailLight * sung * head);
            }
        }
    }
}
