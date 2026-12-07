using System;
using System.Threading;
using System.Numerics;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Audio;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Prepares immutable Sonnet scene data at song, font and viewport changes.</summary>
internal sealed partial class FoliaSonnet
{
    private sealed record TextRun(float Font, float Rotation, string Role, NativeGlyph[] Glyphs, FoliaSonnetTextDecor Decor, Vector3? KeywordColor);
    private readonly record struct NativeGlyph(FoliaGlyph Glyph, Vector2 Base, Vector2 Enter, float EntryRotation, double Start, double Settle, Vector3? EmphasisColor);
    private readonly record struct CameraFrame(Vector2 Focus, Vector2 Offset, float Scale, float Rotation);
    private sealed record Shot(string Kind, double Start, double End, Vector4 Camera, int Ordinal, TextRun[] Text, CameraFrame[] Frames,
        FoliaSonnetGraphics Graphics, double[] Cues, int Paragraph, double ParagraphStart, uint TransitionSeed, Transition? Enter, Transition? Exit);
    private long _atlasIdentity;
    private float _width, _height, _scale;
    private Shot[] _shots = [];
    internal int ChromaticCount { get; private set; }
    internal int GraphicsCount { get; private set; }
    internal int OverlayCount { get; private set; }
    internal int SubtitleCount { get; set; }
    internal Vector4 PostProcess { get; private set; } = new(0, 0, 1, 0);
    internal FoliaMotionFrame Motion;
    private float _iconAudio;
    private FoliaAudioProfile _audioResponse;

    internal void SetAudio(ReadOnlySpan<float> features, double elapsed, bool playing, FoliaAudioProfile response)
    {
        _audioResponse = response;
        if (!playing || !response.Enabled)
        {
            _iconAudio = 0;
            return;
        }
        float energy = features[FeatureIndex.Bass] * .34f + features[FeatureIndex.Mid] * .52f + features[FeatureIndex.Energy] * .14f;
        float target = Math.Min(1, MathF.Pow(Math.Max(0, (energy - .08f) / .92f), .68f) * 1.35f);
        _iconAudio += (target - _iconAudio) * (1 - MathF.Exp(-(float)Math.Clamp(elapsed, 0, .1) * (target > _iconAudio ? 25 : 10.5f)));
    }

    internal void Prepare(FoliaTextAtlas atlas, float width, float height, float fontScale, string family, int weight, CancellationToken token = default)
    {
        if (atlas.Identity == _atlasIdentity && width == _width && height == _height && fontScale == _scale)
            return;
        _shots = ReadPlan(atlas, width, height, fontScale, family, weight, token);
        _atlasIdentity = atlas.Identity;
        _width = width;
        _height = height;
        _scale = fontScale;
    }

    internal void Write(AppSettings settings, ref FoliaPainter p, double time, Vector3 primary, Vector3 secondary, Vector3 accent, bool showLyrics = true)
    {
        ChromaticCount = GraphicsCount = OverlayCount = SubtitleCount = 0;
        PostProcess = new(0, 0, 1, 0);
        if (_shots.Length == 0)
            return;
        int si = 0;
        while (si + 1 < _shots.Length && _shots[si + 1].Start <= time)
            si++;
        var shot = _shots[si];
        var cameraMotion = settings.FoliaCameraMotion;
        bool transitions = cameraMotion == FoliaCameraMotion.Full || cameraMotion == FoliaCameraMotion.Custom && settings.FoliaSonnetTransitions;
        PostProcess = ResolveTransition(si, time, transitions);
        float phase = Math.Clamp((float)((time - shot.Start) / Math.Max(.001, shot.End - shot.Start)), 0, 1) * (shot.Frames.Length - 1);
        int a = Math.Min((int)phase, shot.Frames.Length - 2);
        float blend = phase - a;
        var one = shot.Frames[a];
        var two = shot.Frames[a + 1];
        Vector2 focus = Vector2.Lerp(one.Focus, two.Focus, blend), offset = Vector2.Lerp(one.Offset, two.Offset, blend);
        float cameraScale = shot.Camera.Z * (one.Scale + (two.Scale - one.Scale) * blend);
        float angle = shot.Camera.W + one.Rotation + (two.Rotation - one.Rotation) * blend;
        float frameScale = one.Scale + (two.Scale - one.Scale) * blend;
        if (time > shot.End)
        {
            float drift = (1 - MathF.Exp(-(float)(time - shot.End) * .4f)) * 2;
            var tail = shot.Frames[^1];
            var previous = shot.Frames[(shot.Frames.Length - 1) * 4 / 5];
            offset += (tail.Offset - previous.Offset) * drift;
            cameraScale += shot.Camera.Z * (tail.Scale - previous.Scale) * drift;
            angle += (tail.Rotation - previous.Rotation) * drift;
        }
        float travel = cameraMotion == FoliaCameraMotion.Reduced ? .22f : 1;
        if (cameraMotion == FoliaCameraMotion.Reduced)
        {
            var first = shot.Frames[0];
            focus = Vector2.Lerp(first.Focus, focus, travel);
            offset = Vector2.Lerp(first.Offset, offset, travel);
            frameScale = first.Scale + (frameScale - first.Scale) * travel;
            float initialScale = shot.Camera.Z * first.Scale, initialAngle = shot.Camera.W + first.Rotation;
            cameraScale = initialScale + (cameraScale - initialScale) * travel;
            angle = initialAngle + (angle - initialAngle) * travel;
        }
        cameraScale *= 1 + (Motion.OnsetAmount * .06f + Motion.LowAmount * .05f) * travel;
        angle += Motion.OnsetAmount * Motion.Sign * (.6f * MathF.PI / 180) * travel;
        PostProcess = PostProcess with
        {
            Y = Math.Max(PostProcess.Y, Motion.LowAmount * .6f * travel),
            W = Motion.Low > .01f ? (float)(time % 997) : PostProcess.W
        };
        float c = MathF.Cos(angle), s = MathF.Sin(angle);
        Vector2 anchor = new(p.Width * (shot.Kind == "poster-blocks" ? .5f : .5f + shot.Camera.X),
            p.Height * (shot.Kind == "poster-blocks" ? .5f : .48f + shot.Camera.Y + (shot.Ordinal % 2 == 1 ? .025f : -.025f)));
        anchor += new Vector2(offset.X * p.Width, offset.Y * p.Height);
        int firstGraphics = p.Count;
        double lastCue = shot.Start;
        double lastOnset = double.NegativeInfinity;
        foreach (double cue in shot.Cues)
        {
            lastCue = Math.Max(lastCue, cue);
            if (cue <= time)
                lastOnset = Math.Max(lastOnset, cue);
        }
        bool scheduledIcons = !_audioResponse.IsCustom || Motion.Active;
        float iconResponse = scheduledIcons ? (float)Math.Exp(-(time - lastOnset) / .3 * 2.3) : _iconAudio;
        float lineAlpha = Motion.Active ? .78f + Motion.Treble * .22f : 1;
        if (!_audioResponse.IsCustom)
        {
            iconResponse += (1 - iconResponse) * _audioResponse.Curve(_iconAudio) * .65f;
            lineAlpha = .92f + _audioResponse.Curve(Motion.Treble) * .08f;
        }
        shot.Graphics.Write(settings, ref p, time, shot.Start, shot.End, lastCue, focus, anchor,
            new(offset.X * p.Width, offset.Y * p.Height), cameraScale, angle, frameScale, primary, secondary, lineAlpha, scheduledIcons, iconResponse);
        if (showLyrics && settings.FoliaSonnetGuides) WriteGuides(ref p, shot, time, focus, anchor, cameraScale, angle, secondary);
        if (showLyrics && settings.FoliaSonnetFixedGeometry)
        {
            var cameraMatrix = Matrix3x2.CreateTranslation(-focus) * Matrix3x2.CreateScale(cameraScale) * Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(anchor);
            foreach (var text in shot.Text)
                if (text.Glyphs.Length > 0)
                    text.Decor.Write(ref p, time, text.Glyphs[0].Start, text.Glyphs[0].Settle, shot.Start, shot.End, text.Font, text.Rotation, cameraMatrix, primary, secondary, text.KeywordColor ?? accent);
        }
        GraphicsCount = p.Count - firstGraphics;
        if (!showLyrics) return;
        int firstInstance = p.Count;
        for (int layer = 0; layer < 2; layer++)
        {
        foreach (var text in shot.Text)
        {
            bool decorative = text.Role == "decoration";
            if (layer == 0 && decorative)
                continue;
            foreach (ref readonly var g in text.Glyphs.AsSpan())
            {
                if (time < g.Start)
                    continue;
                float reveal = Math.Clamp((float)((time - g.Start) / Math.Max(.08, g.Settle - g.Start)), 0, 1);
                reveal = reveal >= 1 ? 1 : 1 - MathF.Pow(2, -10 * reveal);
                float entry = 1 - reveal;
                float scale = (text.Role is "hero" or "semi-hero") && shot.Kind == "type-impact" ? .52f + reveal * .48f : .86f + reveal * .14f;
                Vector2 point = (g.Base + g.Enter * entry - focus) * cameraScale;
                Vector2 position = anchor + new Vector2(point.X * c - point.Y * s, point.X * s + point.Y * c);
                float font = text.Font * scale * cameraScale;
                if (layer == 0)
                {
                    bool emphasis = text.Role is "hero" or "semi-hero";
                    float merge = FoliaMotion.Bezier(.65f, 0, .35f, 1, reveal);
                    float distance = text.Font * (emphasis ? .025f : .01f) * (1 - merge * .8f) * scale * cameraScale;
                    float rotation = angle + text.Rotation + g.EntryRotation * entry;
                    float cos = MathF.Cos(rotation), sin = MathF.Sin(rotation);
                    var delta = new Vector2(distance * cos + distance * .5f * sin, distance * sin - distance * .5f * cos);
                    float alpha = (.16f + reveal * .84f) * (emphasis ? .8f : .5f);
                    p.Glyph(g.Glyph, position.X - delta.X - g.Glyph.Advance * font * .5f, position.Y - delta.Y - font * .6f,
                        font, primary * new Vector3(0, 1, 1), alpha, rotation, glow: 1 + Motion.LowAmount * .7f);
                    p.Glyph(g.Glyph, position.X + delta.X - g.Glyph.Advance * font * .5f, position.Y + delta.Y - font * .6f,
                        font, primary * new Vector3(1, 0, 68f / 255), alpha, rotation, glow: 1 + Motion.LowAmount * .7f);
                    continue;
                }
                p.Glyph(g.Glyph, position.X - g.Glyph.Advance * font * .5f, position.Y - font * .6f, font,
                    decorative ? g.EmphasisColor ?? accent : primary, decorative ? .12f : .16f + reveal * .84f, angle + text.Rotation + g.EntryRotation * entry,
                    glow: decorative ? 0 : 1, outline: decorative, glowColor: g.EmphasisColor, paperWhite: decorative ? 0 : 1);
            }
        }
        if (layer == 0)
            ChromaticCount = p.Count - firstInstance;
        }
    }
}
