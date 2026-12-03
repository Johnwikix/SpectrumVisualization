using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Metaphor token layout and occupied rectangles from Folia 6ee9404f (AGPL-3.0).</summary>
internal static class FoliaMetaphorLayout
{
    internal readonly record struct Rect(double Left, double Bottom, double Right, double Top)
    {
        internal double Width => Right - Left;
        internal double Height => Top - Bottom;
        internal double X => (Left + Right) / 2;
        internal double Y => (Bottom + Top) / 2;
        internal Rect Translate(double x, double y) => new(Left + x, Bottom + y, Right + x, Top + y);
        internal Rect Union(Rect other) => new(Math.Min(Left, other.Left), Math.Min(Bottom, other.Bottom),
            Math.Max(Right, other.Right), Math.Max(Top, other.Top));
    }
    internal readonly record struct Glyph(string Text, double X, double Y, double Size, double Rotation,
        double Start, double End, int Word, Vector3? Tint, double Seed);
    internal readonly record struct Word(Rect Bounds, double Start, double End);
    internal sealed record Layout(Glyph[] Glyphs, Word[] Words, Rect Bounds);

    private readonly record struct TimedGlyph(string Text, double Start, double End, double Advance);
    private sealed record Token(List<TimedGlyph> Glyphs, bool WordLike, bool Space, Vector3? Tint);
    private readonly record struct Slot(TimedGlyph Glyph, double X, double Y, double Size, double Rotation, double Half);
    private static readonly Layout Empty = new([], [], new(-4.5, -2.6, 4.5, 2.6));

    internal static Layout Create(FoliaPreparedLine? line, string title, double time, FoliaMetaphorProgram.Composition composition,
        IReadOnlyDictionary<string, FoliaGlyph> advances, ref FoliaNativeStageText.Random rng, CancellationToken token)
    {
        var tokens = CreateTokens(line, title, time, advances, token);
        bool visible = false;
        foreach (var part in tokens) visible |= !part.Space;
        if (!visible) return Empty;

        var glyphs = new List<Glyph>();
        var words = new List<Word>();
        var slots = new List<Slot>();
        if (composition == FoliaMetaphorProgram.Composition.Column)
        {
            int count = 0;
            foreach (var part in tokens)
                if (!part.Space) count += part.Glyphs.Count;
            int columns = Math.Max(1, (count + 5) / 6);
            int perColumn = (count + columns - 1) / columns;
            int order = 0;
            foreach (var part in tokens)
            {
                if (part.Space) continue;
                foreach (var glyph in part.Glyphs)
                {
                    int column = order / perColumn;
                    slots.Add(new(glyph, -column * 1.3, -(order % perColumn) * 1.08 - column * .5, 1, 0, .5));
                    order++;
                }
                AddWord(part.Tint, slots, glyphs, words, ref rng);
            }
        }
        else
        {
            PlaceRows(tokens, composition, slots, glyphs, words, ref rng, token);
        }

        if (words.Count == 0) return new([], [], new(-1, -.5, 1, .5));
        Rect bounds = words[0].Bounds;
        foreach (var word in words) bounds = bounds.Union(word.Bounds);
        double cx = bounds.X, cy = bounds.Y;
        foreach (ref var glyph in CollectionsMarshal.AsSpan(glyphs))
            glyph = glyph with { X = glyph.X - cx, Y = glyph.Y - cy };
        foreach (ref var word in CollectionsMarshal.AsSpan(words))
            word = word with { Bounds = word.Bounds.Translate(-cx, -cy) };
        return new(glyphs.ToArray(), words.ToArray(), bounds.Translate(-cx, -cy));
    }

    internal static double Advance(string text, IReadOnlyDictionary<string, FoliaGlyph> advances) =>
        advances.TryGetValue(text, out var glyph) ? FoliaPlanNumber.FromSingle(glyph.Advance) : .6;

    private static Token[] CreateTokens(FoliaPreparedLine? line, string title, double time,
        IReadOnlyDictionary<string, FoliaGlyph> advances, CancellationToken token)
    {
        if (line == null)
        {
            string[] text = FoliaNativeStageText.Split(title);
            if (text.Length == 0) return [];
            var chars = new List<TimedGlyph>(text.Length);
            foreach (string ch in text) chars.Add(new(ch, time, time, Advance(ch, advances)));
            return [new(chars, true, FoliaLyricLayoutWords.Trim(title).IsEmpty, null)];
        }

        var timeline = FoliaNativeStageText.Timeline(line.Source, token);
        var parts = new List<Token>();
        string textSource = line.Source.Text;
        int[] offsets = line.Glyphs.Length == 0 ? [] : FoliaWordSegmentation.Boundaries(textSource);
        int cursor = 0;
        for (int i = 1; i < offsets.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            ReadOnlySpan<char> text = textSource.AsSpan(offsets[i - 1], offsets[i] - offsets[i - 1]);
            int count = GraphemeCount(text);
            int take = Math.Min(cursor + count, timeline.Length) - cursor;
            if (take > 0)
            {
                var chars = new List<TimedGlyph>(take);
                Append(chars, timeline.AsSpan(cursor, take), advances);
                bool space = FoliaLyricLayoutWords.Trim(text).IsEmpty;
                bool wordLike = !text.IsWhiteSpace() && !char.IsPunctuation(text[0]);
                parts.Add(new(chars, wordLike, space, space ? null : FirstTint(line.Glyphs, cursor, take)));
            }
            cursor += count;
        }
        if (cursor < timeline.Length)
        {
            var part = parts.Count == 0 ? new([], true, false, FirstTint(line.Glyphs, cursor, timeline.Length - cursor)) : parts[^1];
            Append(part.Glyphs, timeline.AsSpan(cursor), advances);
            if (parts.Count == 0)
                parts.Add(part);
            else if (!part.Space && !part.Tint.HasValue)
                parts[^1] = part with { Tint = FirstTint(line.Glyphs, cursor, timeline.Length - cursor) };
        }
        return parts.ToArray();
    }

    private static int GraphemeCount(ReadOnlySpan<char> text)
    {
        int count = 0;
        while (!text.IsEmpty)
        {
            text = text[System.Globalization.StringInfo.GetNextTextElementLength(text)..];
            count++;
        }
        return count;
    }

    private static Vector3? FirstTint(ReadOnlySpan<FoliaPreparedGlyph> glyphs, int start, int length)
    {
        for (int i = start; i < Math.Min(glyphs.Length, start + length); i++)
        {
            if (glyphs[i].ActiveColor is not { } color) continue;
            return new((int)MathF.Round(color.X * 255) / 255f, (int)MathF.Round(color.Y * 255) / 255f,
                (int)MathF.Round(color.Z * 255) / 255f);
        }
        return null;
    }

    private static void Append(List<TimedGlyph> output, ReadOnlySpan<FoliaNativeStageText.Grapheme> input,
        IReadOnlyDictionary<string, FoliaGlyph> advances)
    {
        foreach (var glyph in input)
            output.Add(new(glyph.Text, glyph.Start, glyph.End, Advance(glyph.Text, advances)));
    }

    private static void AddWord(Vector3? tint, List<Slot> slots, List<Glyph> glyphs, List<Word> words, ref FoliaNativeStageText.Random rng)
    {
        if (slots.Count == 0) return;
        var bounds = new Rect(double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);
        double start = double.PositiveInfinity, end = double.NegativeInfinity;
        foreach (var slot in slots)
        {
            bounds = bounds.Union(new(slot.X - slot.Half, slot.Y - slot.Size * .55, slot.X + slot.Half, slot.Y + slot.Size * .55));
            start = Math.Min(start, slot.Glyph.Start);
            end = Math.Max(end, slot.Glyph.End);
            glyphs.Add(new(slot.Glyph.Text, slot.X, slot.Y, slot.Size, slot.Rotation, slot.Glyph.Start, slot.Glyph.End,
                words.Count, tint, rng.Next()));
        }
        words.Add(new(bounds, start, end));
        slots.Clear();
    }

    private static void PlaceRows(Token[] tokens, FoliaMetaphorProgram.Composition composition, List<Slot> slots,
        List<Glyph> glyphs, List<Word> words, ref FoliaNativeStageText.Random rng, CancellationToken token)
    {
        var widths = new double[tokens.Length];
        var sizes = new double[tokens.Length];
        Array.Fill(sizes, 1);
        double total = 0;
        for (int i = 0; i < tokens.Length; i++)
        {
            foreach (var glyph in tokens[i].Glyphs) widths[i] += glyph.Advance;
            total += widths[i];
        }
        List<(int First, int End)> rows;
        double step = 0, heroWidth = 0, target = 0;
        int heroRow = 0;
        double[] rotations = [], shifts = [];
        switch (composition)
        {
            case FoliaMetaphorProgram.Composition.Stair:
                rows = Wrap(tokens, widths, 0, tokens.Length, Math.Clamp(Math.Sqrt(total * 1.4), 3, 8));
                step = .7 + rng.Next() * .6;
                break;
            case FoliaMetaphorProgram.Composition.Hero:
                int hero = FindHero(tokens, widths);
                if (hero < 0)
                {
                    composition = FoliaMetaphorProgram.Composition.Block;
                    goto default;
                }
                sizes[hero] = Math.Clamp(7 / Math.Max(widths[hero], .5), 1.6, 3);
                heroWidth = widths[hero] * sizes[hero];
                double side = Math.Max(heroWidth, 4.5);
                rows = Wrap(tokens, widths, 0, hero, side);
                heroRow = rows.Count;
                rows.Add((hero, hero + 1));
                rows.AddRange(Wrap(tokens, widths, hero + 1, tokens.Length, side));
                break;
            case FoliaMetaphorProgram.Composition.Scatter:
                var scaled = new double[tokens.Length];
                rotations = new double[tokens.Length];
                for (int i = 0; i < tokens.Length; i++)
                {
                    if (tokens[i].WordLike) sizes[i] = .8 + rng.Next() * .8;
                    scaled[i] = widths[i] * sizes[i];
                }
                rows = Wrap(tokens, scaled, 0, tokens.Length, Math.Clamp(Math.Sqrt(total * 2), 3.5, 9));
                for (int i = 0; i < tokens.Length; i++)
                    if (!tokens[i].Space) rotations[i] = (rng.Next() - .5) * .18;
                shifts = new double[rows.Count];
                for (int i = 0; i < shifts.Length; i++) shifts[i] = (rng.Next() - .5) * 2.2;
                break;
            case FoliaMetaphorProgram.Composition.Justify:
                rows = Wrap(tokens, widths, 0, tokens.Length, Math.Clamp(Math.Sqrt(total * 1.5), 3, 8));
                var rowWidths = new double[rows.Count];
                for (int i = 0; i < rows.Count; i++)
                {
                    var (first, end) = rows[i];
                    for (int j = first; j < end; j++) rowWidths[i] += widths[j];
                    target = Math.Max(target, rowWidths[i]);
                }
                for (int i = 0; i < rows.Count; i++)
                {
                    var (first, end) = rows[i];
                    sizes.AsSpan(first, end - first).Fill(Math.Clamp(target / Math.Max(.5, rowWidths[i]), 1, 2.6));
                }
                break;
            default:
                rows = Wrap(tokens, widths, 0, tokens.Length, Math.Clamp(Math.Sqrt(total * 2.2), 3.5, 11));
                break;
        }

        double top = 0;
        for (int ri = 0; ri < rows.Count; ri++)
        {
            token.ThrowIfCancellationRequested();
            var (first, end) = rows[ri];
            double width = 0, height = 0;
            for (int i = first; i < end; i++)
            {
                width += widths[i] * sizes[i];
                height = Math.Max(height, sizes[i]);
            }
            height *= 1.14;
            double x = composition switch
            {
                FoliaMetaphorProgram.Composition.Stair => ri * step,
                FoliaMetaphorProgram.Composition.Hero => ri <= heroRow ? 0 : heroWidth - width,
                FoliaMetaphorProgram.Composition.Scatter => -width / 2 + shifts[ri],
                FoliaMetaphorProgram.Composition.Justify => ri % 2 == 0 ? -target / 2 : target / 2 - width,
                _ => -width / 2,
            };
            for (int i = first; i < end; i++)
            {
                double size = sizes[i], partWidth = widths[i] * size;
                var part = tokens[i];
                if (!part.Space)
                {
                    double rotation = rotations.Length == 0 ? 0 : rotations[i];
                    double center = x + partWidth / 2, cos = Math.Cos(rotation), sin = Math.Sin(rotation), pen = x;
                    foreach (var glyph in part.Glyphs)
                    {
                        double advance = glyph.Advance * size;
                        double dx = pen + advance / 2 - center;
                        pen += advance;
                        slots.Add(new(glyph, center + dx * cos, top - height / 2 + dx * sin, size, rotation, advance / 2));
                    }
                    AddWord(part.Tint, slots, glyphs, words, ref rng);
                }
                x += partWidth;
            }
            top -= height;
        }
    }

    private static List<(int First, int End)> Wrap(ReadOnlySpan<Token> tokens, ReadOnlySpan<double> widths,
        int start, int end, double maximum)
    {
        var rows = new List<(int First, int End)>();
        int first = -1, last = -1;
        double width = 0;
        for (int i = start; i < end; i++)
        {
            bool space = tokens[i].Space;
            if (first < 0 && space) continue;
            if (first >= 0 && !space && width + widths[i] > maximum)
            {
                rows.Add((first, last + 1));
                first = -1;
                width = 0;
            }
            if (first < 0) first = i;
            if (!space) last = i;
            width += widths[i];
        }
        if (first >= 0) rows.Add((first, last + 1));
        return rows;
    }

    private static int FindHero(ReadOnlySpan<Token> tokens, ReadOnlySpan<double> widths)
    {
        int hero = -1;
        for (int i = 0; i < tokens.Length; i++)
            if (tokens[i].WordLike && (hero < 0 || widths[i] >= widths[hero]))
                hero = i;
        return hero;
    }
}
