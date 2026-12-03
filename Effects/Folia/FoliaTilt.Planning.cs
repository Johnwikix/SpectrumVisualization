using System;
using System.Collections.Generic;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTilt
{
    private readonly record struct TextSegment(string Text, int Offset, bool Tilt, bool Short = false);

    private static TextSegment[] PlanSegments(FoliaLine line, IReadOnlyDictionary<string, FoliaGlyph> glyphs,
        double width, double fontScale, CancellationToken token, out double multiplier)
    {
        string text = line.Text;
        double seed = line.Start;
        double size = Math.Max(width * .06875, 5.625 * 16 * fontScale);
        double available = Math.Max(320, width) * .85;
        var trimmed = FoliaLyricLayoutWords.Trim(text);
        int count = IsEllipsis(trimmed) ? 1 : GetLineCount(trimmed.Length, seed);
        var rows = FoliaTiltSentences.Split(text, count, seed, token);
        var segments = GetTextSegments(rows, SelectTilt(rows.Count, seed));
        MeasureWidest(segments, glyphs, size, token, out double tiltWidth, out double normalWidth);
        double tiltOverflow = tiltWidth / available, normalOverflow = normalWidth / available;
        multiplier = 1;
        if (Math.Max(tiltOverflow, normalOverflow) > 1)
        {
            int extra = segments.Length;
            if (Math.Max(tiltOverflow, normalOverflow) >= 1.6)
            {
                double estimate = Measure(text, glyphs, size, token);
                extra = (int)Math.Min(4, Math.Max(segments.Length + 1, Math.Ceiling(estimate / (available * 1.4500000000000002))));
            }
            if (extra > segments.Length)
            {
                rows = FoliaTiltSentences.Split(text, extra, seed, token);
                int tilt = Random(seed, 300) < .35 ? (int)Math.Floor(Random(seed, 301) * rows.Count) : -1;
                segments = GetTextSegments(rows, tilt);
                if (tilt >= 0)
                {
                    double measured = Measure(segments[tilt].Text, glyphs, size, token);
                    if (measured > available)
                        multiplier = Math.Max(.5, available / measured);
                }
                else
                {
                    MeasureWidest(segments, glyphs, size, token, out _, out normalWidth);
                    if (normalWidth > available)
                        multiplier = Math.Max(.55, available / normalWidth);
                }
            }
            else
            {
                multiplier = tiltOverflow >= normalOverflow ? Math.Max(.5, available / tiltWidth) : Math.Max(.55, available / normalWidth);
            }
        }
        if (segments.Length >= 2 && !segments[^1].Tilt && segments[^1].Text.Length <= 2
            && segments[^1].Text.Length * 2 <= segments[^2].Text.Length)
            segments[^1] = segments[^1] with { Short = true };
        return segments;
    }

    private static bool IsEllipsis(ReadOnlySpan<char> text)
    {
        foreach (char character in text)
            if (character is not ('.' or '…' or '·' or '。') && !FoliaLyricLayoutWords.IsWhitespace(character))
                return false;
        return !text.IsEmpty;
    }

    private static int GetLineCount(int length, double seed)
    {
        double score = Math.Log(length + 4d) / Math.Log(24) * (Random(seed, 1) * .6 + .7) * .75;
        return score < .45 ? 1 : score < 1.05 ? 2 : score < 1.7 ? 3 : 4;
    }

    private static double Random(double seed, int offset)
    {
        double value = Math.Sin(seed * 1000 + offset) * 10000;
        return value - Math.Floor(value);
    }

    private static int SelectTilt(int count, double seed)
    {
        Span<int> candidates = stackalloc int[4];
        int length = 0;
        for (int i = 0; i < count; i++)
            if (Random(seed, 100 + i) < .35)
                candidates[length++] = i;
        return length == 0 ? -1 : candidates[(int)Math.Floor(Random(seed, 200) * length)];
    }

    private static TextSegment[] GetTextSegments(List<string> rows, int tilt)
    {
        var segments = new TextSegment[rows.Count];
        int offset = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            string row = rows[i];
            int leading = 0;
            while (leading < row.Length && FoliaLyricLayoutWords.IsWhitespace(row[leading]))
                leading++;
            segments[i] = new(FoliaLyricLayoutWords.Trim(row.AsSpan(leading)).ToString(), offset + leading, i == tilt);
            offset += row.Length;
        }
        return segments;
    }

    private static void MeasureWidest(TextSegment[] segments, IReadOnlyDictionary<string, FoliaGlyph> glyphs,
        double size, CancellationToken token, out double tilt, out double normal)
    {
        tilt = normal = 0;
        foreach (var segment in segments)
        {
            double measured = Measure(segment.Text, glyphs, size, token);
            if (segment.Tilt)
                tilt = measured;
            else
                normal = Math.Max(normal, measured);
        }
    }

    private static double Measure(ReadOnlySpan<char> text, IReadOnlyDictionary<string, FoliaGlyph> glyphs,
        double size, CancellationToken token)
    {
        double advance = 0;
        for (int offset = 0; offset < text.Length;)
        {
            if (text[offset] == '\n')
                break;
            if ((offset & 255) == 0)
                token.ThrowIfCancellationRequested();
            int length = FoliaLyricLayoutMetrics.SegmentLength(text[offset..]);
            double next = advance + FoliaLyricLayoutMetrics.Advance(glyphs, text.Slice(offset, length)) * size;
            if (offset > 0 && next > 99999)
                break;
            advance = next;
            offset += length;
        }
        return advance;
    }
}
