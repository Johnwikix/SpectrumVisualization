using WinExSpectrumTest.Model;
using System;
using System.Threading;
using System.Numerics;
namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Original article placement and camera focus compiled to immutable native arrays.</summary>
internal sealed partial class FoliaFume
{
    private sealed record Row(int First, int End, Vector2 Position, float[] Offsets);
    private sealed record Block(int Line, Vector2 Position, Vector2 Size, float Font, float LineHeight, bool Hero, Row[] Rows);
    private long _atlasIdentity;
    private float _width, _height, _scale;
    private Block[] _blocks = [];
    private Vector3[] _camera = [];
    internal void Prepare(FoliaTextAtlas atlas, float width, float height, float scale, string family, int weight, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (atlas.Identity == _atlasIdentity && width == _width && height == _height && scale == _scale)
            return;
        double viewportWidth = FoliaPlanNumber.FromSingle(width), viewportHeight = FoliaPlanNumber.FromSingle(height);
        var article = PlanArticle(atlas, viewportWidth, viewportHeight, FoliaPlanNumber.FromSingle(scale), token);
        Block[] blocks = [];
        Vector3[] camera = [];
        BackgroundShape[] shapes = [];
        Vector2 world = _world;
        if (article != null)
        {
            camera = FoliaFumeCameraSamples.Sample(article.Blocks, atlas.Lines, viewportWidth, viewportHeight, token);
            (world, shapes) = PlanBackground(article, viewportWidth, viewportHeight, atlas.Seed + ":Spectrum reference");
            blocks = new Block[article.Blocks.Length];
            for (int bi = 0; bi < blocks.Length; bi++)
            {
                token.ThrowIfCancellationRequested();
                var block = article.Blocks[bi];
                var rows = new Row[block.Rows.Length];
                for (int ri = 0; ri < rows.Length; ri++)
                {
                    var row = block.Rows[ri];
                    var offsets = new float[row.End - row.Start];
                    for (int gi = 0; gi < offsets.Length; gi++)
                        offsets[gi] = FoliaPlanNumber.ToSingle(row.PrefixWidths[gi]);
                    rows[ri] = new(row.Start, row.End, new(FoliaPlanNumber.ToSingle(row.Left), FoliaPlanNumber.ToSingle(row.Top)), offsets);
                }
                blocks[bi] = new(block.Line, new(FoliaPlanNumber.ToSingle(block.X), FoliaPlanNumber.ToSingle(block.Y)),
                    new(FoliaPlanNumber.ToSingle(block.Width), FoliaPlanNumber.ToSingle(block.Height)),
                    FoliaPlanNumber.ToSingle(block.Font), FoliaPlanNumber.ToSingle(block.LineHeight), block.Hero, rows);
            }
        }
        token.ThrowIfCancellationRequested();
        _blocks = blocks;
        _camera = camera;
        _world = world;
        _shapes = shapes;
        _atlasIdentity = atlas.Identity;
        _width = width;
        _height = height;
        _scale = scale;
    }
    internal void Write(AppSettings settings, ref FoliaPainter p, FoliaTextAtlas atlas, int index, double time, Vector3 primary, Vector3 secondary, Vector3 accent)
    {
        if (_camera.Length == 0)
            return;
        float phase = Math.Clamp((float)time * 20, 0, _camera.Length - 1);
        int first = Math.Min((int)phase, _camera.Length - 2);
        Vector3 camera = Vector3.Lerp(_camera[first], _camera[first + 1], phase - first);
        if (settings.FoliaFumeGeometry)
            WriteBackground(settings, ref p, camera, time, secondary, accent);
        foreach (var block in _blocks)
        {
            Vector2 origin = new(p.Width * .5f + (block.Position.X - camera.X) * camera.Z, p.Height * .5f + (block.Position.Y - camera.Y) * camera.Z);
            if (origin.X + block.Size.X * camera.Z < -180 || origin.Y + block.Size.Y * camera.Z < -180 || origin.X > p.Width + 180 || origin.Y > p.Height + 180)
                continue;
            var line = atlas.Lines[block.Line];
            float font = block.Font * camera.Z;
            if (time >= line.Source.Start && time <= line.Source.End)
            {
                float phaseLine = Math.Clamp((float)((time - line.Source.Start) / Math.Max(.18, line.Source.End - line.Source.Start)), 0, 1);
                float envelope = phaseLine <= .8f ? 1 - MathF.Pow(1 - phaseLine / .8f, 3) : 1 - MathF.Pow((phaseLine - .8f) / .2f, 3);
                float glowAlpha = (block.Hero ? .16f : .12f) + envelope * (block.Hero ? .26f : .2f);
                foreach (var glowRow in block.Rows)
                    for (int gi = glowRow.First; gi < Math.Min(glowRow.End, line.Glyphs.Length); gi++)
                    {
                        ref readonly var glyph = ref line.Glyphs[gi];
                        Vector2 point = origin + (glowRow.Position + new Vector2(glowRow.Offsets[gi - glowRow.First], 0)) * camera.Z;
                        p.GlyphCentered(glyph.Glyph, point.X + glyph.Glyph.Advance * font * .5f,
                            point.Y + block.LineHeight * camera.Z * .52f, font, accent, glowAlpha, glow: 1);
                    }
            }
            foreach (var row in block.Rows)
                for (int gi = row.First; gi < Math.Min(row.End, line.Glyphs.Length); gi++)
                {
                    ref readonly var glyph = ref line.Glyphs[gi];
                    double start = glyph.Start, end = glyph.End;
                    double durationGlyph = Math.Max(.001, end - start), trailStart = start + durationGlyph * .18;
                    bool waiting = time < start;
                    float activeAlpha = block.Hero ? .985f : .92f, waitingAlpha = block.Hero ? .06f : .035f;
                    float passedAlpha = block.Hero ? .74f : .58f;
                    float span = Math.Clamp((float)(line.Source.End - line.Source.Start) * (block.Hero ? .42f : .52f), .45f, 1.45f);
                    float trail = MathF.Pow(Math.Clamp((float)(time - trailStart) / span, 0, 1), 1.35f);
                    float progress = Math.Clamp((float)((time - start) / durationGlyph) + .16f, 0, 1);
                    float enter = 1 - MathF.Pow(1 - progress, 3);
                    float opacity = waiting ? waitingAlpha : time <= trailStart ? waitingAlpha + (activeAlpha - waitingAlpha) * enter : activeAlpha + (passedAlpha - activeAlpha) * trail;
                    Vector3 color = waiting ? primary : Vector3.Lerp(glyph.ActiveColor ?? accent, primary, .18f + trail * .82f);
                    Vector2 xy = origin + (row.Position + new Vector2(row.Offsets[gi - row.First], 0)) * camera.Z;
                    float baseline = xy.Y + block.LineHeight * camera.Z * .52f;
                    float glow = (waiting ? 0 : time <= trailStart ? .84f * enter : .1f + .16f * (1 - trail)) * settings.FoliaFumeGlow;
                    p.GlyphCentered(glyph.Glyph, xy.X + glyph.Glyph.Advance * font * .5f, baseline, font, color, opacity,
                        glow: glow, emission: (block.Hero ? .58f : .42f) * glow, paperWhite: block.Line == index ? 1 : 0);
                    float lead = Math.Clamp((float)Math.Min(durationGlyph * .86, (line.Source.End - line.Source.Start) * .16), .055f, block.Hero ? .2f : .16f);
                    double activation = trailStart - lead, finish = trailStart + lead * .42;
                    if (time > activation && time < finish)
                    {
                        bool dropping = time <= trailStart;
                        float drop = dropping ? 1 - MathF.Pow(1 - Math.Clamp((float)(time - activation) / lead, 0, 1), 3) : 1;
                        float fade = FoliaPainter.Ease((float)(time - trailStart) / (lead * .42f));
                        float pulse = dropping ? .18f + .82f * MathF.Pow(drop, .78f) : MathF.Pow(1 - fade, 1.2f);
                        float width = Math.Max(glyph.Glyph.Advance * font * .88f, font * .56f) + font * (block.Hero ? .18f : .12f);
                        float height = font * (block.Hero ? .72f : .62f);
                        float centerY = baseline - font * .38f - block.LineHeight * camera.Z * (block.Hero ? .24f : .2f) * (1 - drop);
                        p.Shape(1, xy.X + glyph.Glyph.Advance * font * .5f - width * .5f, centerY - height * .5f, width, height, accent, pulse * (block.Hero ? .82f : .72f));
                    }
                }
        }
    }
}
