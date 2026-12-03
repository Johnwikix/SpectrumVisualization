using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private readonly record struct Unit(string Text, double Start, double End, int Line, int Index);
    private sealed record Segment(string Text, int StartOffset, int EndOffset, bool IsWordLike,
        double Start, double End, Unit[] Graphemes);
    private readonly record struct WordSpan(int First, int End, bool IsWordLike);

    private static Segment[][] SegmentLines(FoliaPreparedLine[] lines, CancellationToken token)
    {
        var result = new Segment[lines.Length][];
        // The adapter chose the first matching fullText to measure grapheme spans, even for a repeated lyric.
        var rangeCache = new Dictionary<string, int[]>(StringComparer.Ordinal);
        for (int li = 0; li < lines.Length; li++)
        {
            token.ThrowIfCancellationRequested();
            var line = lines[li];
            string text = line.Source.Text;
            if (text.Length == 0 || line.Glyphs.Length == 0)
            {
                result[li] = [];
                rangeCache.TryAdd(text, [0]);
                continue;
            }
            int[] offsets = StringInfo.ParseCombiningCharacters(text);
            int[] bounds = FoliaWordSegmentation.Boundaries(text);
            var timeline = new List<Unit>(offsets.Length);
            var words = new List<WordSpan>(bounds.Length);
            for (int i = 1; i < bounds.Length; i++)
            {
                int first = bounds[i - 1], end = bounds[i];
                if (end <= first) continue;
                int a = Array.BinarySearch(offsets, first);
                int b = Array.BinarySearch(offsets, end);
                if (a < 0) a = Math.Max(0, ~a - 1);
                if (b < 0) b = ~b;
                a = Math.Min(a, line.Glyphs.Length - 1);
                b = Math.Min(b, line.Glyphs.Length);
                var span = text.AsSpan(first, end - first);
                words.Add(new(first, end, !span.IsWhiteSpace() && !char.IsPunctuation(span[0])));
                for (int gi = a; gi < b; gi++)
                {
                    var glyph = line.Glyphs[gi];
                    int next = gi + 1 < offsets.Length ? offsets[gi + 1] : text.Length;
                    timeline.Add(new(ValidText(text.AsSpan(offsets[gi], next - offsets[gi])), glyph.Start, glyph.End, li, gi));
                }
            }
            string fullText = ValidText(text);
            if (!rangeCache.TryGetValue(fullText, out var ranges))
            {
                ranges = new int[timeline.Count + 1];
                for (int i = 0; i < timeline.Count; i++) ranges[i + 1] = ranges[i] + timeline[i].Text.Length;
                rangeCache.Add(fullText, ranges);
            }
            var sticky = new List<Segment>(words.Count);
            int cursor = 0;
            for (int wi = 0; wi < words.Count; wi++)
            {
                var word = words[wi];
                int start = word.First, end = wi + 1 < words.Count ? words[wi + 1].First : fullText.Length;
                while (cursor + 1 < ranges.Length && ranges[cursor + 1] <= start) cursor++;
                int limit = cursor;
                while (limit < timeline.Count && limit + 1 < ranges.Length && ranges[limit] < end) limit++;
                Unit[] units = cursor < limit ? timeline.GetRange(cursor, limit - cursor).ToArray() : [];
                string slice = fullText[start..end];
                double enter = units.Length > 0 ? units[0].Start : line.Source.Start;
                double leave = units.Length > 0 ? units[^1].End : line.Source.End;
                if (sticky.Count > 0 && !word.IsWordLike && !FoliaLyricLayoutWords.Trim(slice).IsEmpty)
                {
                    Segment previous = sticky[^1];
                    double finish = previous.End;
                    for (int i = 0; i < units.Length; i++)
                    {
                        if (units[i].End <= units[i].Start) units[i] = units[i] with { Start = previous.End, End = previous.End };
                        finish = Math.Max(finish, units[i].End);
                    }
                    sticky[^1] = previous with { Text = previous.Text + slice, EndOffset = end,
                        End = finish, Graphemes = [.. previous.Graphemes, .. units] };
                }
                else sticky.Add(new(slice, start, end, word.IsWordLike, enter, leave, units));
            }
            result[li] = sticky.ToArray();
        }
        return result;
    }

    private static string ValidText(ReadOnlySpan<char> value)
    {
        if (value.IsEmpty) return string.Empty;
        // The former UTF-8 input writer substituted the replacement character for an unmatched UTF-16 surrogate.
        for (int i = 0; i < value.Length; i++)
        {
            char ch = value[i];
            if (!char.IsSurrogate(ch)) continue;
            if (i + 1 < value.Length && char.IsSurrogatePair(ch, value[i + 1])) { i++; continue; }
            var text = new StringBuilder(value.Length).Append(value[..i]);
            foreach (var rune in value[i..].EnumerateRunes()) text.Append(rune);
            return text.ToString();
        }
        return value.ToString();
    }
}
