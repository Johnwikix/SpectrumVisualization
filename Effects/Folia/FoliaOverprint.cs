using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Immutable type layouts in em units. Only the camera and glyph poses change during playback.</summary>
internal sealed partial class FoliaOverprint
{
    private enum Shot { Orbit, Fold, Rush, Split }
    private readonly record struct Measured(FoliaGlyph Glyph, double Start, double End,
        float Size, float Spin, int Group, Vector3? Color, float Left, float Right, bool CanBreak);
    private readonly record struct Letter(FoliaGlyph Glyph, float Offset);
    private readonly record struct Word(int First, int Count, double Start, double End, Vector2 Center,
        float Width, float Size, float Spin, Vector3? Color, float Landing = 0);
    private sealed record Phrase(Letter[] Letters, Word[] Words, Vector2 Span, Vector2 Flow, float Tilt,
        double Start, double Finish, double Settle, float Handoff, float FocusSpread, bool WordSynced, Shot Shot, int Accent);

    private readonly Phrase[] _phrases;

    internal FoliaOverprint(FoliaTextAtlas atlas, in FoliaSceneRequest request, CancellationToken token)
    {
        var lines = atlas.Lines;
        _phrases = new Phrase[lines.Length];
        uint seed = FoliaShotTimeline.Seed(atlas.Seed);
        float aspect = Math.Clamp(request.Width / Math.Max(1, request.Height), .4f, 3);
        Shot? previous = null;
        for (int i = 0; i < lines.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var line = lines[i];
            double next = i + 1 < lines.Length ? lines[i + 1].Source.Start : double.PositiveInfinity;
            var phrase = Plan(atlas, line, aspect, next, unchecked(seed + (uint)i * 7919), previous, token);
            _phrases[i] = phrase;
            previous = phrase.Shot;
        }
    }

    private static Phrase Plan(FoliaTextAtlas atlas, FoliaPreparedLine line, float aspect,
        double next, uint seed, Shot? previous, CancellationToken token)
    {
        var source = line.Source;
        var timeline = FoliaNativeStageText.Timeline(source, token);
        var colors = new Vector3?[source.Words.Length];
        foreach (ref readonly var item in line.Glyphs.AsSpan())
            if (item.ActiveColor.HasValue) colors[item.Word] = item.ActiveColor;

        float direction = (seed & 1) == 0 ? 1 : -1;
        float tilt = direction * (.19f + .21f * FoliaShotTimeline.Random(seed, 1));
        float axis = (.25f + .94f * FoliaShotTimeline.Random(seed, 2)) * ((seed & 2) == 0 ? 1 : -1);
        var flow = new Vector2(MathF.Cos(axis), MathF.Sin(axis)) * direction;
        var measured = new List<Measured>(timeline.Length);
        float cursor = 0;
        bool space = false, afterCjk = false;
        int wordStart = 0;
        double finish = source.Start;
        // Line-only lyrics enter in a short cascade, without waiting for synthetic syllable times.
        bool synced = source.WordSynced && source.Words.Length > 0;
        double cascade = Math.Min(1.2, Math.Max(.04, source.End - source.Start) * .42);
        for (int i = 0; i < timeline.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            ref readonly var timing = ref timeline[i];
            if (!atlas.CharacterGlyphs.TryGetValue(timing.Text, out var glyph)) continue;
            if (string.IsNullOrWhiteSpace(timing.Text))
            {
                cursor += glyph.Advance;
                space = true;
                continue;
            }

            // Keep the original spaces even when the timed words omit them. Give Latin
            // letters in one word a common scale and acceleration.
            bool cjk = FoliaWordSegmentation.ContainsEastAsianScript(timing.Text);
            if (space || cjk || afterCjk || i > 0 && timing.Word != timeline[i - 1].Word) wordStart = i;
            afterCjk = cjk;
            int group = cjk ? i : timing.Word < 0 ? wordStart : timing.Word;
            uint key = unchecked(seed + (uint)group * 101);
            Vector3? color = timing.Word >= 0 ? colors[timing.Word] : null;
            float size = color.HasValue ? 1.19f : .9f + .19f * FoliaShotTimeline.Random(key, 3);
            float turn = FoliaShotTimeline.Random(key, 4) - .5f;
            double start = synced ? timing.Start : source.Start + cascade * wordStart / timeline.Length;
            double end = synced ? timing.End : start + .18;
            finish = Math.Max(finish, end);
            float width = glyph.Advance * size;
            measured.Add(new(glyph, start, end, size, turn * 1.38f, wordStart, color, cursor, cursor + width, space || cjk));
            cursor += width + (cjk ? .048f : .012f);
            space = false;
        }

        var letters = new Letter[measured.Count];
        var words = Arrange(measured, letters, aspect, direction, out var span);
        Shot shot = letters.Length <= 3 ? Shot.Split
            : source.IsChorus ? Shot.Fold
            : span.Y > 1.5f && FoliaShotTimeline.Random(seed, 5) > .45f ? Shot.Rush : Shot.Orbit;
        if (shot == previous && shot != Shot.Split)
            shot = shot == Shot.Orbit ? Shot.Fold : Shot.Orbit;
        float handoff = (float)Math.Clamp((next - source.Start) * .42, .075, .52);
        // Finish the pullback while there is still time to read the line. An extended
        // final note should not keep the rest of the sentence out of frame.
        double last = words.Length == 0 ? source.Start : words[^1].Start;
        double settle = Math.Max(source.Start + .1, Math.Min(next - .2, Math.Min(finish, last + .38)));
        float spacing = words.Length > 1 ? (float)(last - words[0].Start) / (words.Length - 1) : 0;
        float spread = Math.Clamp(.14f + .42f * spacing, .22f, .39f);
        if (span.Y > 1.5f) spread += .08f;
        TimeEntrances(words, next, handoff, synced);
        return new(letters, words, span, flow, tilt, source.Start, finish, settle, handoff, spread, synced, shot, FindAccent(words));
    }

    private static void TimeEntrances(Span<Word> words, double next, float handoff, bool synced)
    {
        for (int i = 0; i < words.Length; i++)
        {
            ref var word = ref words[i];
            double following = i + 1 < words.Length ? words[i + 1].Start : next;
            double spacing = Math.Min(following, word.End) - word.Start;
            float landing = .21f + .38f * (float)Math.Clamp(spacing, .04, .52);
            // Compress the motion on rapid syllables without moving the cue.
            if (synced) landing = Math.Min(landing, Math.Max(.06f, (float)spacing));
            word = word with { Landing = Math.Min(landing, handoff) };
        }
    }

    private static int FindAccent(ReadOnlySpan<Word> words)
    {
        int best = 0;
        double bestScore = double.NegativeInfinity;
        for (int i = 0; i < words.Length; i++)
        {
            ref readonly var word = ref words[i];
            double duration = Math.Clamp(word.End - word.Start, 0, 1.2);
            double distance = Math.Abs((2 * i + 1d) / words.Length - 1);
            double score = duration + (word.Color.HasValue ? .65 : 0) - .26 * distance;
            if (score < bestScore) continue;
            best = i;
            bestScore = score;
        }
        return best;
    }

    private static Word[] Arrange(List<Measured> glyphs, Span<Letter> letters, float aspect, float direction, out Vector2 span)
    {
        span = Vector2.One;
        if (glyphs.Count == 0) return [];
        float total = glyphs[^1].Right - glyphs[0].Left;
        int rows = Math.Clamp((int)MathF.Round(MathF.Sqrt(total / (aspect * 1.75f))), 1, 4);
        // Choose balanced breaks at source word boundaries. A long unbroken word stays intact.
        Span<int> breaks = stackalloc int[5];
        int count = 0;
        breaks[0] = 0;
        for (int row = 1; row < rows; row++)
        {
            float target = glyphs[0].Left + total * row / rows;
            float best = float.PositiveInfinity;
            int split = -1;
            for (int i = breaks[count] + 1; i < glyphs.Count; i++)
            {
                if (!glyphs[i].CanBreak) continue;
                float distance = Math.Abs(glyphs[i].Left - target);
                if (distance >= best) break;
                best = distance;
                split = i;
            }
            if (split < 0) break;
            breaks[++count] = split;
        }
        breaks[++count] = glyphs.Count;

        var words = new List<Word>(glyphs.Count);
        const float leading = 1.23f;
        span.Y = leading * count;
        for (int row = 0; row < count; row++)
        {
            int first = breaks[row], last = breaks[row + 1];
            float offset = row - (count - 1) * .5f;
            float indent = offset * direction * .55f;
            float center = (glyphs[first].Left + glyphs[last - 1].Right) * .5f;
            span.X = Math.Max(span.X, glyphs[last - 1].Right - glyphs[first].Left + 2 * Math.Abs(indent));
            // A word rotates around a shared pivot. Store the glyphs in its local plane.
            for (int i = first; i < last;)
            {
                var item = glyphs[i];
                int end = i + 1;
                while (end < last && glyphs[end].Group == item.Group) end++;
                var tail = glyphs[end - 1];
                float pivot = (item.Left + tail.Right) * .5f;
                words.Add(new(i, end - i, item.Start, tail.End, new(pivot - center + indent, offset * leading),
                    tail.Right - item.Left, item.Size, item.Spin, item.Color));
                for (; i < end; i++)
                {
                    var glyph = glyphs[i];
                    letters[i] = new(glyph.Glyph, ((glyph.Left + glyph.Right) * .5f - pivot) / item.Size);
                }
            }
        }
        return words.ToArray();
    }
}
