using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Metaphor lyric and interlude cues from Folia 6ee9404f (AGPL-3.0).</summary>
internal static class FoliaMetaphorProgram
{
    internal enum Camera { Wide, Close, Follow, Macro, Dutch, Void, Pullback, Pushin }
    internal enum Composition { Block, Justify, Stair, Hero, Column, Scatter }
    internal enum Transition { Cut, Flood, Smash }

    internal readonly record struct Shot(double Start, double End, Camera Kind, double Roll, double OffsetX, double OffsetY,
        bool Invert, double ScreenAngle, double Seed);
    internal sealed record Cue(int LineIndex, double Start, double End, double SingStart, double SingEnd, Composition Layout,
        Shot[] Shots, Transition Transition, string Text, double Loop);

    internal const double Tail = 2;
    private const double Preroll = .6, InterludeMin = 2.4, MinimumShot = .6;

    internal static Cue[] Create(FoliaPreparedLine[] lines, string seed, string title, double songDuration, CancellationToken token)
    {
        string name = "metaphor:" + seed;
        var director = new Director(FoliaShotTimeline.Seed(name));
        var compose = new FoliaNativeStageText.Random(FoliaShotTimeline.Seed(name + ":compose"));
        var transition = new FoliaNativeStageText.Random(FoliaShotTimeline.Seed(name + ":transition"));
        var split = new FoliaNativeStageText.Random(FoliaShotTimeline.Seed(name + ":split"));
        var cues = new List<Cue>();
        List<int> sung = SungLines(lines, token);
        string titleText = FoliaLyricLayoutWords.Trim(title).ToString();
        if (sung.Count == 0)
        {
            AddInterlude(0, double.PositiveInfinity, titleText);
            return cues.ToArray();
        }

        double cursor = 0;
        Composition? previous = null;
        for (int i = 0; i < sung.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            int index = sung[i];
            var line = lines[index].Source;
            double begin = Math.Max(cursor, line.Start - Preroll);
            if (begin - cursor >= InterludeMin || (i == 0 && begin - cursor >= 1.2))
            {
                AddInterlude(cursor, begin, i == 0 ? titleText : "");
                cursor = begin;
            }
            double start = cursor;
            if (start > songDuration)
                break;
            double singEnd = double.IsFinite(line.End) ? Math.Max(line.End, line.Start + .2) : line.Start + .2;
            double hold = singEnd + Tail;
            double next = i + 1 < sung.Count ? lines[sung[i + 1]].Source.Start - Preroll : double.PositiveInfinity;
            double end = next - hold >= InterludeMin ? hold : Math.Max(next, start);
            if (end - start < .15) continue;

            Transition cut = cues.Count == 0 ? Transition.Cut : PickTransition(line.IsChorus && !director.Chorus, ref transition);
            director.Chorus = line.IsChorus;
            Composition layout = PickComposition(line.Text, previous, ref compose);
            previous = layout;
            cues.Add(new(index, start, end, line.Start, singEnd, layout, director.LineShots(start, end, cut, line.Words),
                cut, "", 0));
            cursor = end;
        }
        AddInterlude(cursor, double.PositiveInfinity, "");
        return cues.ToArray();

        void AddInterlude(double start, double end, string text)
        {
            bool endless = !double.IsFinite(end);
            double stop = endless ? start + 720 : end;
            double length = stop - start;
            int count = length > 36 ? Round(length / 24) : 1;
            double from = start;
            for (int i = 1; i <= count && from <= songDuration; i++)
            {
                token.ThrowIfCancellationRequested();
                double to = i == count ? stop : start + length * i / count + (split.Next() - .5) * 6;
                AddInterludeCue(from, to, i == 1 ? text : "", 0);
                from = to;
            }
            if (endless && stop <= songDuration)
                AddInterludeCue(stop, double.PositiveInfinity, "", 48);
        }

        void AddInterludeCue(double start, double end, string text, double loop)
        {
            director.Chorus = false;
            Shot[] shots = director.InterludeShots(start, loop > 0 ? start + loop : end, token);
            Transition cut = cues.Count == 0 ? Transition.Cut : PickTransition(false, ref transition);
            cues.Add(new(-1, start, end, start, end, Composition.Block, shots, cut, text, loop));
        }
    }

    private static List<int> SungLines(FoliaPreparedLine[] lines, CancellationToken token)
    {
        var ordered = new List<int>(lines.Length);
        for (int i = 0; i < lines.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var line = lines[i].Source;
            if (double.IsFinite(line.Start) && HasLyric(line.Text)) ordered.Add(i);
        }
        ordered.Sort((a, b) =>
        {
            int compare = lines[a].Source.Start.CompareTo(lines[b].Source.Start);
            return compare == 0 ? a.CompareTo(b) : compare;
        });
        int count = 0;
        foreach (int index in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ordered))
        {
            if (count == 0 || lines[index].Source.Start - lines[ordered[count - 1]].Source.Start >= .3)
                ordered[count++] = index;
        }
        ordered.RemoveRange(count, ordered.Count - count);
        return ordered;
    }

    private static bool HasLyric(ReadOnlySpan<char> text)
    {
        foreach (Rune unit in text.EnumerateRunes())
            if (Rune.IsLetter(unit) || Rune.IsNumber(unit))
                return true;
        return false;
    }

    private static Composition PickComposition(ReadOnlySpan<char> text, Composition? previous, ref FoliaNativeStageText.Random random)
    {
        int asian = 0, words = 0;
        bool inWord = false;
        var compact = new StringBuilder(text.Length);
        foreach (char unit in text)
        {
            if (FoliaLyricLayoutWords.IsWhitespace(unit))
            {
                inWord = false;
                continue;
            }
            if (!inWord) words++;
            inWord = true;
            compact.Append(unit);
        }
        // Jint 4.17's Array.from(string) walks text elements, including variation selectors.
        string visible = compact.ToString();
        int[] offsets = StringInfo.ParseCombiningCharacters(visible);
        int characters = offsets.Length;
        for (int i = 0; i < characters; i++)
        {
            int end = i + 1 < characters ? offsets[i + 1] : visible.Length;
            foreach (char unit in visible.AsSpan(offsets[i], end - offsets[i]))
            {
                if (unit is >= '\u3040' and <= '\u30ff' or >= '\u3400' and <= '\u9fff' or >= '\uac00' and <= '\ud7af' or >= '\uff66' and <= '\uff9f')
                {
                    asian++;
                    break;
                }
            }
        }
        double cjk = (double)asian / Math.Max(1, characters);
        double wordCount = cjk > .5 ? characters / 2d : Math.Max(1, words);
        return Pick<Composition>([(Composition.Block, 2), (Composition.Justify, wordCount >= 3 ? 3 : 0),
            (Composition.Stair, characters >= 6 ? 2 : 0), (Composition.Hero, wordCount >= 2 ? 2.5 : 0),
            (Composition.Column, cjk > .7 && characters is >= 2 and <= 16 ? 2 : 0),
            (Composition.Scatter, wordCount >= 3 ? 1.5 : 0)], previous, ref random);
    }

    private static Transition PickTransition(bool chorus, ref FoliaNativeStageText.Random random)
    {
        ReadOnlySpan<(Transition, double)> weights = chorus
            ? [(Transition.Flood, 3), (Transition.Smash, 3), (Transition.Cut, 1.5)]
            : [(Transition.Cut, 5.5), (Transition.Flood, 1.5), (Transition.Smash, 1.2)];
        return Pick(weights, null, ref random);
    }

    private static T Pick<T>(ReadOnlySpan<(T Kind, double Weight)> choices, T? avoid, ref FoliaNativeStageText.Random random)
        where T : struct, Enum
    {
        double total = 0;
        foreach (var (kind, weight) in choices)
            if (weight > 0 && (!avoid.HasValue || !EqualityComparer<T>.Default.Equals(kind, avoid.Value)))
                total += weight;
        bool fallback = total == 0;
        if (fallback)
            foreach (var choice in choices) total += choice.Weight;
        double roll = random.Next() * total;
        T last = choices[^1].Kind;
        foreach (var (kind, weight) in choices)
        {
            if (!fallback && (weight <= 0 || (avoid.HasValue && EqualityComparer<T>.Default.Equals(kind, avoid.Value)))) continue;
            last = kind;
            roll -= weight;
            if (roll <= 0) return kind;
        }
        return last;
    }

    private static int Round(double value)
    {
        double lower = Math.Floor(value);
        return (int)(value - lower >= .5 ? lower + 1 : lower);
    }

    private sealed class Director(uint seed)
    {
        private FoliaNativeStageText.Random _random = new(seed);
        private Camera? _last;
        private int _angle = -1, _inverted;
        internal bool Chorus { get; set; }

        internal Shot[] LineShots(double start, double end, Transition transition, ReadOnlySpan<FoliaWord> words)
        {
            int count = Math.Clamp(Round((end - start) * (Chorus ? 1.25 : 1) / 2.6), 1, 7);
            Span<double> edges = stackalloc double[8];
            edges[0] = start;
            int edgeCount = 1;
            double spacing = (end - start) / count;
            for (int i = 1; i < count; i++)
            {
                double ideal = start + spacing * i, near = double.PositiveInfinity;
                foreach (var word in words)
                    if (word.Start > start + MinimumShot && word.Start < end - MinimumShot &&
                        Math.Abs(word.Start - ideal) < Math.Abs(near - ideal))
                        near = word.Start;
                double at = Math.Abs(near - ideal) <= spacing * .4 ? near : ideal;
                if (at - edges[edgeCount - 1] >= MinimumShot && end - at >= MinimumShot)
                    edges[edgeCount++] = at;
            }
            edges[edgeCount] = end;
            var shots = new Shot[edgeCount];
            Span<(Camera, double)> weights = stackalloc (Camera, double)[7];
            for (int i = 0; i < shots.Length; i++)
            {
                double from = edges[i], to = edges[i + 1];
                Camera chosen;
                if (i == 0 && transition == Transition.Smash)
                {
                    chosen = Camera.Pushin;
                }
                else
                {
                    int weightCount;
                    if (i == 0)
                    {
                        ReadOnlySpan<(Camera, double)> first =
                            [(Camera.Wide, 3), (Camera.Close, 2), (Camera.Dutch, Chorus ? 2.5 : 1.5), (Camera.Void, .8), (Camera.Follow, 1.5)];
                        first.CopyTo(weights);
                        weightCount = first.Length;
                        if (Chorus) weights[weightCount++] = (Camera.Macro, 1.5);
                    }
                    else
                    {
                        ReadOnlySpan<(Camera, double)> middle = [(Camera.Close, 3), (Camera.Follow, 2), (Camera.Macro, Chorus ? 3.5 : 2),
                            (Camera.Dutch, Chorus ? 2.5 : 1.5), (Camera.Wide, 1), (Camera.Void, .6)];
                        middle.CopyTo(weights);
                        weightCount = middle.Length;
                        if (i == shots.Length - 1 && to - from >= 1.4) weights[weightCount++] = (Camera.Pullback, 5);
                    }
                    chosen = Pick<Camera>(weights[..weightCount], _last, ref _random);
                }
                shots[i] = Make(from, to, chosen);
            }
            return shots;
        }

        internal Shot[] InterludeShots(double start, double end, CancellationToken token)
        {
            var shots = new List<Shot>();
            ReadOnlySpan<(Camera, double)> choices =
                [(Camera.Void, 3), (Camera.Macro, 2), (Camera.Pullback, 1.5), (Camera.Wide, 1.5), (Camera.Dutch, 1)];
            double at = start;
            while (end - at > .01)
            {
                token.ThrowIfCancellationRequested();
                double length = Between(4.5, 8);
                double next = end - (at + length) < 2.5 ? end : at + length;
                shots.Add(Make(at, next, Pick(choices, _last, ref _random)));
                at = next;
            }
            return shots.ToArray();
        }

        private Shot Make(double start, double end, Camera kind)
        {
            double rollChance = _random.Next();
            bool invert = _inverted < 2 && rollChance < (Chorus ? .34 : .2);
            _inverted = invert ? _inverted + 1 : 0;
            _last = kind;
            ReadOnlySpan<double> angles = [.26, .52, .79, 1.31];
            int angle = (int)(_random.Next() * angles.Length);
            if (angle == _angle) angle = (angle + 1) % angles.Length;
            _angle = angle;
            var (roll, x, y) = kind switch
            {
                Camera.Wide => (Between(-.05, .05), 0d, 0d),
                Camera.Close => (Between(-.07, .07), Between(-.08, .08), Between(-.05, .05)),
                Camera.Follow => (Between(-.03, .03), 0d, 0d),
                Camera.Macro => (Sign() * Between(.25, .6), Between(-.12, .12), Between(-.12, .12)),
                Camera.Dutch => (Sign() * Between(.2, .4), Between(-.1, .1), 0d),
                Camera.Void => (Between(-.04, .04), Sign() * Between(.18, .3), Sign() * Between(.1, .22)),
                Camera.Pullback => (Between(-.1, .1), 0d, 0d),
                _ => (Between(-.12, .12), 0d, 0d),
            };
            return new(start, end, kind, roll, x, y, invert, angles[angle], _random.Next());
        }

        private int Sign() => _random.Next() < .5 ? -1 : 1;
        private double Between(double min, double max) => min + _random.Next() * (max - min);
    }
}
