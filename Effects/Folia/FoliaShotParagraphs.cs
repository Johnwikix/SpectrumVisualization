using System;
using System.Collections.Generic;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Shared paragraph boundaries and deterministic choices for the Sonnet and Tempera shot planners.</summary>
internal static class FoliaShotParagraphs
{
    internal readonly record struct Range(int First, int End, string Kind, double StartTime, double EndTime);

    internal static uint Hash(string value)
    {
        uint hash = 2166136261;
        foreach (char c in value) hash = unchecked((hash ^ c) * 16777619);
        return hash;
    }

    internal static string Choose(string[] choices, string seed, string? previous)
    {
        int start = (int)(Hash(seed) % choices.Length);
        for (int i = 0; i < choices.Length; i++)
        {
            string candidate = choices[(start + i) % choices.Length];
            if (candidate != previous) return candidate;
        }
        return choices[start];
    }

    internal static double RenderEnd(FoliaPreparedLine[] lines, int index) =>
        Math.Max(lines[index].Source.Start, Math.Min(FoliaNativeStageText.RenderEnd(lines[index].Source),
            index + 1 < lines.Length ? lines[index + 1].Source.Start : double.PositiveInfinity));

    internal static Range[] Group(FoliaPreparedLine[] lines, int[] wordCounts, CancellationToken token, bool recursiveSplit = false)
    {
        token.ThrowIfCancellationRequested();
        if (lines.Length == 0) return [];

        var ends = new double[lines.Length];
        var gaps = new List<double>();
        for (int i = 0; i < lines.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            double natural = FoliaNativeStageText.RenderEnd(lines[i].Source);
            double next = i + 1 < lines.Length ? lines[i + 1].Source.Start : double.PositiveInfinity;
            ends[i] = Math.Max(lines[i].Source.Start, Math.Min(natural, next));
            if (i + 1 < lines.Length && next > natural) gaps.Add(next - natural);
        }
        gaps.Sort();
        int middle = gaps.Count / 2;
        double median = gaps.Count == 0 ? .5 : gaps.Count % 2 == 0 ? (gaps[middle - 1] + gaps[middle]) / 2 : gaps[middle];
        double threshold = Math.Clamp(median * 2.5, 1.25, 3.5);
        var ranges = new List<(int First, int End)>();
        int first = 0;
        for (int end = 1; end <= lines.Length; end++)
        {
            if (end != lines.Length && lines[end].Source.Start - ends[end - 1] < threshold) continue;
            for (int guard = 0; guard <= 1000 && (end - first > 6 || end - first > 1 && ends[end - 1] - lines[first].Source.Start > 18); guard++)
            {
                token.ThrowIfCancellationRequested();
                int split = Math.Min(first + 4, end - 1);
                double bestGap = double.NegativeInfinity;
                for (int i = first + 2; i < end - 1; i++)
                {
                    double gap = lines[i].Source.Start - ends[i - 1];
                    if (gap > bestGap) { bestGap = gap; split = i; }
                }
                if (recursiveSplit)
                    SplitHead(first, split);
                else
                    ranges.Add((first, split));
                first = split;
            }
            ranges.Add((first, end));
            first = end;
        }

        var result = new Range[ranges.Count];
        for (int p = 0; p < ranges.Count; p++)
        {
            var (a, b) = ranges[p];
            int words = 0, punctuation = 0;
            bool chorus = false;
            for (int i = a; i < b; i++)
            {
                chorus |= lines[i].Source.IsChorus;
                words += wordCounts[i];
                foreach (char c in lines[i].Source.Text)
                    if (c is '!' or '?' or '！' or '？' or '…') punctuation++;
            }
            double start = lines[a].Source.Start, end = ends[b - 1], duration = end - start;
            string kind = chorus ? "chorus" : p == ranges.Count - 1 ? "outro"
                : duration <= 3.5 || words <= 3 ? "breath"
                : punctuation >= 2 || words / Math.Max(duration, 1) > 2.5 ? "lift" : "verse";
            result[p] = new(a, b, kind, start, end);
        }
        return result;

        void SplitHead(int a, int b)
        {
            // Hanabi also subdivides the left side of a cut. Use a stack for long unbroken lyrics.
            var remaining = new Stack<(int First, int End, int Iteration)>();
            remaining.Push((a, b, 0));
            while (remaining.TryPop(out var range))
            {
                token.ThrowIfCancellationRequested();
                var (left, right, iteration) = range;
                if (iteration > 1000 || right - left <= 6 && (right - left == 1 || ends[right - 1] - lines[left].Source.Start <= 18))
                {
                    ranges.Add((left, right));
                    continue;
                }
                int split = Math.Min(left + 4, right - 1);
                double largest = double.NegativeInfinity;
                for (int i = left + 2; i < right - 1; i++)
                {
                    double gap = lines[i].Source.Start - ends[i - 1];
                    if (gap > largest) { largest = gap; split = i; }
                }
                remaining.Push((split, right, iteration + 1));
                remaining.Push((left, split, 0));
            }
        }
    }
}
