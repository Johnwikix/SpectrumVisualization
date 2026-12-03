using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnet
{
    private static readonly FoliaSonnetGraphics EmptyGeometry = FoliaSonnetGraphics.Record([], CancellationToken.None);

    private static Shot[] Plan(FoliaTextAtlas atlas, float outputWidth, float outputHeight, float outputScale,
        string family, int weight, CancellationToken token)
    {
        double width = FoliaPlanNumber.FromSingle(outputWidth), height = FoliaPlanNumber.FromSingle(outputHeight);
        double scale = FoliaPlanNumber.FromSingle(outputScale);
        ShotPlan[] program = PlanShots(atlas, token);
        var offsets = new int[atlas.Lines.Length][];
        var shots = new List<Shot>(program.Length);
        foreach (var source in program)
        {
            token.ThrowIfCancellationRequested();
            var groups = new TextSegment[source.Lines.Length][];
            int count = 0, words = 0;
            for (int i = 0; i < groups.Length; i++)
            {
                var line = source.Lines[i];
                var segments = new List<TextSegment>(line.Segments.Length);
                foreach (var segment in line.Segments)
                {
                    if (FoliaLyricLayoutWords.Trim(segment.Text).IsEmpty) continue;
                    segments.Add(segment);
                    if (segment.WordLike) words++;
                }
                count += segments.Count;
                groups[i] = segments.ToArray();
                offsets[line.Index] ??= StringInfo.ParseCombiningCharacters(line.Text.Source.Text);
            }
            if (count == 0) continue;
            double baseFont = Math.Clamp(width / Math.Max(7, Math.Max(1, words) * 2.15)
                * (source.Kind == "type-impact" ? 1.55 : source.Kind == "quiet-tableau" ? .82 : 1) * scale, 24, 112);
            var placements = PlanTypography(atlas, groups, source.Kind, source.ParagraphKind, width, height, baseFont, family, weight, token);
            var texts = new TextRun[placements.Length];
            var tracks = new List<FoliaSonnetCameraSamples.Glyph[]>(placements.Length);
            for (int i = 0; i < texts.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var place = placements[i];
                double font = baseFont * place.FontScale;
                var segment = place.Segment;
                if (place.Role == "support")
                {
                    uint hash = FoliaShotParagraphs.Hash(FormattableString.Invariant($"{segment.Text}:{segment.StartOffset}:{segment.EndOffset}:{i}:normal-offset"));
                    double distance = (hash / 4294967295d * 2 - 1) * font * .3;
                    double angle = place.Rotation + (place.VerticalDirection ? 0 : Math.PI / 2);
                    place = place with { X = place.X + Math.Cos(angle) * distance, Y = place.Y + Math.Sin(angle) * distance };
                }
                texts[i] = BuildTextRun(atlas, offsets[segment.Line], place, font, width, i, source, token, out var track);
                if (place.Role != "decoration" && track.Length > 0) tracks.Add(track);
            }

            double phase = FoliaShotParagraphs.Hash(source.Id) % 1024 / 1024d * Math.PI * 2;
            var samples = FoliaSonnetCameraSamples.Build(source.Kind, source.Start, source.End, phase, tracks.ToArray(), token);
            var frames = new CameraFrame[samples.Length];
            for (int i = 0; i < frames.Length; i++)
            {
                var sample = samples[i];
                frames[i] = new(Point(sample.FocusX, sample.FocusY), Point(sample.X, sample.Y),
                    FoliaPlanNumber.ToSingle(sample.Scale), FoliaPlanNumber.ToSingle(sample.Rotation));
            }
            var camera = source.Camera;
            shots.Add(new(source.Kind, source.Start, source.End, new(FoliaPlanNumber.ToSingle(camera.X), FoliaPlanNumber.ToSingle(camera.Y),
                FoliaPlanNumber.ToSingle(camera.Scale), FoliaPlanNumber.ToSingle(camera.Rotation)), source.Ordinal, texts, frames,
                FoliaSonnetGraphics.Build(source.Kind, width, height, source.GeometrySeed, token), source.Cues,
                source.Paragraph, source.ParagraphStart, source.TransitionSeed, source.Enter, source.Exit));
        }
        return shots.ToArray();
    }

    private static TextRun BuildTextRun(FoliaTextAtlas atlas, int[] offsets, TextPlacement place, double font, double width, int textIndex,
        ShotPlan shot, CancellationToken token, out FoliaSonnetCameraSamples.Glyph[] track)
    {
        var segment = place.Segment;
        var line = atlas.Lines[segment.Line];
        int count = segment.EndGlyph - segment.FirstGlyph;
        bool sourceGlyphs = count > 0;
        if (!sourceGlyphs)
        {
            offsets = StringInfo.ParseCombiningCharacters(segment.Text);
            count = offsets.Length;
        }
        // The reference camera consumes synthetic fallback glyphs before the rendering reader drops
        // entries lacking the original line/index cross-reference.
        var glyphs = sourceGlyphs ? new NativeGlyph[count] : [];
        track = new FoliaSonnetCameraSamples.Glyph[count];
        var advances = new double[count];
        string text = sourceGlyphs ? line.Source.Text : segment.Text;
        double totalAdvance = 0;
        for (int i = 0; i < count; i++)
        {
            if ((i & 63) == 0) token.ThrowIfCancellationRequested();
            int gi = sourceGlyphs ? segment.FirstGlyph + i : i;
            int start = offsets[gi], end = gi + 1 < offsets.Length ? offsets[gi + 1] : text.Length;
            double advance = place.Vertical ? font * .9
                : Math.Max(font * .2, FoliaLyricLayoutMetrics.Advance(atlas.CharacterGlyphs, text.AsSpan(start, end - start)) * font);
            advances[i] = advance;
            totalAdvance += advance;
        }
        double cursor = -totalAdvance / 2;
        double cosine = Math.Cos(place.Rotation), sine = Math.Sin(place.Rotation);
        double duration = Math.Max(.001, shot.End - shot.Start);
        double motion = Math.Min(Math.Clamp(duration * .42, .65, 1.8), duration * .72);
        Vector3? keywordColor = null;
        for (int i = 0; i < count; i++)
        {
            if ((i & 63) == 0) token.ThrowIfCancellationRequested();
            double advance = advances[i];
            double x = place.Vertical ? 0 : cursor + advance / 2;
            double y = place.Vertical ? cursor + advance / 2 : 0;
            cursor += advance;
            double baseX = place.X + x * cosine - y * sine;
            double baseY = place.Y + x * sine + y * cosine;
            double start = sourceGlyphs ? line.Glyphs[segment.FirstGlyph + i].Start
                : segment.Start + (segment.End - segment.Start) * i / Math.Max(1, count);
            track[i] = new(baseX, baseY, start);
            if (!sourceGlyphs) continue;
            var glyph = line.Glyphs[segment.FirstGlyph + i];
            if (keywordColor == null && glyph.ActiveColor is { } color)
                keywordColor = new(MathF.Round(color.X * 255) / 255f, MathF.Round(color.Y * 255) / 255f, MathF.Round(color.Z * 255) / 255f);
            double stagger = i % 2 == 0 ? -1 : 1;
            glyphs[i] = new(glyph.Glyph, Point(baseX, baseY),
                Point(place.EnterX + (place.Vertical ? stagger * font * .28 : 0),
                    place.EnterY + (place.Vertical ? 0 : stagger * font * .24)),
                FoliaPlanNumber.ToSingle(stagger * (place.Role is "hero" or "semi-hero" ? .055 : .035)),
                start, Math.Max(start, start + motion), glyph.ActiveColor);
        }
        return new(FoliaPlanNumber.ToSingle(font), FoliaPlanNumber.ToSingle(place.Rotation), place.Role,
            glyphs, BuildTextDecor(place, font, width, textIndex, shot.ParagraphKind == "chorus", token), keywordColor);
    }

    private static FoliaSonnetTextDecor BuildTextDecor(TextPlacement place, double font, double width, int index, bool chorus, CancellationToken token)
    {
        var segment = place.Segment;
        uint hash = FoliaShotParagraphs.Hash(FormattableString.Invariant($"{segment.Text}:{segment.StartOffset}:{segment.EndOffset}:frame-decor"));
        bool framed = (hash & 1023) / 1024d < .4;
        int variant = framed && place.Role != "decoration" ? (int)((hash >> 10) % 4) : -1;
        var shape = EmptyGeometry;
        if (!framed && place.Role != "decoration" && segment.WordLike)
        {
            int seed = index * 13;
            foreach (char letter in segment.Text) seed += letter;
            chorus |= seed % 100 < 35;
            if (seed % 100 < (chorus ? 26 : 15))
                shape = FoliaSonnetGraphics.BuildTextShape(seed, chorus, font, width, token);
        }
        double quarter = Math.Floor(place.Rotation / (Math.PI / 2) + .5);
        bool rotated = Math.Abs(place.Rotation - quarter * (Math.PI / 2)) < 1e-6 && Math.Abs(quarter % 2) == 1;
        return new(shape, variant, Point(place.X, place.Y), Point(place.EnterX, place.EnterY),
            rotated ? Point(place.MeasuredHeight, place.MeasuredWidth) : Point(place.MeasuredWidth, place.MeasuredHeight));
    }

    private static Vector2 Point(double x, double y) => new(FoliaPlanNumber.ToSingle(x), FoliaPlanNumber.ToSingle(y));
}
