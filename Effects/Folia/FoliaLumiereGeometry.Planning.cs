using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaLumiereGeometry
{
    private readonly record struct SourceWord(string Text, int Start, int End, bool Blank);
    private readonly record struct SourceSegment(string Text, bool WordLike);
    internal readonly record struct TimedGlyph(string Text, double Start, double End);
    private sealed record LyricInput(SourceSegment[] Segments, TimedGlyph[] Timeline);
    internal readonly record struct WordSpan(int Start, int End, bool Blank);
    internal sealed record DecorInput(TimedGlyph[] Timeline, TimedGlyph[] ReferenceTimeline, WordSpan[] Words);

    private FoliaLumiereGeometry(FoliaPreparedLine[] lyrics, Line[] lines, int[] typography, Vector4 region,
        Vector2 decay, float width, float height, float hero)
    {
        _lyrics = lyrics;
        _width = width;
        _height = height;
        _hero = hero;
        _fontH = hero / height;
        _region = region;
        _decayStrength = decay.X;
        _decayDelay = decay.Y;
        float left = Math.Max(30, width * .065f) / height + .04f;
        float top = Math.Max(30, height * .085f) / height + .035f;
        _band = new(left, width / height - left, top, Math.Max(top + .2f, .8f));
        _columnCap = (_band.W - _band.Z) * height;
        _typography = typography;
        _lines = lines;
        _moves = new Move[lyrics.Length + 1];
        int maximumGlyphs = 0;
        foreach (var line in lyrics)
            maximumGlyphs = Math.Max(maximumGlyphs, line.Glyphs.Length);
        _trailPoints = new Vector2[maximumGlyphs * 21];
    }

    internal static FoliaLumiereGeometry Compile(FoliaTextAtlas atlas, FoliaLumiereShotPlanner.Program program,
        float width, float height, float scale, CancellationToken token, out DecorInput[] decor)
    {
        var lead = program.Shots[program.Lead].Profile;
        double w = FoliaPlanNumber.FromSingle(width), h = FoliaPlanNumber.FromSingle(height), aspect = w / h;
        double hero = lead.HeroSize * h * FoliaPlanNumber.FromSingle(scale);
        double left = Math.Max(30, w * .065) / h + .04;
        double top = Math.Max(30, h * .085) / h + .035;
        double columnCap = (Math.Max(top + .2, .8) - top) * h;
        double horizontal = (aspect - left - left) * h;
        string seed = atlas.Seed + ":" + program.Id;

        var source = new LyricInput[atlas.Lines.Length];
        var byText = new Dictionary<string, LyricInput>(atlas.Lines.Length, StringComparer.Ordinal);
        for (int i = 0; i < source.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            source[i] = ReadLyric(atlas.Lines[i]);
            byText.TryAdd(atlas.Lines[i].Source.Text, source[i]);
        }
        var lines = new Line[source.Length];
        var typography = new int[source.Length];
        decor = new DecorInput[source.Length];
        var lightAnchors = PlanLightAnchors(atlas, token);
        int randomOffset = 0;
        for (int li = 0; li < lines.Length; li++)
        {
            token.ThrowIfCancellationRequested();
            var lyric = atlas.Lines[li].Source;
            var words = BuildWords(source[li], byText);
            var wordSeed = FormattableString.Invariant($"{seed}:{li}:{lyric.Text}");
            var (scales, jags) = StyleWords(words, wordSeed);
            string[] text = FoliaNativeStageText.Split(lyric.Text);
            var measures = new GlyphMeasure[text.Length];
            const double maximumScale = 1.5;
            double size = hero * maximumScale;
            int word = 0;
            for (int gi = 0; gi < measures.Length; gi++)
            {
                while (word < words.Length && gi >= words[word].End)
                    word++;
                int style = word < words.Length ? word : 0;
                double glyphScale = scales.Length > 0 ? scales[style] : 1;
                double jag = (jags.Length > 0 ? jags[style] : 0) * hero;
                double canvas = FoliaLyricLayoutMetrics.Advance(atlas.CharacterGlyphs, text[gi]) * size + .04 * size;
                measures[gi] = new(text[gi], glyphScale, canvas / maximumScale * glyphScale, jag, Upright(text[gi]));
            }
            var flow = PlanFlow(measures, words, atlas.CharacterGlyphs, hero, horizontal, columnCap, token);
            var random = FoliaLumiereShotPlanner.Random(seed + ":window", randomOffset);
            var glyphs = new Glyph[text.Length];
            var prepared = atlas.Lines[li].Glyphs;
            for (int gi = 0; gi < glyphs.Length; gi++)
            {
                var motion = PlanGlyph(hero, measures[gi].Scale, measures[gi].Upright, ref random);
                if (gi < prepared.Length && lightAnchors.TryGetValue(prepared[gi].Glyph, out var anchors))
                    motion = motion with { LightAnchor = motion.Star.Y < -.2f ? anchors.Upper : anchors.Lower };
                glyphs[gi] = motion;
            }
            randomOffset = unchecked(randomOffset + byText[lyric.Text].Timeline.Length * 19 + 4);
            double jitter = (random.Next() - .5) * .16;
            double angle = random.Next() * Math.PI * 2, velocity = .013 + random.Next() * (.022 - .013);
            var slots = FreeSlots(FormattableString.Invariant($"{seed}:placements:{li}"), lead.Region.Width * aspect, lead.Region.Height);
            lines[li] = new(flow, slots, Single(jitter), Point(Math.Cos(angle) * velocity, Math.Sin(angle) * velocity), Single(random.Next() * Math.PI * 2), glyphs);
            typography[li] = TypographyAt(program.Shots, li);
            var timeline = new TimedGlyph[text.Length];
            for (int gi = 0; gi < text.Length; gi++)
            {
                var timing = gi < source[li].Timeline.Length ? source[li].Timeline[gi] : new(text[gi], lyric.Start, lyric.End);
                timeline[gi] = new(text[gi], timing.Start, timing.End);
            }
            var spans = new WordSpan[words.Length];
            for (int wi = 0; wi < spans.Length; wi++)
                spans[wi] = new(words[wi].Start, words[wi].End, words[wi].Blank);
            decor[li] = new(timeline, byText[lyric.Text].Timeline, spans);
        }
        return new(atlas.Lines, lines, typography, new(Single(lead.Region.Cx * aspect), Single(lead.Region.Cy),
            Single(lead.Region.Width * aspect), Single(lead.Region.Height)), Point(lead.Decay.Strength, lead.Decay.Delay),
            width, height, Single(hero));
    }

    private static LyricInput ReadLyric(FoliaPreparedLine line)
    {
        string text = line.Source.Text;
        if (line.Glyphs.Length == 0)
            return new([], []);
        int[] offsets = StringInfo.ParseCombiningCharacters(text);
        int[] words = FoliaWordSegmentation.Boundaries(text);
        var segments = new SourceSegment[Math.Max(words.Length - 1, 0)];
        var timeline = new List<TimedGlyph>(offsets.Length);
        for (int i = 1; i < words.Length; i++)
        {
            int first = Array.BinarySearch(offsets, words[i - 1]), end = Array.BinarySearch(offsets, words[i]);
            first = Math.Min(first < 0 ? Math.Max(0, ~first - 1) : first, line.Glyphs.Length - 1);
            end = Math.Min(end < 0 ? ~end : end, line.Glyphs.Length);
            string segment = text[words[i - 1]..words[i]];
            for (int gi = first; gi < end; gi++)
            {
                int next = gi + 1 < offsets.Length ? offsets[gi + 1] : text.Length;
                timeline.Add(new(text[offsets[gi]..next], line.Glyphs[gi].Start, line.Glyphs[gi].End));
            }
            segments[i - 1] = new(segment, !string.IsNullOrWhiteSpace(segment) && !char.IsPunctuation(segment[0]));
        }
        return new(segments, timeline.ToArray());
    }

    private static SourceWord[] BuildWords(LyricInput source, Dictionary<string, LyricInput> byText)
    {
        var words = new List<SourceWord>(source.Segments.Length);
        int cursor = 0;
        foreach (var segment in source.Segments)
        {
            int length = byText.TryGetValue(segment.Text, out var fromLine) ? fromLine.Timeline.Length
                : StringInfo.ParseCombiningCharacters(segment.Text).Length;
            if (length == 0)
                continue;
            words.Add(new(segment.Text, cursor, cursor + length, !segment.WordLike));
            cursor += length;
        }
        return words.ToArray();
    }

    private static (double[] Scales, double[] Jags) StyleWords(SourceWord[] words, string seed)
    {
        var scales = new double[words.Length];
        var jags = new double[words.Length];
        int key = -1, longest = 0;
        for (int i = 0; i < words.Length; i++)
        {
            var word = words[i];
            int length = word.End - word.Start;
            bool minor = word.Blank || (length == 1 && word.Text.Length == 1 && "的了在把是我你他她它们和与也就都着过吗呢吧啊呀哦被让给从向到这那之而又很".Contains(word.Text[0]))
                || word.Text.ToLowerInvariant() is "a" or "an" or "the" or "of" or "to" or "in" or "on" or "at" or "me" or "my"
                    or "with" or "and" or "or" or "is" or "i" or "you" or "it" or "by" or "for";
            if (!minor && length >= longest)
            {
                key = i;
                longest = length;
            }
            scales[i] = word.Blank && FoliaLyricLayoutWords.Trim(word.Text).IsEmpty ? 1 : minor ? .62 : 0;
        }
        var scaleRng = FoliaLumiereShotPlanner.Random(seed + ":words");
        double maximum = double.NegativeInfinity;
        for (int i = 0; i < scales.Length; i++)
        {
            double jitter = scaleRng.Next();
            if (i == key && words.Length > 1)
                scales[i] = 1.45;
            else if (scales[i] == 0)
                scales[i] = .85 + jitter * .35;
            maximum = Math.Max(maximum, scales[i]);
        }
        var rng = FoliaLumiereShotPlanner.Random(seed + ":jags");
        for (int i = 0; i < jags.Length; i++)
        {
            double offset = (rng.Next() - .5) * 2;
            double scale = scales[i];
            jags[i] = scale == maximum && words.Length > 1 ? 0 : offset * (scale < .7 ? .32 : .2);
        }
        return (scales, jags);
    }

    private static Glyph PlanGlyph(double hero, double scale, bool upright, ref FoliaNativeStageText.Random rng)
    {
        double angle1 = rng.Next() * Math.PI * 2;
        double angle2 = angle1 + Math.PI * (rng.Next() < .5 ? .5 : 1.5) + (rng.Next() - .5) * .8;
        double mag1 = hero * (1.6 + rng.Next() * 3.2), mag2 = hero * (1 + rng.Next() * 2.6);
        double duration = .45 + rng.Next() * .4;
        double delay = rng.Next() * (1 - duration), spin = (rng.Next() - .5) * 2.4, wobble = rng.Next() * Math.PI * 2;
        double drift = -Math.PI / 2 + (rng.Next() - .5) * 2.2;
        double scatter = rng.Next() * Math.PI * 2, distance = .6 + rng.Next() * 1.4;
        var star = new Vector4(Single(-.15 + rng.Next() * .5), Single(-.62 + Math.Pow(rng.Next(), 1.4) * .9),
            Single((rng.Next() - .5) * .5), Single(.65 + rng.Next() * .7));
        var motion = new Vector4(Single(Math.Cos(drift)), Single(Math.Sin(drift)), Single(.6 + rng.Next() * .9), Single((rng.Next() - .5) * 2));
        return new(Point(Math.Cos(angle1) * mag1, Math.Sin(angle1) * mag1), Point(Math.Cos(angle2) * mag2, Math.Sin(angle2) * mag2),
            Single(delay), Single(duration), Single(spin), Single(scale), upright ? 0 : Single(Math.PI / 2), motion,
            Point(Math.Cos(scatter) * distance, Math.Sin(scatter) * distance), Single(rng.Next() * Math.PI * 2), star, Single(wobble));
    }

    private static Slot[] FreeSlots(string seed, double width, double height)
    {
        var rng = FoliaLumiereShotPlanner.Random(seed);
        var slots = new Slot[5];
        for (int side = -1; side <= 1; side += 2)
        {
            double angle = Math.PI * ((side < 0 ? 1.12 : .12) + rng.Next() * .76);
            double rx = width * (.24 + rng.Next() * .22), ry = height * (.3 + rng.Next() * .18);
            bool vertical = rng.Next() < .5;
            double scale = .5 + rng.Next() * .2;
            double rotation = (rng.Next() - .5) * (vertical ? .3 : .7);
            double x = Math.Cos(angle) * rx, y = Math.Sin(angle) * ry;
            slots[side + 2] = new(Single(x), Single(y), Single(scale), side < 0 ? .9f : .95f, vertical ? 1 : 0, Single(rotation), 0);
            slots[side * 2 + 2] = new(Single(x * 1.45), Single(y * 1.45), Single(scale * .85), 0, vertical ? 1 : 0, Single(rotation), 0);
        }
        return slots;
    }

    private static int TypographyAt(FoliaLumiereShotPlanner.Shot[] shots, int line)
    {
        var profile = shots[0].Profile;
        foreach (var shot in shots)
        {
            if (Array.IndexOf(shot.Lines, line) >= 0)
            {
                profile = shot.Profile;
                break;
            }
            if (shot.Lines.Length > 0 && shot.Lines[0] < line)
                profile = shot.Profile;
        }
        return profile.Typography switch { "vertical" => 1, "crossed" => 2, _ => 0 };
    }

    private static bool Upright(ReadOnlySpan<char> text)
    {
        foreach (char character in text)
            if (character is >= '\u2e80' and <= '\u9fff' or >= '\uac00' and <= '\ud7af' or >= '\uff00' and <= '\uffef')
                return true;
        return false;
    }

    private static float Single(double value) => FoliaPlanNumber.ToSingle(value);
    private static Vector2 Point(double x, double y) => new(Single(x), Single(y));
}
