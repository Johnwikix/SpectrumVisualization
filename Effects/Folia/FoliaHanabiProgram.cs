using System;
using System.Collections.Generic;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Builds the Hanabi lyric and instrumental shot timeline before a scene is published.</summary>
internal static partial class FoliaHanabiProgram
{
    internal readonly record struct ChorusSpan(double Start, double End);
    internal readonly record struct Slice(int LineIndex, int StartOffset, int EndOffset);
    internal sealed record Shot(string Id, string Kind, double Start, double End, double LyricEnd, Slice[] Slices)
    {
        internal bool IsBridge => Slices.Length == 0;
    }
    internal sealed record Boundary(string Kind, double Start, double End);
    internal sealed record Paragraph(string Id, double Start, double End, Shot[] Shots, Boundary? TransitionOut);
    internal sealed record Score(ChorusSpan[] Chorus, double LyricEnd, Paragraph[] Paragraphs);
    private readonly record struct Section(int First, int Limit, string Kind, double Start, double End, double LyricEnd);
    private readonly record struct Draft(double Start, double End, double LyricEnd, Slice[] Slices);

    internal static Score Compile(FoliaTextAtlas atlas, double duration, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var lines = atlas.Lines;
        var sections = new List<Section>();
        var chorus = new List<ChorusSpan>();
        double lyricEnd = double.PositiveInfinity;
        if (lines.Length == 0)
        {
            double end = Math.Max(1, duration > 0 ? duration : 480);
            int count = Math.Max(1, (int)Math.Floor(end / 28 + .5));
            for (int i = 0; i < count; i++)
            {
                double next = i + 1 == count ? end : end * (i + 1) / count;
                sections.Add(new(0, 0, "break", end * i / count, next, next));
            }
        }
        else
        {
            var counts = new int[lines.Length];
            lyricEnd = double.NegativeInfinity;
            for (int i = 0; i < lines.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var line = lines[i].Source;
                lyricEnd = Math.Max(lyricEnd, FoliaShotParagraphs.RenderEnd(lines, i));
                if (lines[i].Glyphs.Length > 0)
                {
                    var cuts = FoliaWordSegmentation.Boundaries(line.Text);
                    for (int j = 1; j < cuts.Length; j++)
                    {
                        var word = line.Text.AsSpan(cuts[j - 1], cuts[j] - cuts[j - 1]);
                        if (!word.IsEmpty && !word.IsWhiteSpace() && !char.IsPunctuation(word[0])) counts[i]++;
                    }
                }
                if (line.IsChorus)
                {
                    double end = i + 1 < lines.Length ? Math.Max(line.Start, lines[i + 1].Source.Start) : FoliaNativeStageText.RenderEnd(line);
                    if (chorus.Count > 0 && line.Start - chorus[^1].End < 1.5)
                        chorus[^1] = chorus[^1] with { End = Math.Max(chorus[^1].End, end) };
                    else
                        chorus.Add(new(line.Start, end));
                }
            }
            var groups = FoliaShotParagraphs.Group(lines, counts, token, recursiveSplit: true);
            double first = lines[0].Source.Start;
            bool intro = first >= 3;
            if (intro) sections.Add(new(0, 0, "break", 0, first, first));
            for (int i = 0; i < groups.Length; i++)
            {
                var g = groups[i];
                sections.Add(new(g.First, g.End, g.Kind, i == 0 && !intro ? Math.Min(0, first) : g.StartTime,
                    i + 1 < groups.Length ? groups[i + 1].StartTime : Math.Max(lyricEnd, duration), g.EndTime));
            }
        }
        var result = new Paragraph[sections.Count];
        var recent = new Queue<string>(6);
        string? family = null, transition = null;
        for (int pi = 0; pi < sections.Count; pi++)
        {
            token.ThrowIfCancellationRequested();
            var section = sections[pi];
            var drafts = DraftShots(lines, section, token);
            var shots = new Shot[drafts.Count];
            for (int si = 0; si < shots.Length; si++)
            {
                var d = drafts[si];
                var profile = CastShot(section.Kind, d.Slices.Length == 0, recent, family,
                    FormattableString.Invariant($"{atlas.Seed}:{pi}:{si}:hanabi-cast"));
                if (recent.Count == 6) recent.Dequeue();
                recent.Enqueue(profile.Kind);
                family = profile.Family;
                shots[si] = new(FormattableString.Invariant($"p{pi}-hb{si}"), profile.Kind, d.Start, d.End, d.LyricEnd, d.Slices);
            }
            Boundary? boundary = null;
            if (pi + 1 < result.Length)
            {
                transition = ChooseTransition(atlas.Seed, pi, transition);
                double gap = sections[pi + 1].Start - section.LyricEnd;
                double length = transition == "flash" ? Math.Clamp(gap > 0 ? gap * .4 : .35, .28, .5)
                    : Math.Clamp(gap > 0 ? gap * .6 : .8, .5, 1.1);
                boundary = new(transition, Math.Max(section.Start, section.End - length), section.End);
            }
            result[pi] = new(FormattableString.Invariant($"hanabi-p{pi}"), section.Start, section.End, shots, boundary);
        }
        return new(chorus.ToArray(), lyricEnd, result);
    }

    private static FoliaHanabiProfile CastShot(string kind, bool bridge, Queue<string> recent, string? family, string key)
    {
        FoliaHanabiProfile[] choices = FoliaHanabiProfiles.All;
        if (bridge) Narrow(static p => p.Family is "senrin" or "uchiage" or "kiku" or "shakudama");
        if (kind is "chorus" or "lift") Narrow(static p => p.Mood is "loud" or "neutral");
        else if (kind is "verse" or "breath" or "outro") Narrow(static p => p.Mood is "quiet" or "neutral");
        Narrow(p => !recent.Contains(p.Kind));
        if (family != null) Narrow(p => p.Family != family);
        var rng = new FoliaNativeStageText.Random(FoliaShotParagraphs.Hash(key));
        return choices[(int)(rng.Next() * choices.Length)];

        void Narrow(Predicate<FoliaHanabiProfile> keep)
        {
            var filtered = Array.FindAll(choices, keep);
            if (filtered.Length > 0) choices = filtered;
        }
    }

    internal static int Direction(string seed) => FoliaShotParagraphs.Hash(seed + ":spin-direction") % 2 == 0 ? 1 : -1;
}
