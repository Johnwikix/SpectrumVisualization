using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed record Planned(Profile Profile, double Start, double End, double LyricEnd, long Seed,
        double Flow, Vector4 Camera, Vector4 CameraEnd, ArtDecor Decor, Segment[] Segments,
        int Paragraph, double ParagraphStart, float PostSeed, Transition? Enter, Transition? Exit);
    private readonly record struct Chunk(int Line, int First, int End, double StartTime, double LyricEnd);
    private static class Candidates
    {
        internal static readonly Profile[] Quiet = Array.FindAll(Profiles, static p => p.Mood == "quiet");
        internal static readonly Profile[] Chorus = Array.FindAll(Profiles, static p => p.Mood is "neutral" or "loud");
        internal static readonly Profile[] Bridges = Array.FindAll(Profiles, static p => p.Mood is "quiet" or "neutral");
    }
    private static readonly string[] Motifs = ["diamonds", "hatch-twin", "band-cross", "poster-diamond", "doodle"];
    private static readonly string[] Transitions = ["block-wipe", "camera-pan", "shape-carry"];
    private static float S(double value) => FoliaPlanNumber.ToSingle(value);

    private static Planned[] PlanShots(FoliaPreparedLine[] lines, string seed, CancellationToken token)
    {
        var segments = SegmentLines(lines, token);
        var wordCounts = new int[lines.Length];
        for (int i = 0; i < segments.Length; i++)
            foreach (var s in segments[i]) if (s.IsWordLike) wordCounts[i]++;
        var paragraphs = FoliaShotParagraphs.Group(lines, wordCounts, token);
        var result = new List<Planned>();
        Profile? previous = null;
        string? previousMotif = null;
        double? previousFlow = null;
        Transition? incoming = null;
        for (int p = 0; p < paragraphs.Length; p++)
        {
            var paragraph = paragraphs[p];
            int firstShot = result.Count;
            Transition? outgoing = null;
            double gap = p + 1 < paragraphs.Length ? paragraphs[p + 1].StartTime - paragraph.EndTime : 0;
            if (p + 1 < paragraphs.Length)
            {
                double end = paragraphs[p + 1].StartTime;
                double duration = Math.Clamp(Math.Max(gap, 0) + .3, .35, 1);
                string transition = FoliaShotParagraphs.Choose(Transitions, $"{seed}:{p}:transition", incoming?.Kind);
                outgoing = new(transition, Math.Max(paragraph.StartTime, end - duration), end);
            }
            uint paragraphSeed = FoliaShotParagraphs.Hash($"{seed}:tempera-p{p}");
            float post = S(paragraphSeed % 10000 / 10000d);
            List<Chunk> chunks = Chunks(segments, seed, p, paragraph, token);
            for (int si = 0; si < chunks.Count; si++)
            {
                token.ThrowIfCancellationRequested();
                var chunk = chunks[si];
                var source = segments[chunk.Line];
                var text = new StringBuilder();
                var visible = new List<Segment>(chunk.End - chunk.First);
                int words = 0;
                for (int j = chunk.First; j < chunk.End; j++)
                {
                    Segment s = source[j];
                    text.Append(s.Text);
                    if (s.IsWordLike) words++;
                    if (!FoliaLyricLayoutWords.Trim(s.Text).IsEmpty) visible.Add(s);
                }
                Profile[] choices = paragraph.Kind == "breath" || paragraph.Kind != "chorus" && words <= 2
                    ? Candidates.Quiet : paragraph.Kind == "chorus" ? Candidates.Chorus : Profiles;
                string key = $"{seed}:{p}:{si}";
                var profile = PickProfile(choices, key + ":" + text, previous);
                double end = Math.Max(chunk.StartTime + .2, si + 1 < chunks.Count ? chunks[si + 1].StartTime : chunk.LyricEnd);
                if (si + 1 == chunks.Count) end = Math.Max(end, paragraph.EndTime);
                AddShot(profile, key, chunk.StartTime, end, chunk.LyricEnd, visible.ToArray());
            }
            if (gap >= 1.2)
            {
                int count = Math.Clamp((int)Math.Ceiling(gap / 5), 1, 3);
                double step = gap / count;
                for (int i = 0; i < count; i++)
                {
                    string key = $"{seed}:{p}:bridge{i}";
                    var profile = PickProfile(Candidates.Bridges, key, previous);
                    double end = paragraph.EndTime + step * (i + 1);
                    AddShot(profile, key, paragraph.EndTime + step * i, end, end, []);
                }
            }
            if (result.Count > firstShot && incoming is { Kind: not "block-wipe" })
            {
                var first = result[firstShot];
                result[firstShot] = first with { Start = Math.Min(first.Start, Math.Max(incoming.Start, paragraphs[p - 1].EndTime)) };
            }
            incoming = outgoing;

            void AddShot(Profile profile, string key, double start, double end, double lyricEnd, Segment[] text)
            {
                uint cameraSeed = FoliaShotParagraphs.Hash(key + ":camera");
                double flow = previousFlow.HasValue
                    ? previousFlow.Value + ((Math.Sin(previousFlow.Value) >= 0 ? 1 : -1) * Math.PI / 2 - previousFlow.Value) * .3
                        + (ArtHash(cameraSeed, 7, 73) - .5) * .5
                    : (ArtHash(cameraSeed, 6, 71) > .5 ? 1 : -1) * Math.PI / 2 + (ArtHash(cameraSeed, 8, 79) - .5) * .4;
                previousFlow = flow;
                previous = profile;
                double x = (ArtHash(cameraSeed, 1, 11) - .5) * .02, y = (ArtHash(cameraSeed, 2, 23) - .5) * .02;
                double z = ArtHash(cameraSeed, 3, 37) * .025, r = (ArtHash(cameraSeed, 4, 51) - .5) * .012;
                double travelX = Math.Cos(flow) * profile.Travel, travelY = Math.Sin(flow) * profile.Travel;
                Vector4 camera = new(S(-travelX / 2 + x), S(-travelY / 2 + y), S(profile.ZoomStart + z), S(r));
                Vector4 cameraEnd = new(S(travelX / 2 + x), S(travelY / 2 + y), S(profile.ZoomEnd + z), S(-r));
                string decorKey = key + ":decor";
                previousMotif = FoliaShotParagraphs.Choose(Motifs, decorKey, previousMotif);
                uint decorSeed = FoliaShotParagraphs.Hash(decorKey);
                var decor = new ArtDecor(previousMotif, (ArtHash(decorSeed, 1, 83) - .5) * (Math.PI / 2),
                    1 + (int)(ArtHash(decorSeed, 2, 89) * 3), unchecked((decorSeed ^ 97u) * 2654435761u));
                long shotSeed = paragraphSeed + (long)(result.Count - firstShot) * 97;
                result.Add(new(profile, start, end, lyricEnd, shotSeed, flow, camera, cameraEnd, decor,
                    text, p, paragraph.StartTime, post, incoming, outgoing));
            }
        }
        return result.ToArray();
    }

    private static Profile PickProfile(Profile[] choices, string key, Profile? previous)
    {
        int start = (int)(FoliaShotParagraphs.Hash(key) % choices.Length);
        if (choices[start] != previous || choices.Length == 1) return choices[start];
        return choices[(start + 1) % choices.Length];
    }

    private static List<Chunk> Chunks(Segment[][] lines, string seed, int p, FoliaShotParagraphs.Range paragraph, CancellationToken token)
    {
        var chunks = new List<Chunk>();
        for (int li = paragraph.First; li < paragraph.End; li++)
        {
            token.ThrowIfCancellationRequested();
            var source = lines[li];
            var usable = new List<int>(source.Length);
            for (int i = 0; i < source.Length; i++)
                if (source[i].Graphemes.Length > 0 && !FoliaLyricLayoutWords.Trim(source[i].Text).IsEmpty) usable.Add(i);
            if (usable.Count == 0) continue;
            int first = usable[0], words = 0;
            double start = source[first].Start;
            for (int i = 0; i < usable.Count; i++)
            {
                int index = usable[i];
                var s = source[index];
                words++;
                uint chunkSeed = FoliaShotParagraphs.Hash($"{seed}:{p}:{li}:{chunks.Count}");
                int target = 2 + (int)(ArtHash(chunkSeed, 1, 179) * 3);
                double spent = s.End - start;
                if (i + 1 < usable.Count)
                {
                    var next = source[usable[i + 1]];
                    if (words < target && spent < 2.2) continue;
                    if (spent < 3.2 && next.StartOffset == s.EndOffset && SingleHan(s) && SingleHan(next)) continue;
                }
                chunks.Add(new(li, first, index + 1, start, Math.Max(s.End, start + .2)));
                if (i + 1 < usable.Count)
                {
                    first = usable[i + 1];
                    start = source[first].Start;
                    words = 0;
                }
            }
        }
        return chunks;
    }

    private static bool SingleHan(Segment s)
    {
        if (!s.IsWordLike || !Rune.TryGetRuneAt(s.Text, 0, out Rune rune) || rune.Utf16SequenceLength != s.Text.Length) return false;
        // Unicode Script=Han ranges used by the original chunker, including supplementary-plane ideographs.
        return rune.Value is >= 11904 and <= 11929 or >= 11931 and <= 12019 or >= 12032 and <= 12245 or 12293 or 12295
            or >= 12321 and <= 12329 or >= 12344 and <= 12347 or >= 13312 and <= 19903 or >= 19968 and <= 40959
            or >= 63744 and <= 64109 or >= 64112 and <= 64217 or >= 94178 and <= 94179 or >= 94192 and <= 94198
            or >= 131072 and <= 173791 or >= 173824 and <= 178205 or >= 178208 and <= 183981 or >= 183984 and <= 191456
            or >= 191472 and <= 192093 or >= 194560 and <= 195101 or >= 196608 and <= 201546 or >= 201552 and <= 210041;
    }
}
