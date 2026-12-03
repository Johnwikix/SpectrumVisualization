using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Timed handwriting placement from Folia Nebbia 6ee9404f (AGPL-3.0).</summary>
internal static partial class FoliaNebbiaLayout
{
    internal readonly record struct Position(float X, float Y, float Size, float Rotation, double Start, string? Icon);

    private readonly record struct Character(string Text, double Start, double Duration, double Advance, int Strokes);
    private enum Role { Hero, Semi, Support, Particle }
    private readonly record struct Word(List<int> Indices, double Scale, bool Cjk);
    private sealed record Block(Role Role, List<Word> Words)
    {
        internal bool Strong => Role is Role.Hero or Role.Semi;
        internal int Length { get; set; }
    }
    private readonly record struct Rect(double Left, double Top, double Right, double Bottom)
    {
        internal double Width => Right - Left;
        internal double Height => Bottom - Top;
        internal static Rect Centered(double x, double y, double width, double height) =>
            new(x - width / 2, y - height / 2, x + width / 2, y + height / 2);
    }
    private readonly record struct Fitted(Form Form, Rect Bounds, Rect Box, double Size, double X, double Y, Composition Name, double Score);
    private readonly record struct Occupied(Rect Box, double Fog, double Until, double Linger);

    private static readonly string[] Doodles = ["Heart", "Star", "Moon", "Music", "Flower", "Sparkles", "CloudRain", "Umbrella", "Smile", "Leaf"];

    internal static Position[][] Create(FoliaPreparedLine[] lines, ReadOnlySpan<char> songSeed, float width, float height, float scale,
        IReadOnlyDictionary<string, FoliaGlyph> advances, IReadOnlyDictionary<string, int> strokes, CancellationToken token)
    {
        double w = FoliaPlanNumber.FromSingle(width), h = FoliaPlanNumber.FromSingle(height), fontScale = FoliaPlanNumber.FromSingle(scale);
        double marginX = w * .05, marginY = h * .07;
        double min = Math.Max(26, h * .065) * fontScale, max = h * .14 * fontScale;
        uint baseSeed = FoliaShotTimeline.Seed(songSeed);
        var result = new Position[lines.Length][];
        var placed = new List<Occupied>(lines.Length);
        var busy = new List<FoliaNebbiaPlacement.Bounds>();
        Span<Composition> recent = stackalloc Composition[3];
        ReadOnlySpan<int> blockCounts = [5, 7];
        ReadOnlySpan<double> repetition = [18, 9, 4];
        int recentCount = 0;
        double previousX = double.NaN, previousY = double.NaN;
        for (int i = 0; i < lines.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            FoliaLine line = lines[i].Source;
            double end = Math.Max(line.Start, FoliaNativeStageText.RenderEnd(line));
            var timeline = FoliaNativeStageText.Timeline(line, token);
            var chars = new List<Character>(timeline.Length + 2);
            foreach (var glyph in timeline)
            {
                string text = ToCharacter(glyph.Text);
                strokes.TryGetValue(text, out int strokeCount);
                chars.Add(new(text, glyph.Start, Math.Max(0, glyph.End - glyph.Start), Advance(text, advances), strokeCount));
            }
            var words = GroupWords(lines[i], timeline, CollectionsMarshal.AsSpan(chars));
            AppendDoodle(chars, words, unchecked(baseSeed + (uint)(i + 1) * 977 + 31));
            Span<Character> characters = CollectionsMarshal.AsSpan(chars);
            var positions = new Position[chars.Count];
            result[i] = positions;
            if (words.Count == 0)
            {
                for (int k = 0; k < positions.Length; k++)
                    positions[k] = ToPosition(characters[k], k >= timeline.Length, w / 2, h / 2, min, 0);
                continue;
            }
            MergeWords(characters, words);
            Role[] roles = AssignRoles(characters, words);
            int visible = 0;
            uint seed = 2166136261;
            foreach (var glyph in characters)
            {
                if (!FoliaLyricLayoutWords.Trim(glyph.Text).IsEmpty) visible++;
                foreach (char c in glyph.Text) seed = unchecked((seed ^ c) * 16777619);
            }
            var rng = new FoliaNativeStageText.Random(unchecked(seed + (uint)i * 7919));
            bool fast = visible > 0 && (end - line.Start) / visible < .22;
            UpdateBusy(placed, line.Start, busy);
            Fitted? best = null;
            foreach (int maxBlocks in blockCounts)
            {
                Block[] blocks = MakeBlocks(characters, words, roles, fast, maxBlocks);
                int hero = 0;
                for (int b = 0; b < blocks.Length; b++)
                    if (blocks[b].Role == Role.Hero) { hero = b; break; }
                var measures = MeasureAll(blocks, characters, hero);
                for (var name = Composition.Ribbon; name <= Composition.Orbit; name++)
                {
                    token.ThrowIfCancellationRequested();
                    Form? form = Compose(name, measures, token);
                    if (form == null || form.Glyphs.Count == 0) continue;
                    Rect bounds = BoundsOf(form.Glyphs);
                    bool simple = name <= Composition.Lines3;
                    double maxHeight = h * (name == Composition.Ribbon ? .28 : .5);
                    double maxWidth = (w - marginX * 2) * (simple ? .94 : .68);
                    double fit = Math.Min(Math.Min(maxWidth / bounds.Width, maxHeight / bounds.Height), max);
                    if (fit < min * .75) continue;

                    double penalty = 0;
                    for (int previous = recentCount - 1; previous >= 0; previous--)
                        if (recent[previous] == name) { penalty = repetition[recentCount - 1 - previous]; break; }
                    var chosen = FoliaNebbiaPlacement.Find(CollectionsMarshal.AsSpan(busy), fit, min, w, h, marginX, marginY,
                        bounds.Width, bounds.Height, Bias(name), form.Turned * (fast ? 10 : 4),
                        fast && !simple ? 6 : 0, maxBlocks == 7 && blocks.Length <= 5 ? 100 : 0, penalty, previousX, previousY,
                        ref rng);
                    if (best == null || chosen.Score < best.Value.Score)
                    {
                        var box = Rect.Centered(chosen.X, chosen.Y, bounds.Width * chosen.Size, bounds.Height * chosen.Size);
                        best = new(form, bounds, box, chosen.Size, chosen.X, chosen.Y, name, chosen.Score);
                    }
                }
            }
            var selected = best ?? FitOverflow(characters, words, roles, w, h, marginX, marginY, min, max, token);
            double next = i + 1 < lines.Length ? lines[i + 1].Source.Start : double.PositiveInfinity;
            double fog = Math.Min(next, end + 6) + 1.2;
            double fourth = i + 3 < lines.Length ? lines[i + 3].Source.Start : double.PositiveInfinity;
            double linger = Math.Max(fog, Math.Min(fog + 16, fourth + 1.2));
            placed.Add(new(selected.Box, fog, fog + 4, Math.Max(fog + 4, linger + 4)));
            if (recentCount == recent.Length)
            {
                recent[1..].CopyTo(recent);
                recentCount--;
            }
            recent[recentCount++] = selected.Name;
            previousX = selected.X;
            previousY = selected.Y;
            PlaceGlyphs(characters, timeline.Length, selected, positions, ref rng);
        }
        token.ThrowIfCancellationRequested();
        return result;
    }

    private static double Bias(Composition name) => name switch
    {
        Composition.Ribbon => 12,
        Composition.Lines2 => 10,
        Composition.Lines3 => 14,
        Composition.Cross => 0,
        Composition.Pillar or Composition.Header => 1,
        Composition.Columns => 2,
        _ => 4,
    };

    private static void UpdateBusy(List<Occupied> placed, double start, List<FoliaNebbiaPlacement.Bounds> busy)
    {
        busy.Clear();
        foreach (var past in placed)
        {
            if (past.Linger <= start - .3) continue;
            double weight = past.Until <= start - .3 ? .03 : start <= past.Fog ? 1
                : .6 + .4 * Math.Clamp((past.Until - start) / Math.Max(.001, past.Until - past.Fog), 0, 1);
            busy.Add(new(past.Box.Left, past.Box.Top, past.Box.Right, past.Box.Bottom, weight));
        }
    }

    private static Rect BoundsOf(List<LayoutGlyph> glyphs)
    {
        double left = double.PositiveInfinity, top = double.PositiveInfinity;
        double right = double.NegativeInfinity, bottom = double.NegativeInfinity;
        foreach (var glyph in glyphs)
        {
            left = Math.Min(left, glyph.X - glyph.Size / 2);
            top = Math.Min(top, glyph.Y - glyph.Size / 2);
            right = Math.Max(right, glyph.X + glyph.Size / 2);
            bottom = Math.Max(bottom, glyph.Y + glyph.Size / 2);
        }
        return new(left, top, right, bottom);
    }

    private static Fitted FitOverflow(ReadOnlySpan<Character> chars, List<List<int>> words, ReadOnlySpan<Role> roles,
        double width, double height, double marginX, double marginY, double min, double max, CancellationToken token)
    {
        var measures = MeasureAll(MakeBlocks(chars, words, roles, true, 9), chars, 0);
        var form = Compose(Composition.Lines3, measures, token) ?? Compose(Composition.Lines2, measures, token)
            ?? Compose(Composition.Ribbon, measures, token)!;
        Rect bounds = BoundsOf(form.Glyphs);
        double size = Fit(bounds);
        if (size < min * .75)
        {
            var wrapped = WrapRows(measures, chars, (width - marginX * 2) / (min * .75));
            var wrappedBounds = BoundsOf(wrapped.Glyphs);
            double wrappedSize = Fit(wrappedBounds);
            if (wrappedSize > size)
            {
                form = wrapped;
                bounds = wrappedBounds;
                size = wrappedSize;
            }
        }
        double x = width / 2, y = height / 2;
        return new(form, bounds, Rect.Centered(x, y, bounds.Width * size, bounds.Height * size), size, x, y, Composition.Lines3, 0);

        double Fit(Rect box) => Math.Min(Math.Min(max, (width - marginX * 2) / box.Width), (height - marginY * 2) / box.Height);
    }

    private static void PlaceGlyphs(ReadOnlySpan<Character> chars, int originals, Fitted fit, Span<Position> output,
        ref FoliaNativeStageText.Random random)
    {
        var byIndex = new LayoutGlyph?[chars.Length];
        foreach (var glyph in fit.Form.Glyphs) byIndex[glyph.Index] = glyph;
        const double jitter = .6;
        double tilt = (random.Next() - .5) * .04 * jitter;
        double lastX = fit.X, lastY = fit.Y, lastSize = fit.Size;
        for (int i = 0; i < chars.Length; i++)
        {
            double rotation = 0;
            if (byIndex[i] is { } glyph)
            {
                double x = fit.X + (glyph.X - (fit.Bounds.Left + fit.Bounds.Right) / 2) * fit.Size;
                double y = fit.Y + (glyph.Y - (fit.Bounds.Top + fit.Bounds.Bottom) / 2) * fit.Size;
                lastSize = glyph.Size * fit.Size * (1 + (random.Next() - .5) * .08 * jitter);
                lastX = x + (random.Next() - .5) * fit.Size * .04 * jitter;
                lastY = y + (x - fit.X) * tilt + (random.Next() - .5) * fit.Size * .05 * jitter;
                rotation = glyph.Rotation + (random.Next() - .5) * .08 * jitter + tilt;
            }
            output[i] = ToPosition(chars[i], i >= originals, lastX, lastY, lastSize, rotation);
        }
    }

    private static Position ToPosition(Character ch, bool appended, double x, double y, double size, double rotation)
    {
        bool icon = IsIcon(ch.Text);
        string? doodle = appended && icon ? ch.Text[5..] : null;
        bool wide = icon;
        foreach (char c in ch.Text)
            if (c is >= '\u2e80' and <= '\uffef') { wide = true; break; }
        return new(FoliaPlanNumber.ToSingle(x), FoliaPlanNumber.ToSingle(y),
            FoliaPlanNumber.ToSingle(size * (wide ? 1 : 1.15)), FoliaPlanNumber.ToSingle(rotation), ch.Start, doodle);
    }

    private static void AppendDoodle(List<Character> chars, List<List<int>> words, uint seed)
    {
        if (chars.Count == 0) return;
        foreach (var ch in chars)
            if (IsIcon(ch.Text)) return;
        var random = new FoliaNativeStageText.Random(seed);
        if (random.Next() >= .3) return;
        double at = chars[^1].Start + chars[^1].Duration;
        chars.Add(new(" ", at, 0, .32, 0));
        chars.Add(new("icon:" + Doodles[(int)(random.Next() * Doodles.Length)], at + .08, 1.1, 1.1, 0));
        words.Add([chars.Count - 1]);
    }

    private static List<List<int>> GroupWords(FoliaPreparedLine line, FoliaNativeStageText.Grapheme[] timeline, ReadOnlySpan<Character> chars)
    {
        var words = new List<List<int>>();
        if (line.Glyphs.Length == 0 || timeline.Length == 0) return words;
        string text = line.Source.Text;
        int[] offsets = StringInfo.ParseCombiningCharacters(text);
        int[] boundaries = FoliaWordSegmentation.Boundaries(text);
        for (int i = 1; i < boundaries.Length; i++)
        {
            int start = boundaries[i - 1], end = boundaries[i];
            if (FoliaLyricLayoutWords.Trim(text.AsSpan(start, end - start)).IsEmpty) continue;
            int first = Array.BinarySearch(offsets, start);
            if (first < 0) first = ~first - 1;
            int last = Array.BinarySearch(offsets, end - 1);
            if (last < 0) last = ~last - 1;
            List<int>? run = null;
            for (int k = first; k <= last; k++)
            {
                string ch = chars[k].Text;
                if (FoliaLyricLayoutWords.Trim(ch).IsEmpty) continue;
                if (IsIcon(ch))
                {
                    if (run != null) words.Add(run);
                    words.Add([k]);
                    run = null;
                }
                else
                {
                    (run ??= []).Add(k);
                }
            }
            if (run != null) words.Add(run);
        }
        return words;
    }

    private static void MergeWords(ReadOnlySpan<Character> chars, List<List<int>> words)
    {
        int count = 1;
        for (int i = 1; i < words.Count; i++)
        {
            var current = words[i];
            var last = words[count - 1];
            bool punctuation = true;
            foreach (int index in current) punctuation &= IsPunctuation(chars[index].Text);
            if (punctuation || (current[0] == last[^1] + 1 && IsKatakana(current, chars) && IsKatakana(last, chars)))
                last.AddRange(current);
            else
                words[count++] = current;
        }
        words.RemoveRange(count, words.Count - count);
    }

    private static bool IsKatakana(List<int> word, ReadOnlySpan<Character> chars)
    {
        foreach (int index in word)
        {
            string text = chars[index].Text;
            if (text.Length != 1 || text[0] is < '\u30a0' or > '\u30ff') return false;
        }
        return true;
    }

    private static Role[] AssignRoles(ReadOnlySpan<Character> chars, List<List<int>> words)
    {
        var scores = new double[words.Count];
        int hero = 0, semi = -1;
        for (int i = 0; i < words.Count; i++)
        {
            var word = words[i];
            int length = 0;
            foreach (int index in word)
                if (!FoliaLyricLayoutWords.Trim(chars[index].Text).IsEmpty) length++;
            Character last = chars[word[^1]];
            scores[i] = Math.Min(length, 8) * 14 + Math.Clamp(last.Start + last.Duration - chars[word[0]].Start, 0, 2.5) * 18;
            if (scores[i] > scores[hero]) hero = i;
        }
        if (words.Count >= 4)
        {
            for (int i = 0; i < words.Count; i++)
                if (Math.Abs(i - hero) >= 2 && words[i].Count >= 2 && scores[i] >= scores[hero] * .35 &&
                    (semi < 0 || scores[i] > scores[semi]))
                    semi = i;
        }
        var roles = new Role[words.Count];
        for (int i = 0; i < words.Count; i++)
        {
            var word = words[i];
            string text = chars[word[0]].Text;
            bool particle = word.Count == 1 && text.Length == 1 && "的了着过吗呢吧啊呀嘛之与和是也都就还又被把给のがをにはへとでやもねよなかしてたっ".Contains(text[0]);
            roles[i] = (i == hero && words.Count > 1) ? Role.Hero : i == semi ? Role.Semi : particle ? Role.Particle : Role.Support;
        }
        return roles;
    }

    private static Block[] MakeBlocks(ReadOnlySpan<Character> chars, List<List<int>> words, ReadOnlySpan<Role> roles, bool fast, int maximum)
    {
        var blocks = new List<Block>(words.Count);
        for (int i = 0; i < words.Count; i++)
        {
            Role role = roles[i];
            var indices = words[i];
            bool cjk = true;
            foreach (int index in indices)
                if (!IsCjk(chars[index].Text) && !IsPunctuation(chars[index].Text)) { cjk = false; break; }
            double scale = role switch { Role.Hero => fast ? 1.55 : 2, Role.Semi => fast ? 1.18 : 1.35, Role.Particle => fast ? .85 : .78, _ => 1 };
            var word = new Word(indices, scale, cjk);
            if (role == Role.Particle && blocks.Count > 0 && !blocks[^1].Strong)
            {
                blocks[^1].Words.Add(word);
                blocks[^1].Length += indices.Count;
            }
            else
            {
                blocks.Add(new(role, [word]) { Length = indices.Count });
            }
        }
        while (blocks.Count > maximum)
        {
            int first = -1, shortest = int.MaxValue;
            for (int i = 0; i < blocks.Count - 1; i++)
            {
                Block a = blocks[i], b = blocks[i + 1];
                if (a.Strong || b.Strong || a.Length + b.Length >= shortest) continue;
                first = i;
                shortest = a.Length + b.Length;
            }
            if (first < 0) break;
            Block prior = blocks[first];
            prior.Words.AddRange(blocks[first + 1].Words);
            blocks[first] = new(Role.Support, prior.Words) { Length = shortest };
            blocks.RemoveAt(first + 1);
        }
        return blocks.ToArray();
    }

    private static bool IsIcon(ReadOnlySpan<char> ch) => ch.StartsWith("icon:", StringComparison.Ordinal);
    private static bool IsPunctuation(ReadOnlySpan<char> ch) => ch.Length == 1 && "，。、！？!?,.・…".Contains(ch[0]);
    private static bool IsVerticalTurn(ReadOnlySpan<char> ch) => ch.Length == 1 && "ー—～〜…-".Contains(ch[0]);

    private static bool IsCjk(ReadOnlySpan<char> ch)
    {
        // 基线正则按 UTF-16 单元匹配。豈到﫿这一段的起点是 U+8C48，也覆盖代理项。
        foreach (char c in ch)
            if (c is >= '\u3040' and <= '\u30ff' or >= '\u3400' and <= '\ufaff') return true;
        return false;
    }

    private static double Advance(string text, IReadOnlyDictionary<string, FoliaGlyph> advances)
    {
        if (IsIcon(text)) return 1.1;
        if (text == " ") return .32;
        if (text.AsSpan().IndexOfAny("，。、・．") >= 0) return .5;
        foreach (char c in text)
            if (c is >= '\u3000' and <= '\u9fff' or >= '\uff00' and <= '\uffef') return 1;
        if (!IsCjk(text) && advances.TryGetValue(text, out var glyph) && float.IsFinite(glyph.Advance) && glyph.Advance > 0)
            return Math.Max(.3, .9 * FoliaPlanNumber.FromSingle(glyph.Advance) + .075);
        if (text.AsSpan().IndexOfAny("il.,'!|:;") >= 0) return .3;
        if (text.AsSpan().IndexOfAny("mwMW") >= 0) return .72;
        return .5;
    }

    private static string ToCharacter(string grapheme)
    {
        string bare = grapheme.AsSpan().IndexOfAny('\ufe0f', '\u200d') < 0 ? grapheme
            : grapheme.Replace("\ufe0f", "", StringComparison.Ordinal).Replace("\u200d", "", StringComparison.Ordinal);
        return bare switch
        {
            "❤" or "♥" or "💗" => "icon:Heart",
            "⭐" or "★" or "☆" => "icon:Star",
            "🌙" => "icon:Moon",
            "☀" or "🌞" => "icon:Sun",
            "🎵" or "🎶" => "icon:Music",
            "♪" => "icon:Music2",
            "🌸" => "icon:Flower",
            "✿" or "🌷" => "icon:Flower2",
            "✨" => "icon:Sparkles",
            "☁" => "icon:Cloud",
            "🌧" => "icon:CloudRain",
            "☂" or "☔" => "icon:Umbrella",
            "🐱" => "icon:Cat",
            "😊" or "🙂" => "icon:Smile",
            "❄" => "icon:Snowflake",
            "🍃" or "🌿" => "icon:Leaf",
            "🪶" => "icon:Feather",
            _ => bare,
        };
    }
}
