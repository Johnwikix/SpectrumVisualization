using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Hanabi lyric slices, word emphasis and glyph timing (Folia 6ee9404f, AGPL-3.0).</summary>
internal static partial class FoliaHanabiTextLayout
{
    internal readonly record struct Glyph(double X, double Y, double Size, double Rotation, double BoxWidth, double BoxHeight,
        int Word, int Row, double Enter, double EntryDuration, double Exit, double Gone, int Ink, int Sung, int Flash, int Back,
        int Outline, int Shadow, int Block);
    internal sealed record Plan(FoliaHanabiBounds Bounds, Glyph?[] Glyphs);
    private readonly record struct TextWord(string Text, int Start, int End, bool Blank, bool Space, double Scale = 1);
    private readonly record struct InputGlyph(string Text, double Advance, bool Blank, bool Upright, int Word);

    internal static Plan Create(FoliaPreparedLine line, int from, int to, FoliaHanabiProfile profile, in FoliaHanabiColorPalette palette,
        double width, double height, double fontScale, string seed, double enterAt, double deadline, double exitAt, double exitDuration,
        IReadOnlyDictionary<string, FoliaGlyph> advances, CancellationToken token)
    {
        string text = line.Source.Text;
        string[] chars = FoliaNativeStageText.Split(text[from..to]);
        var words = Words(line, chars, from, to, token);
        var spec = profile.Text;
        ScaleWords(words, spec.Emphasis, seed);
        var glyphWord = new int[chars.Length];
        for (int i = 0; i < words.Length; i++)
            glyphWord.AsSpan(words[i].Start, words[i].End - words[i].Start).Fill(i);
        var inputs = new InputGlyph[chars.Length];
        bool vertical = spec.Layout is "vertical" or "vertical-split";
        for (int i = 0; i < inputs.Length; i++)
        {
            var glyph = chars[i];
            double advance = advances.TryGetValue(glyph, out var metric) ? FoliaPlanNumber.FromSingle(metric.Advance) : .6;
            inputs[i] = new(glyph, advance, FoliaLyricLayoutWords.Trim(glyph).IsEmpty,
                vertical && FoliaWordSegmentation.ContainsEastAsianScript(glyph), glyphWord[i]);
        }

        double unit = Math.Min(width, height);
        var geometry = new Arrangement(inputs, words, spec, profile.Region.Width * width,
            profile.Region.Height * height, spec.HeroSize * unit * fontScale, seed, token);
        FoliaHanabiBounds bounds = geometry.Arrange();
        var result = new Glyph?[chars.Length];
        int count = 0;
        foreach (var input in inputs)
            if (!input.Blank) count++;
        double[] ranks = Ranks(spec.Enter, count, seed + ":text");
        double[] exitRanks = spec.Exit is "scatter" or "dissolve" ? Ranks("scramble", count, seed + ":exit-order") : [];
        var (entryStep, duration) = EntryDuration(spec.Enter, ranks, enterAt, spec.Stagger, deadline);
        double maxExitRank = Math.Max(0, count - 1), exitTotal = Math.Max(.001, exitDuration);
        double exitStep = maxExitRank > 0 ? Math.Min(.05, exitTotal * .4 / maxExitRank) : 0;
        double exitTime = exitTotal - exitStep * maxExitRank;
        int first = palette.Blocks.Length > 0 ? palette.Blocks[0] : palette.Accent;
        int offset = GraphemeCount(text.AsSpan(0, from));
        bool onPaper = spec.Block is "none" or "outline" or "marker";
        int underlay = FoliaHanabiColor.Backdrop(palette);
        int visible = 0;
        for (int i = 0; i < result.Length; i++)
        {
            if ((i & 63) == 0) token.ThrowIfCancellationRequested();
            if (inputs[i].Blank) continue;
            ref readonly var glyph = ref geometry.Work[i];
            int word = inputs[i].Word;
            int slot = spec.Block switch { "band" => glyph.Row, "tile" or "circle" or "stair" or "marker" => i, _ => word };
            int block = palette.Blocks.Length > 0 ? palette.Blocks[slot % palette.Blocks.Length] : first;
            Vector3? keyword = offset + i < line.Glyphs.Length ? line.Glyphs[offset + i].ActiveColor : null;
            var (ink, sung, flash, back) = FoliaHanabiColor.Glyph(palette,
                keyword is { } color ? FoliaHanabiColor.Pack(color) : onPaper ? palette.Paper : palette.Ink, onPaper ? underlay : block);
            int outline = ink == palette.Paper || block == palette.Paper ? first : palette.Paper;
            int shadow = !onPaper ? FoliaHanabiColor.Mix(block, 0, .42)
                : spec.Outline && outline == first ? (palette.Blocks.Length > 1 ? palette.Blocks[1] : FoliaHanabiColor.Mix(first, 0, .45)) : first;
            double enter = enterAt + ranks[visible] * entryStep;
            double exit = exitAt + (exitRanks.Length == 0 ? visible : exitRanks[visible]) * exitStep;
            result[i] = new(glyph.X, glyph.Y, glyph.Size, glyph.Rotation, glyph.BoxWidth, glyph.BoxHeight, word, glyph.Row,
                enter, duration, exit, exit + exitTime, ink, sung, flash, back, outline, shadow, block);
            visible++;
        }
        return new(bounds, result);
    }

    private static TextWord[] Words(FoliaPreparedLine line, string[] chars, int start, int end, CancellationToken token)
    {
        string text = line.Source.Text;
        int[] boundaries = line.Glyphs.Length == 0 ? [] : FoliaWordSegmentation.Boundaries(text);
        var words = new List<TextWord>();
        int cursor = 0;
        for (int i = 1; i < boundaries.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            int from = Math.Max(start, boundaries[i - 1]), to = Math.Min(end, boundaries[i]);
            if (from >= to) continue;
            string part = text[from..to];
            int count = GraphemeCount(part);
            var source = text.AsSpan(boundaries[i - 1], boundaries[i] - boundaries[i - 1]);
            bool space = FoliaLyricLayoutWords.Trim(part).IsEmpty;
            bool wordLike = !source.IsWhiteSpace() && !char.IsPunctuation(source[0]);
            words.Add(new(part, cursor, cursor + count, space || !wordLike, space));
            cursor += count;
        }
        if (cursor == chars.Length) return words.ToArray();
        var fallback = new TextWord[chars.Length];
        for (int i = 0; i < fallback.Length; i++)
            fallback[i] = new(chars[i], i, i + 1, !HasLetterOrNumber(chars[i]), FoliaLyricLayoutWords.Trim(chars[i]).IsEmpty);
        return fallback;
    }

    private static bool HasLetterOrNumber(ReadOnlySpan<char> text)
    {
        foreach (Rune rune in text.EnumerateRunes())
            if (Rune.IsLetter(rune) || Rune.IsNumber(rune)) return true;
        return false;
    }

    private static int GraphemeCount(ReadOnlySpan<char> text)
    {
        int count = 0;
        while (!text.IsEmpty)
        {
            text = text[StringInfo.GetNextTextElementLength(text)..];
            count++;
        }
        return count;
    }

    private static void ScaleWords(Span<TextWord> words, double emphasis, string seed)
    {
        var rng = new FoliaNativeStageText.Random(FoliaShotTimeline.Seed(seed + ":word-scale"));
        double e = Math.Clamp(emphasis, 0, 1);
        int key = -1, longest = 0, solid = 0;
        for (int i = 0; i < words.Length; i++)
        {
            ref readonly var word = ref words[i];
            if (!word.Blank) solid++;
            if (Minor(word)) continue;
            int length = GraphemeCount(word.Text);
            if (length >= longest)
            {
                key = i;
                longest = length;
            }
        }
        for (int i = 0; i < words.Length; i++)
        {
            ref var word = ref words[i];
            double jitter = rng.Next();
            double scale = word.Space ? 1 : word.Blank ? 1 - .2 * e : solid <= 1 ? 1
                : i == key ? 1 + .8 * e : Minor(word) ? Math.Max(.6, 1 - .32 * e) : 1 + (jitter - .5) * .45 * e;
            word = word with { Scale = scale };
        }

        static bool Minor(TextWord word)
        {
            const string particles = "的了在把是我你他她它们和与也就都着过吗呢吧啊呀哦被让给从向到这那之而又很のはがをにでともへやねよかな";
            if (word.Blank || (word.Text.Length == 1 && particles.Contains(word.Text[0]))) return true;
            return word.Text.ToLowerInvariant() is "a" or "an" or "the" or "of" or "to" or "in" or "on" or "at" or "me" or "my"
                or "with" or "and" or "or" or "is" or "i" or "you" or "it" or "by" or "for";
        }
    }

    private static double[] Ranks(string effect, int count, string seed)
    {
        var result = new double[count];
        if (effect is "scramble" or "glitch")
        {
            var order = new int[count];
            for (int i = 0; i < count; i++) order[i] = i;
            var rng = new FoliaNativeStageText.Random(FoliaShotTimeline.Seed(seed));
            for (int i = count - 1; i > 0; i--)
            {
                int j = (int)(rng.Next() * (i + 1));
                (order[i], order[j]) = (order[j], order[i]);
            }
            for (int i = 0; i < count; i++) result[order[i]] = i;
        }
        else
        {
            double middle = (count - 1) / 2d;
            bool radial = effect is "zoom" or "burst";
            for (int i = 0; i < count; i++) result[i] = radial ? Math.Abs(i - middle) : i;
        }
        return result;
    }

    private static (double Step, double Duration) EntryDuration(string effect, ReadOnlySpan<double> ranks,
        double enter, double stagger, double deadline)
    {
        double maxRank = 0;
        foreach (double rank in ranks) maxRank = Math.Max(maxRank, rank);
        double step = Math.Max(0, stagger) * (effect switch { "burst" => .35, "zoom" => .6, "stamp" => 1.35, _ => 1 });
        double duration = effect switch
        {
            "pop" => .45, "drop" or "spin" => .62, "rise" or "glitch" or "zoom" => .6,
            "wipe" => .42, "type" => .12, "scramble" or "wave" or "burst" => .75,
            "stretch" or "flip" => .55, "elastic" or "spiral" => .85, "split" or "stamp" => .5,
            _ => double.NaN,
        };
        double available = deadline - enter;
        if (step * maxRank + duration > available)
        {
            step = maxRank > 0 ? Math.Max(0, Math.Min(step, (available - duration) / maxRank)) : 0;
            if (step * maxRank + duration > available)
            {
                double ratio = Math.Max(0, available) / (step * maxRank + duration);
                step *= ratio;
                duration = Math.Max(.1, duration * ratio);
                if (step * maxRank + duration > available) step = maxRank > 0 ? Math.Max(0, (available - duration) / maxRank) : 0;
            }
        }
        return (step, duration);
    }
}
