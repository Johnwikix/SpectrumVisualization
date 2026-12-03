using System;
using System.Collections.Generic;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private static double[] WordScales(Segment[] segments, long seed)
    {
        int longest = 0;
        foreach (var s in segments)
            if (s.IsWordLike) longest = Math.Max(longest, s.Graphemes.Length);
        var candidates = new List<int>();
        for (int i = 0; i < segments.Length; i++)
            if (segments[i].IsWordLike && segments[i].Graphemes.Length > 0 && segments[i].Graphemes.Length >= longest - 1)
                candidates.Add(i);
        int hero = candidates.Count == 0 ? -1 : candidates[(int)(ArtHash(seed, 0, 101) * candidates.Count) % candidates.Count];
        var scales = new double[segments.Length];
        for (int i = 0; i < scales.Length; i++)
            scales[i] = i == hero ? 1.34 + ArtHash(seed, i, 103) * .26 : .7 + ArtHash(seed, i, 107) * .16;
        return scales;
    }

    private static List<TextRow> MeasureRows(FoliaTextAtlas atlas, Segment[] segments, double[] scales,
        double font, double maxWidth, long seed, CancellationToken token)
    {
        var rows = new List<TextRow>();
        var words = new List<MeasuredWord>();
        int? previousEnd = null;
        double width = 0, tallest = 0;
        for (int i = 0; i < segments.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var s = segments[i];
            double gap = previousEnd.HasValue ? font * (s.StartOffset > previousEnd ? .26 : .035) : 0;
            var word = MeasureWord(atlas, s, font * scales[i], scales[i], gap);
            if (word.Glyphs.Length == 0) continue;
            previousEnd = s.EndOffset;
            double advance = word.Width + word.Gap;
            if (words.Count != 0 && width + advance > maxWidth * (.72 + ArtHash(seed, rows.Count, 109) * .28))
                Flush();
            width += words.Count == 0 ? word.Width : advance;
            tallest = Math.Max(tallest, word.Scale);
            words.Add(word);
        }
        if (words.Count != 0) Flush();
        return rows;

        void Flush()
        {
            rows.Add(new(words, width, font * tallest * (1.02 + ArtHash(seed, rows.Count, 113) * .1)));
            words = [];
            width = tallest = 0;
        }
    }

    private static MeasuredWord MeasureWord(FoliaTextAtlas atlas, Segment segment, double size, double scale, double gap)
    {
        int n = 0;
        double total = 0;
        var glyphs = new MeasuredGlyph[segment.Graphemes.Length];
        foreach (var g in segment.Graphemes)
        {
            if (g.Text.Length == 0) continue;
            double width = FoliaLyricLayoutWords.Trim(g.Text).IsEmpty ? size * .3 : Width(g.Text);
            total += width;
            glyphs[n++] = new(g, 0, width);
        }
        if (n != glyphs.Length) Array.Resize(ref glyphs, n);
        double correction = total > 0 ? Width(FoliaLyricLayoutWords.TrimEnd(segment.Text)) / total : 1;
        double offset = 0;
        for (int i = 0; i < n; i++)
        {
            double width = glyphs[i].Width * correction;
            glyphs[i] = glyphs[i] with { Offset = offset, Width = width };
            offset += width;
        }
        return new(glyphs, scale, offset, gap);

        double Width(ReadOnlySpan<char> text)
        {
            double sum = 0;
            for (int i = 0; i < text.Length;)
            {
                var tail = text[i..];
                int length = FoliaLyricLayoutMetrics.SegmentLength(tail);
                var element = tail[..length];
                if (element.SequenceEqual("\n")) break;
                double next = FoliaLyricLayoutMetrics.Advance(atlas.CharacterGlyphs, element) * size;
                if (i != 0 && sum + next > 99999) break;
                sum += next;
                i += length;
            }
            return Math.Max(size * .08, sum);
        }
    }
}
