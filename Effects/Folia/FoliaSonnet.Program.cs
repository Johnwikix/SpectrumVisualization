using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnet
{
    private static readonly string[] ShotKinds =
        ["editorial-column", "type-impact", "fragment-collage", "tracking-ribbon", "mask-reveal", "poster-blocks", "quiet-tableau"];
    private static readonly string[] TransitionKinds = ["fast-blur", "mono-glitch", "camera-pull"];

    private readonly record struct TextSegment(string Text, int StartOffset, int EndOffset,
        int Line, int FirstGlyph, int EndGlyph, bool WordLike, double Start, double End);
    private sealed record ProgramLine(int Index, FoliaPreparedLine Text, double RenderEnd, TextSegment[] Segments);
    private readonly record struct ShotCamera(double X, double Y, double Scale, double Rotation);
    private sealed record ShotPlan(string Kind, string Id, int Paragraph, int Ordinal, string ParagraphKind,
        double Start, double End, double ParagraphStart, double GeometrySeed, uint TransitionSeed,
        ShotCamera Camera, ProgramLine[] Lines, double[] Cues, Transition? Enter, Transition? Exit);

    private static ShotPlan[] PlanShots(FoliaTextAtlas atlas, CancellationToken token)
    {
        var lines = atlas.Lines;
        if (lines.Length == 0) return [];
        var compiled = new ProgramLine[lines.Length];
        var wordCounts = new int[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var segments = BuildSegments(lines[i], i, token);
            foreach (var segment in segments)
                if (segment.WordLike) wordCounts[i]++;
            compiled[i] = new(i, lines[i], FoliaShotParagraphs.RenderEnd(lines, i), segments);
        }
        var paragraphs = FoliaShotParagraphs.Group(lines, wordCounts, token);
        var shots = new List<ShotPlan>();
        string? previousShot = null, previousTransition = null;
        Transition? enter = null;
        for (int p = 0; p < paragraphs.Length; p++)
        {
            token.ThrowIfCancellationRequested();
            var (start, end, paragraphKind, paragraphStart, paragraphEnd) = paragraphs[p];
            Transition? exit = null;
            if (p + 1 < paragraphs.Length)
            {
                string transition = FoliaShotParagraphs.Choose(TransitionKinds, $"{atlas.Seed}:{p}:transition", previousTransition);
                previousTransition = transition;
                double transitionEnd = paragraphs[p + 1].StartTime;
                double gap = transitionEnd - paragraphEnd;
                double duration = Math.Clamp(gap > 0 ? gap * .5 : .2, .16, .3);
                exit = new(transition, Math.Max(paragraphStart, transitionEnd - duration), transitionEnd);
            }

            string paragraphId = $"{atlas.Seed}:sonnet-p{p}";
            uint seed = FoliaShotParagraphs.Hash(paragraphId);
            uint transitionSeed = FoliaShotParagraphs.Hash(paragraphId + ":transition-frame");
            int ordinal = 0;
            for (int i = start; i < end;)
            {
                double shotStart = compiled[i].Text.Source.Start;
                int j = i + 1;
                while (j < end && j - i < 4 && compiled[j].RenderEnd - shotStart <= 6) j++;
                ProgramLine[] group = compiled[i..j];
                var signature = new string[group.Length];
                var cues = new List<double>();
                int wordCount = 0;
                for (int lineIndex = 0; lineIndex < group.Length; lineIndex++)
                {
                    var line = group[lineIndex];
                    signature[lineIndex] = line.Text.Source.Text;
                    foreach (var segment in line.Segments)
                    {
                        if (segment.WordLike) wordCount++;
                        if (segment.Text.Length != 0) cues.Add(segment.Start);
                    }
                }
                string shotKey = $"{atlas.Seed}:{p}:{ordinal}";
                string kind = FoliaShotParagraphs.Choose(ShotKinds, shotKey + ":" + string.Join('|', signature), previousShot);
                if (paragraphKind == "breath" && ordinal == 0 && wordCount <= 2) kind = "quiet-tableau";
                if (paragraphKind == "chorus" && kind == "quiet-tableau") kind = "type-impact";
                previousShot = kind;
                uint camera = FoliaShotParagraphs.Hash(shotKey + ":camera");
                double zoomBase = kind == "poster-blocks" ? 1.02 : kind == "quiet-tableau" ? 1.12 : 1.22;
                double zoomSpan = kind == "poster-blocks" ? .16 : kind == "quiet-tableau" ? .2 : .26;
                shots.Add(new(kind, $"p{p}-s{ordinal}", p, ordinal, paragraphKind, shotStart, group[^1].RenderEnd,
                    paragraphStart, seed + ordinal * 97d, transitionSeed,
                    new(((camera & 255) / 255d - .5) * .18, ((camera >> 8 & 255) / 255d - .5) * .14,
                        zoomBase + (camera >> 16 & 255) / 255d * zoomSpan, ((camera >> 24 & 255) / 255d - .5) * .08),
                    group, cues.ToArray(), enter, exit));
                ordinal++;
                i = j;
            }
            enter = exit;
        }
        return shots.ToArray();
    }

    private static TextSegment[] BuildSegments(FoliaPreparedLine line, int index, CancellationToken token)
    {
        if (line.Glyphs.Length == 0) return [];
        string source = line.Source.Text;
        int[] offsets = StringInfo.ParseCombiningCharacters(source);
        int[] boundaries = FoliaWordSegmentation.Boundaries(source);
        var segments = new List<TextSegment>(boundaries.Length);
        for (int i = 1; i < boundaries.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            int first = boundaries[i - 1], end = boundaries[i];
            if (end <= first) continue;
            var text = source.AsSpan(first, end - first);
            int a = Array.BinarySearch(offsets, first), b = Array.BinarySearch(offsets, end);
            if (a < 0) a = Math.Max(0, ~a - 1);
            if (b < 0) b = ~b;
            a = Math.Min(a, line.Glyphs.Length - 1);
            b = Math.Min(b, line.Glyphs.Length);
            segments.Add(new(text.ToString(), first, end, index, a, b, !text.IsWhiteSpace() && !char.IsPunctuation(text[0]),
                line.Glyphs[a].Start, line.Glyphs[Math.Max(a, b - 1)].End));
        }
        return segments.ToArray();
    }

}
