using System;
using System.Collections.Generic;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Determines shot casting and camera segment boundaries for a seamless song.</summary>
internal static class FoliaLumiereShotPlanner
{
    internal readonly record struct Section(double Start, double End, string Kind);
    internal sealed record Shot(FoliaLumiereProfiles.Descriptor Profile, int[] Lines, double Start, double End, double LyricEnd, bool Bridge);
    internal sealed record Program(string Id, double Start, double End, Section[] Sections, Shot[] Shots, int Lead);
    private readonly record struct Structure(int First, int End);
    private readonly record struct Paragraph(Structure Lines, string Kind, double Start, double End);

    internal static Program Compile(FoliaPreparedLine[] lines, string seed, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var ends = new double[lines.Length];
        var paragraphs = lines.Length > 0 ? PlanLyrics(lines, ends, token) : PlanInstrumental();
        var shots = new List<Shot>();
        var recent = new Queue<string>(3);
        string? family = null;
        int lead = -1;
        for (int i = 0; i < paragraphs.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var paragraph = paragraphs[i];
            int shotIndex = 0;
            if (paragraph.Lines.First == paragraph.Lines.End)
                AddBridge(paragraph.Start, paragraph.End);
            for (int li = paragraph.Lines.First; li < paragraph.Lines.End;)
            {
                token.ThrowIfCancellationRequested();
                double first = lines[li].Source.Start;
                int size = 1;
                if (li + 1 < paragraph.Lines.End && ends[li] - first < 3.6
                    && ends[li + 1] - lines[li + 1].Source.Start < 3.6 && ends[li + 1] - first <= 7)
                    size = 2;
                double lyricEnd = size == 2 ? Math.Max(ends[li], ends[li + 1]) : ends[li];
                double next = li + size < paragraph.Lines.End ? lines[li + size].Source.Start : paragraph.End;
                double start = shotIndex == 0 ? Math.Min(paragraph.Start, first) : first;
                bool hasBridge = next - lyricEnd >= 4;
                double end = hasBridge ? lyricEnd + .6 : Math.Max(next, lyricEnd);
                if (lead < 0)
                    lead = shots.Count;
                AddShot(size == 2 ? [li, li + 1] : [li], start, end, hasBridge ? lyricEnd : Math.Min(lyricEnd, next), false);
                if (hasBridge)
                    AddBridge(end, next);
                li += size;
            }

            void AddBridge(double start, double end)
            {
                double length = end - start;
                int count = length > 16 ? Math.Max(2, (int)Math.Floor(length / 10 + .5)) : 1;
                for (int bridge = 0; bridge < count; bridge++)
                {
                    token.ThrowIfCancellationRequested();
                    double from = start + length * bridge / count;
                    double to = bridge + 1 == count ? end : start + length * (bridge + 1) / count;
                    AddShot([], from, to, to, true);
                }
            }

            void AddShot(int[] indices, double start, double end, double lyricEnd, bool bridge)
            {
                string key = FormattableString.Invariant($"{seed}:{i}:{shotIndex++}:cast");
                var profile = Cast(key, paragraph.Kind, bridge, recent, family);
                if (recent.Count == 3)
                    recent.Dequeue();
                recent.Enqueue(profile.Kind);
                family = profile.Family;
                shots.Add(new(profile, indices, start, end, lyricEnd, bridge));
            }
        }

        Section[] sections = paragraphs.Count > 1 ? new Section[paragraphs.Count] : [];
        for (int i = 0; i < sections.Length; i++)
        {
            var paragraph = paragraphs[i];
            sections[i] = new(paragraph.Start, paragraph.End, paragraph.Kind);
        }
        return new(sections.Length > 0 ? "lumiere-seamless" : "lumiere-p0", paragraphs[0].Start, paragraphs[^1].End,
            sections, shots.ToArray(), Math.Max(0, lead));
    }

    private static List<Paragraph> PlanInstrumental()
    {
        var paragraphs = new List<Paragraph>(15);
        for (int i = 0; i < 15; i++)
            paragraphs.Add(new(default, "break", i * 32, (i + 1) * 32));
        return paragraphs;
    }

    private static List<Paragraph> PlanLyrics(FoliaPreparedLine[] lines, double[] ends, CancellationToken token)
    {
        var gaps = new List<double>(lines.Length - 1);
        double programEnd = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var line = lines[i].Source;
            double end = FoliaNativeStageText.RenderEnd(line);
            if (i + 1 < lines.Length)
            {
                double next = lines[i + 1].Source.Start;
                double gap = next - Math.Min(end, next);
                if (gap > 0)
                    gaps.Add(gap);
                end = Math.Min(end, next);
            }
            ends[i] = Math.Max(line.Start, end);
            programEnd = Math.Max(programEnd, ends[i]);
        }
        gaps.Sort();
        int middle = gaps.Count / 2;
        double median = gaps.Count == 0 ? .5 : (gaps.Count & 1) == 0 ? (gaps[middle - 1] + gaps[middle]) / 2 : gaps[middle];
        double threshold = Math.Clamp(median * 2.5, 1.25, 3.5);
        var drafts = new List<Structure>();
        int first = 0;
        for (int i = 1; i < lines.Length; i++)
            if (lines[i].Source.Start - ends[i - 1] >= threshold)
            {
                SplitDraft(lines, ends, first, i, drafts, token);
                first = i;
            }
        SplitDraft(lines, ends, first, lines.Length, drafts, token);
        double firstStart = lines[0].Source.Start;
        bool intro = firstStart >= 4;
        var plans = new List<Paragraph>(drafts.Count + 1);
        if (intro)
            plans.Add(new(default, "break", 0, firstStart));
        for (int i = 0; i < drafts.Count; i++)
        {
            var draft = drafts[i];
            double start = i == 0 && !intro ? Math.Min(0, firstStart) : lines[draft.First].Source.Start;
            double end = i + 1 < drafts.Count ? lines[drafts[i + 1].First].Source.Start : programEnd;
            plans.Add(new(draft, Classify(lines, ends, draft, i == drafts.Count - 1), start, end));
        }
        return plans;
    }

    private static void SplitDraft(FoliaPreparedLine[] lines, ReadOnlySpan<double> ends, int start, int end,
        List<Structure> drafts, CancellationToken token)
    {
        // Use an explicit stack so splitting a long contiguous lyric does not grow the call stack.
        var pending = new Stack<Structure>();
        pending.Push(new(start, end));
        while (pending.TryPop(out var draft))
        {
            token.ThrowIfCancellationRequested();
            int count = draft.End - draft.First;
            if (count <= 6 && (count == 1 || ends[draft.End - 1] - lines[draft.First].Source.Start <= 18))
            {
                drafts.Add(draft);
                continue;
            }
            int split = draft.First + Math.Min(4, count - 1);
            double biggest = double.NegativeInfinity;
            for (int i = draft.First + 2; i < draft.End - 1; i++)
            {
                double gap = lines[i].Source.Start - ends[i - 1];
                if (gap > biggest)
                {
                    biggest = gap;
                    split = i;
                }
            }
            pending.Push(new(split, draft.End));
            pending.Push(new(draft.First, split));
        }
    }

    private static string Classify(FoliaPreparedLine[] lines, ReadOnlySpan<double> ends, in Structure draft, bool last)
    {
        for (int i = draft.First; i < draft.End; i++)
            if (lines[i].Source.IsChorus)
                return "chorus";
        if (last)
            return "outro";
        double duration = ends[draft.End - 1] - lines[draft.First].Source.Start;
        int words = 0, punctuation = 0;
        for (int i = draft.First; i < draft.End; i++)
        {
            var line = lines[i];
            foreach (char ch in line.Source.Text)
                if (ch is '!' or '?' or '！' or '？' or '…')
                    punctuation++;
            if (line.Glyphs.Length == 0)
                continue;
            int[] boundaries = FoliaWordSegmentation.Boundaries(line.Source.Text);
            for (int b = 1; b < boundaries.Length; b++)
            {
                var segment = line.Source.Text.AsSpan(boundaries[b - 1], boundaries[b] - boundaries[b - 1]);
                if (!segment.IsWhiteSpace() && !char.IsPunctuation(segment[0]))
                    words++;
            }
        }
        if (duration <= 3.5 || words <= 3)
            return "breath";
        return punctuation >= 2 || words / Math.Max(duration, 1) > 2.5 ? "lift" : "verse";
    }

    private static FoliaLumiereProfiles.Descriptor Cast(string seed, string kind, bool bridge, Queue<string> recent, string? family)
    {
        var catalog = FoliaLumiereProfiles.Catalog;
        Span<int> candidates = stackalloc int[catalog.Length], filtered = stackalloc int[catalog.Length];
        for (int i = 0; i < catalog.Length; i++)
            candidates[i] = i;
        int count = catalog.Length;
        for (int stage = bridge ? 0 : 1; stage <= 3; stage++)
        {
            int matches = 0;
            for (int i = 0; i < count; i++)
            {
                int index = candidates[i];
                var profile = catalog[index];
                bool keep = stage switch
                {
                    0 => profile.Family is "motes" or "astral" or "zenith" && profile.Mood != "loud",
                    1 => kind switch
                    {
                        "chorus" or "lift" => profile.Mood is "loud" or "neutral",
                        "verse" or "breath" => profile.Mood is "quiet" or "neutral",
                        "outro" => profile.Mood == "quiet",
                        _ => true,
                    },
                    2 => !recent.Contains(profile.Kind),
                    _ => profile.Family != family,
                };
                if (keep)
                    filtered[matches++] = index;
            }
            if (matches >= (stage == 3 ? 3 : 1))
            {
                filtered[..matches].CopyTo(candidates);
                count = matches;
            }
        }
        var random = Random(seed);
        return catalog[candidates[(int)Math.Floor(random.Next() * count)]];
    }

    internal static FoliaNativeStageText.Random Random(ReadOnlySpan<char> seed, int skip = 0)
    {
        uint hash = 2166136261;
        unchecked
        {
            foreach (char character in seed)
                hash = (hash ^ character) * 16777619;
            return new(hash + (uint)skip * 1831565813);
        }
    }
}
