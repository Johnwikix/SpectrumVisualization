using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class WenflashLyricStage
{
    private static Line[] CompileLines(FoliaLine[] source, CancellationToken token)
    {
        var starts = new double[source.Length];
        for (int i = 0; i < starts.Length; i++)
        {
            double start = source[i].Start;
            starts[i] = i == 0 ? start : Math.Max(start, starts[i - 1] + .001);
        }
        var lines = new List<Line>(source.Length);
        for (int i = 0; i < source.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var line = source[i];
            if (CreditLine().IsMatch(line.Text)) continue;
            double start = starts[i];
            double end = i + 1 < starts.Length ? Math.Max(start + .2, starts[i + 1])
                : line.WordSynced ? Math.Max(start + .2, line.End) : start + 4.2;
            string text = line.Text;
            var timeline = Graphemes(text, start, end);
            if (line.WordSynced && line.Words.Length != 0)
                ApplyWords(timeline, line.Words, start);
            else
                ApplyCjkLineTiming(text, timeline, start, end);

            var segments = SegmentWords(text, timeline);
            // Whole-line cuts use the sung end independently from the next start.
            double finish = i + 1 < starts.Length ? Math.Min(end, starts[i + 1]) : end;
            lines.Add(new(start, finish, timeline, segments, line.IsChorus, i));
        }
        return lines.ToArray();
    }

    [GeneratedRegex(@"^\s*(作词|作曲|编曲|词|曲|制作人|出品|监制|录音|混音|母带|吉他|贝斯|鼓|和声|弦乐|统筹|企划|发行|OP|SP|Lyrics?|Music|Arrang\w*|Producer|Mixed|Mastered)\s*[:：]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreditLine();

    private static Timing[] Graphemes(string text, double start, double end)
    {
        int[] offsets = StringInfo.ParseCombiningCharacters(text);
        var timings = new Timing[offsets.Length];
        double step = (end - start) / Math.Max(1, offsets.Length);
        for (int i = 0; i < offsets.Length; i++)
        {
            int next = i + 1 < offsets.Length ? offsets[i + 1] : text.Length;
            timings[i] = new(text[offsets[i]..next], offsets[i], start + i * step, start + (i + 1) * step);
        }
        return timings;
    }

    private static void ApplyWords(Timing[] timeline, FoliaWord[] words, double start)
    {
        int cursor = 0;
        double last = start;
        foreach (var word in words)
        {
            var units = Graphemes(word.Text, word.Start, Math.Max(word.Start, word.End));
            if (units.Length == 0 || cursor >= timeline.Length) continue;
            int first = FindSequence(timeline, units, cursor);
            for (int i = cursor; i < first; i++)
                timeline[i] = timeline[i] with { Start = word.Start, End = word.Start };
            cursor = Math.Min(first + units.Length, timeline.Length);
            for (int i = first; i < cursor; i++)
            {
                ref readonly var unit = ref units[i - first];
                timeline[i] = timeline[i] with { Start = unit.Start, End = unit.End };
                last = Math.Max(last, unit.End);
            }
        }
        for (int i = cursor; i < timeline.Length; i++)
            timeline[i] = timeline[i] with { Start = last, End = last };
    }

    private static int FindSequence(Timing[] line, Timing[] parts, int first)
    {
        for (int i = first; i <= line.Length - parts.Length; i++)
        {
            int j = 0;
            while (j < parts.Length && line[i + j].Text == parts[j].Text)
                j++;
            if (j == parts.Length) return i;
        }
        return first;
    }

    private static void ApplyCjkLineTiming(string text, Timing[] timeline, double start, double end)
    {
        bool cjk = false;
        foreach (char ch in text)
            if (ch is >= '\u3040' and <= '\u30ff' or >= '\u3400' and <= '\u4dbf'
                or >= '\u4e00' and <= '\u9fff' or >= '\uac00' and <= '\ud7af')
            {
                cjk = true;
                break;
            }
        if (!cjk) return;
        int count = 0;
        foreach (ref readonly var timing in timeline.AsSpan())
            if (!string.IsNullOrWhiteSpace(timing.Text)) count++;
        if (count < 2) return;
        double step = Math.Max(.09, (end - start) / count);
        double boundary = start;
        for (int i = 0, unit = 0; i < timeline.Length; i++)
        {
            double next = boundary;
            if (!string.IsNullOrWhiteSpace(timeline[i].Text))
                next = Math.Floor((start + ++unit * step) * 1000 + .5) / 1000;
            timeline[i] = timeline[i] with { Start = boundary, End = next };
            boundary = next;
        }
    }

    private static Segment[] SegmentWords(string text, Timing[] timeline)
    {
        var boundaries = FoliaWordSegmentation.Boundaries(text);
        var segments = new List<Segment>(boundaries.Length);
        int first = 0;
        for (int b = 0; b + 1 < boundaries.Length; b++)
        {
            int limit = first;
            while (limit < timeline.Length && timeline[limit].Offset < boundaries[b + 1]) limit++;
            if (limit <= first) continue;
            string part = text[boundaries[b]..boundaries[b + 1]];
            bool isWord = false;
            foreach (var rune in part.EnumerateRunes())
                if (System.Text.Rune.IsLetterOrDigit(rune)) { isWord = true; break; }
            if (segments.Count > 0 && !isWord && !string.IsNullOrWhiteSpace(part))
            {
                var previous = segments[^1];
                double tail = timeline[previous.End - 1].End;
                for (int i = first; i < limit; i++)
                    if (timeline[i].End <= timeline[i].Start)
                        timeline[i] = timeline[i] with { Start = tail, End = tail };
                segments[^1] = previous with { Text = string.Concat(previous.Text, part), End = limit };
            }
            else
                segments.Add(new(first, limit, part, isWord));
            first = limit;
        }
        return segments.ToArray();
    }

    // Whole-line programs are split at lyric boundaries, then at the largest internal gap
    // if a paragraph would exceed six lines or eighteen seconds.
    private static int ParagraphEnd(Line[] lines, int first)
    {
        int limit = first + 1;
        while (limit < lines.Length && lines[limit].Start - lines[limit - 1].End < 1.7)
            limit++;
        if (limit - first <= 6 && (limit - first == 1 || lines[limit - 1].End - lines[first].Start <= 18))
            return limit;
        int selected = Math.Min(first + 4, limit - 1);
        double largest = double.NegativeInfinity;
        for (int i = first + 2; i < limit - 1; i++)
        {
            double gap = lines[i].Start - lines[i - 1].End;
            if (gap <= largest) continue;
            largest = gap;
            selected = i;
        }
        return selected;
    }

    private const double MinimumInvertInterval = 1.25;

    private static double[] BuildInvertTrack(Shot[] shots)
    {
        if (shots.Length == 0) return [];

        var cues = new List<double>();
        double previousCue = double.NegativeInfinity;
        // Give line-timed excerpts an early first cut, then space out the fallback cuts.
        int nextLine = 1;
        for (int i = 0; i < shots.Length; i++)
        {
            var shot = shots[i];
            double nextStart = i + 1 < shots.Length ? shots[i + 1].Start : double.PositiveInfinity;
            // A sung keyword takes priority. Line-timed lyrics use the same sparse line cadence.
            bool hasKeyword = shot.KeywordStart < nextStart;
            if (!hasKeyword && i < nextLine) continue;
            double cue = hasKeyword ? shot.KeywordStart : shot.Start;
            if (cue - previousCue < MinimumInvertInterval) continue;

            cues.Add(cue);
            previousCue = cue;
            nextLine = i + InvertLineInterval(shot.Seed);
        }
        return cues.ToArray();
    }

    private static int InvertLineInterval(uint seed) => 3 + (int)(Roll(seed, 0, 811) * 4);

    internal bool IsInverted(double time)
    {
        // Sample the held polarity directly so scrubbing or skipping frames does not replay cues.
        int first = 0, end = _invertTrack.Length;
        while (first < end)
        {
            int middle = (first + end) / 2;
            if (_invertTrack[middle] <= time) first = middle + 1;
            else end = middle;
        }
        return (first & 1) != 0;
    }

    private static RollKey[] BuildRollTrack(Shot[] shots)
    {
        const double minimumTurn = .36;
        var keys = new List<RollKey>(shots.Length + 2) { new(0, 0, 0) };
        double last = 0;
        foreach (var shot in shots)
        {
            double start = shot.Letters[0].Start;
            double finish = start;
            foreach (ref readonly var letter in shot.Letters.AsSpan()) finish = Math.Max(finish, letter.End);
            double lead = keys.Count > 1 ? CameraOverlap : 0;
            double turnStart = Math.Max(0, start - lead);
            double turnEnd = Math.Max(turnStart + minimumTurn, start + (finish - start) * .9);
            keys.Add(new(turnStart, turnEnd, -shot.Tilt * Motion * .47f));
            last = Math.Max(last, finish);
        }
        if (last > 0) keys.Add(new(last, last + .5, 0));
        // Stable ordering matters for zero-duration authored syllables at the same clock tick.
        var sorted = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OrderBy(keys, static key => key.End));
        keys.Clear();
        foreach (var key in sorted)
        {
            if (keys.Count > 0 && keys[^1].End == key.End) keys.RemoveAt(keys.Count - 1);
            float previous = keys.Count > 0 ? keys[^1].Angle : 0;
            float delta = key.Angle - previous;
            keys.Add(key with { Angle = previous + MathF.Atan2(MathF.Sin(2 * delta), MathF.Cos(2 * delta)) * .5f });
        }
        double earliest = double.PositiveInfinity;
        for (int i = keys.Count - 1; i >= 0; i--)
        {
            var key = keys[i];
            earliest = Math.Min(earliest, key.Start);
            keys[i] = key with { EarliestStart = earliest };
        }
        return keys.ToArray();
    }

    private float SampleRoll(double time)
    {
        int low = 0, high = _rollTrack.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (_rollTrack[middle].End <= time) low = middle;
            else high = middle - 1;
        }
        float angle = _rollTrack[low].Angle;
        for (int i = low + 1; i < _rollTrack.Length; i++)
        {
            ref readonly var key = ref _rollTrack[i];
            if (key.EarliestStart >= time) break;
            if (time <= key.Start) continue;
            angle += (key.Angle - _rollTrack[i - 1].Angle) * Smooth(Clamp((time - key.Start) / (key.End - key.Start)));
        }
        return angle;
    }
}
