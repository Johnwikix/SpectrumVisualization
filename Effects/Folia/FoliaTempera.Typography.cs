using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private static readonly string[] EnterStyles = ["slide", "from-left", "from-right", "from-above", "from-below", "swing", "stamp"];
    private readonly record struct MeasuredGlyph(Unit Unit, double Offset, double Width);
    private sealed record MeasuredWord(MeasuredGlyph[] Glyphs, double Scale, double Width, double Gap);
    private sealed record TextRow(List<MeasuredWord> Words, double Width, double Height);
    private readonly record struct Placement(Unit Unit, double X, double Y, double Font, double Rotation,
        Vector2 Enter, float EnterRotation, float EnterScale, string Style);

    private static Glyph[] LayoutGlyphs(FoliaTextAtlas atlas, Segment[] segments, Profile profile,
        double width, double height, double scale, long seed, CancellationToken token)
    {
        if (segments.Length == 0) return [];
        int count = 0;
        foreach (var segment in segments) count += segment.Graphemes.Length;
        double baseSize = Math.Clamp(width / Math.Max(5, Math.Max(3, count) * 1.05) * 1.5, 34, 150) * scale;
        double font = Math.Max(14, baseSize * profile.FontScale);
        double regionWidth = profile.W * width, regionHeight = profile.H * height;
        double cx = profile.Cx * width, cy = profile.Cy * height;
        double[] wordScales = WordScales(segments, seed);
        List<TextRow> rows = [];
        double blockHeight = 0;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            rows = MeasureRows(atlas, segments, wordScales, font, regionWidth, seed, token);
            blockHeight = 0;
            double widest = 1;
            foreach (var row in rows)
            {
                blockHeight += row.Height;
                widest = Math.Max(widest, row.Width);
            }
            double fit = Math.Min(blockHeight > regionHeight ? regionHeight / blockHeight : 1,
                widest > regionWidth ? regionWidth / widest : 1);
            if (fit >= .999) break;
            font *= fit;
        }
        double enterX = profile.EnterX * font, enterY = profile.EnterY * font;
        double angle = Math.Atan2(enterY, enterX), magnitude = Math.Sqrt(enterX * enterX + enterY * enterY);
        double cursorY = cy - blockHeight / 2;
        var placements = new List<Placement>(count);
        for (int ri = 0; ri < rows.Count; ri++)
        {
            token.ThrowIfCancellationRequested();
            var row = rows[ri];
            double centerY = cursorY + row.Height / 2;
            cursorY += row.Height;
            double drift = (ArtHash(seed, ri, 127) - .5) * regionWidth * .06;
            double rowRotation = (ArtHash(seed, ri, 131) - .5) * .06;
            double left = profile.Align switch
            {
                "center" => cx - row.Width / 2 + drift,
                "left" => cx - regionWidth / 2 + Math.Abs(drift) * .6,
                _ => cx + regionWidth / 2 - row.Width - Math.Abs(drift) * .6
            };
            double centerX = left + row.Width / 2, cursorX = left;
            for (int wi = 0; wi < row.Words.Count; wi++)
            {
                var word = row.Words[wi];
                int salt = ri * 37 + wi;
                string style = EnterStyles[(int)(ArtHash(seed, salt, 193) * EnterStyles.Length) % EnterStyles.Length];
                double wordRotation = (ArtHash(seed, salt, 137) - .5) * .07;
                double wordY = centerY + (ArtHash(seed, salt, 139) - .5) * font * .09;
                double wordLeft = cursorX + (wi == 0 ? 0 : word.Gap);
                cursorX = wordLeft + word.Width;
                double wordX = wordLeft + word.Width / 2;
                for (int gi = 0; gi < word.Glyphs.Length; gi++)
                {
                    var g = word.Glyphs[gi];
                    if (FoliaLyricLayoutWords.Trim(g.Unit.Text).IsEmpty) continue;
                    var point = RotateText(wordLeft + g.Offset + g.Width / 2, wordY, wordX, wordY, wordRotation);
                    point = RotateText(point.X, point.Y, centerX, centerY, rowRotation);
                    point = RotateText(point.X, point.Y, cx, cy, profile.Rotation);
                    int index = salt * 53 + gi;
                    double theta = angle + (ArtHash(seed, index, 149) - .5) * 1.7;
                    double length = magnitude * (.55 + ArtHash(seed, index, 151) * 1.05);
                    placements.Add(new(g.Unit, point.X, point.Y, font * word.Scale,
                        profile.Rotation + rowRotation + wordRotation, new(S(Math.Cos(theta) * length), S(Math.Sin(theta) * length)),
                        S((ArtHash(seed, index, 157) - .5) * .7), S(.6 + ArtHash(seed, index, 163) * .3), style));
                }
            }
        }
        return TimeGlyphs(atlas, placements);
    }

    private static (double X, double Y) RotateText(double x, double y, double cx, double cy, double angle)
    {
        if (angle == 0) return (x, y);
        double dx = x - cx, dy = y - cy, c = Math.Cos(angle), s = Math.Sin(angle);
        return (cx + dx * c - dy * s, cy + dx * s + dy * c);
    }

    private static Glyph[] TimeGlyphs(FoliaTextAtlas atlas, List<Placement> placements)
    {
        if (placements.Count == 0) return [];
        // Each lyric shot contains one source-line slice. Hidden atlas glyphs still affect the block centroid and timing.
        double x = 0, y = 0, start = double.PositiveInfinity, end = 0;
        foreach (var p in placements)
        {
            x += p.X;
            y += p.Y;
            start = Math.Min(start, p.Unit.Start);
            end = Math.Max(end, p.Unit.End);
        }
        x /= placements.Count;
        y /= placements.Count;
        double span = Math.Max(.5, end - start);
        var result = new List<Glyph>(placements.Count);
        foreach (var p in placements)
        {
            var u = p.Unit;
            if (!atlas.CharacterGlyphs.TryGetValue(u.Text, out var shape)) continue;
            double settle = u.Start + .34 + Math.Max(0, end - u.Start - .34) * .5;
            Vector3? color = null;
            if ((uint)u.Line < (uint)atlas.Lines.Length && (uint)u.Index < (uint)atlas.Lines[u.Line].Glyphs.Length &&
                atlas.Lines[u.Line].Glyphs[u.Index].ActiveColor is { } source)
                color = new(MathF.Round(source.X * 255) / 255, MathF.Round(source.Y * 255) / 255, MathF.Round(source.Z * 255) / 255);
            result.Add(new(shape, new(S(p.X), S(p.Y)), S(p.Font), S(p.Rotation), S(u.Start), S(u.End), S(settle),
                S(Math.Max(u.End, settle) + span), p.Enter, p.EnterRotation, p.EnterScale, p.Style,
                new(S(p.X - x), S(p.Y - y)), color));
        }
        return result.ToArray();
    }
}
