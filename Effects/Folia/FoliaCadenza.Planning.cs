using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaCadenza
{
    private readonly record struct Row(int Start, int End, double Width);
    private readonly record struct Range(int Start, int End, int GraphemeCount);
    private readonly record struct Fragment(int Word, int Row, int Index, int Start, int End, double X, double Right, bool Visible);

    private static LineLayout BuildLayout(FoliaPreparedLine line, IReadOnlyDictionary<string, FoliaGlyph> glyphs, double width,
        double fontScale, FoliaCadenzaSearch search, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var source = line.Source;
        int[] offsets = StringInfo.ParseCombiningCharacters(source.Text);
        int graphemeCount = offsets.Length;
        double widthBase = Math.Clamp(width * .086, 34, 94);
        double lengthPenalty = graphemeCount > 12 ? Math.Min((graphemeCount - 12) * 1.8, 34) : 0;
        double densityPenalty = source.Words.Length > 7 ? Math.Min((source.Words.Length - 7) * 1.5, 18) : 0;
        double font = Math.Clamp(Math.Clamp(widthBase - lengthPenalty - densityPenalty, 28, 104) * (1.12 * fontScale), 24, 132);
        double lineHeight = Round(font * (FoliaLyricLayoutWords.HasCjk(source.Text) ? 1.22 : 1.1));
        double availableWidth = Math.Max(width - 48, 120);
        double minWidth = Math.Min(220, availableWidth);
        double compression = graphemeCount > 12 ? Math.Clamp(.92 - (graphemeCount - 12) * .018, .62, .92) : .92;
        double maxWidth = Math.Clamp(Math.Min(width * (.72 * compression), 820), minWidth, availableWidth);

        // Prefix widths are row-local and follow the adapter's left-to-right double accumulation.
        using var rented = MemoryPool<double>.Shared.Rent(graphemeCount);
        var before = rented.Memory.Span[..graphemeCount];
        var rows = BuildRows(source.Text, offsets, glyphs, font, maxWidth, before, token);
        var ranges = MatchWordRanges(source, offsets, token);
        var fragments = BuildFragments(source.Text, offsets, rows, ranges, before, token);
        var placements = PlaceFragments(line, rows, ranges, fragments, font, lineHeight, maxWidth, search, token);
        return new(FoliaPlanNumber.ToSingle(font), placements, new Motion[placements.Length]);
    }

    private static List<Row> BuildRows(ReadOnlySpan<char> text, ReadOnlySpan<int> offsets,
        IReadOnlyDictionary<string, FoliaGlyph> glyphs, double size, double width, Span<double> before, CancellationToken token)
    {
        var rows = new List<Row>();
        int start = 0;
        double advance = 0;
        for (int i = 0; i < offsets.Length; i++)
        {
            if ((i & 255) == 0)
                token.ThrowIfCancellationRequested();
            var element = Element(text, offsets, i);
            if (element.SequenceEqual("\n"))
            {
                rows.Add(new(start, i, advance));
                start = i + 1;
                advance = 0;
                continue;
            }
            double glyph = FoliaLyricLayoutMetrics.Advance(glyphs, element) * size;
            if (i > start && advance + glyph > width)
            {
                rows.Add(new(start, i, advance));
                start = i;
                advance = 0;
            }
            before[i] = advance;
            advance += glyph;
        }
        if (start < offsets.Length || rows.Count == 0)
            rows.Add(new(start, offsets.Length, advance));
        return rows;
    }

    private static Range[] MatchWordRanges(FoliaLine line, ReadOnlySpan<int> offsets, CancellationToken token)
    {
        var ranges = new Range[line.Words.Length];
        int cursor = 0;
        for (int wi = 0; wi < ranges.Length; wi++)
        {
            token.ThrowIfCancellationRequested();
            string word = line.Words[wi].Text;
            int[] wordOffsets = StringInfo.ParseCombiningCharacters(word);
            int match = cursor;
            for (int i = cursor; i <= offsets.Length - wordOffsets.Length; i++)
            {
                int j = 0;
                while (j < wordOffsets.Length && Element(line.Text, offsets, i + j).SequenceEqual(Element(word, wordOffsets, j)))
                    j++;
                if (j != wordOffsets.Length)
                    continue;
                match = i;
                break;
            }
            cursor = Math.Min(match + wordOffsets.Length, offsets.Length);
            ranges[wi] = new(match, cursor, wordOffsets.Length);
        }
        return ranges;
    }

    private static ReadOnlySpan<char> Element(ReadOnlySpan<char> text, ReadOnlySpan<int> offsets, int index)
    {
        int next = index + 1 < offsets.Length ? offsets[index + 1] : text.Length;
        return text[offsets[index]..next];
    }

    private static List<Fragment> BuildFragments(ReadOnlySpan<char> text, ReadOnlySpan<int> offsets, List<Row> rows,
        ReadOnlySpan<Range> ranges, ReadOnlySpan<double> before, CancellationToken token)
    {
        var fragments = new List<Fragment>(ranges.Length);
        int beginning = 0;
        for (int ri = 0; ri < rows.Count; ri++)
        {
            token.ThrowIfCancellationRequested();
            var row = rows[ri];
            while (beginning < ranges.Length && ranges[beginning].End <= row.Start)
                beginning++;
            int index = 0;
            for (int wi = beginning; wi < ranges.Length && ranges[wi].Start < row.End; wi++)
            {
                var range = ranges[wi];
                int start = Math.Max(range.Start, row.Start), end = Math.Min(range.End, row.End);
                int startOffset = start < offsets.Length ? offsets[start] : text.Length;
                int endOffset = end < offsets.Length ? offsets[end] : text.Length;
                double x = start == row.End ? row.Width : before[start];
                double right = end == row.End ? row.Width : before[end];
                fragments.Add(new(wi, ri, index++, start - range.Start, end - range.Start,
                    x, right, !FoliaLyricLayoutWords.Trim(text[startOffset..endOffset]).IsEmpty));
            }
        }
        return fragments;
    }

    private static (int Word, double Emphasis) FindHero(FoliaLine line, List<Fragment> fragments, ReadOnlySpan<Range> ranges)
    {
        using var memory = MemoryPool<int>.Shared.Rent(ranges.Length);
        var counts = memory.Memory.Span[..ranges.Length];
        counts.Clear();
        int primary = 0;
        foreach (var fragment in fragments)
            if (counts[fragment.Word]++ == 0)
                primary++;

        int best = -1;
        double bestScore = double.NegativeInfinity;
        foreach (var fragment in fragments)
        {
            int word = fragment.Word;
            if (counts[word] != 1 || !fragment.Visible)
                continue;
            double lexical = FoliaLyricLayoutWords.HasCjk(line.Words[word].Text) ? .18
                : Math.Min(Math.Max(ranges[word].GraphemeCount, 1) * .08, .36);
            double score = lexical + (1 - Math.Abs(word - (primary - 1) / 2d) / Math.Max(primary, 1)) * .18;
            if (score > bestScore)
            {
                best = word;
                bestScore = score;
            }
        }
        return (best, best < 0 ? 1 : 1.46 * (1 + Math.Clamp(bestScore - .48, 0, .52)));
    }

    private static Placement[] PlaceFragments(FoliaPreparedLine line, List<Row> rows, ReadOnlySpan<Range> ranges,
        List<Fragment> fragments, double font, double lineHeight, double maxWidth, FoliaCadenzaSearch search, CancellationToken token)
    {
        bool interlude = line.Source.Text == "......";
        var (heroWord, heroEmphasis) = interlude ? (-1, 1d) : FindHero(line.Source, fragments, ranges);
        fragments.Sort((a, b) => CompareFragments(a, b, heroWord));
        double heroWidth = 0, heroCenterY = 0;
        if (heroWord >= 0)
        {
            var hero = fragments[0];
            double scale = 1.01 * heroEmphasis;
            heroWidth = Math.Max(hero.Right - hero.X, font * .18) * scale;
            heroCenterY = -(font * scale * .95) * .46;
        }

        var placements = new List<Placement>(fragments.Count);
        double totalHeight = rows.Count * lineHeight;
        double step = Math.Max(10, Round(font * .14));
        double minimumX = -maxWidth / 2 - 72, maximumX = maxWidth / 2 + 72;
        double minimumY = -Math.Max(totalHeight * .9, lineHeight * 1.6), maximumY = Math.Max(totalHeight * .9, lineHeight * 1.45);
        search.Reset(lineHeight);
        foreach (var fragment in fragments)
        {
            token.ThrowIfCancellationRequested();
            bool isHero = fragment.Word == heroWord;
            double scale = isHero ? 1.01 * heroEmphasis : 1.01;
            double width = Math.Max(fragment.Right - fragment.X, font * .18);
            double height = font * scale * .95;
            double collisionWidth = width * scale * (isHero ? 1.48 : 1.26);
            double collisionHeight = height * (isHero ? 1.36 : 1.24);
            double padding = isHero ? 16 : 8;
            double radius = isHero ? Math.Max(20, lineHeight * .5) : Math.Max(Math.Max(lineHeight * 2.2, collisionWidth * .75), 56);
            double x = isHero ? -width / 2 : -rows[fragment.Row].Width / 2 + fragment.X;
            double y = isHero ? 0 : -totalHeight / 2 + font + fragment.Row * lineHeight;
            if (!isHero && heroWord >= 0)
            {
                PushFromHero(ref x, ref y, width, height, heroWidth, heroCenterY, padding, fragment.Row);
            }
            double angle = !isHero && heroWord >= 0 ? Math.Atan2(y, x + width / 2) : 0;
            var chosen = search.Find(x, y, collisionWidth, collisionHeight, padding, step, radius, isHero, angle,
                minimumX, maximumX, minimumY, maximumY);

            int first = FirstGlyph(line.Glyphs, fragment.Word) + fragment.Start;
            int count = Math.Min(fragment.End - fragment.Start, line.Glyphs.Length - first);
            if (count <= 0)
                continue;

            double seed = line.Source.Start * 1000 + fragment.Word * 17d + fragment.Row * 31d + fragment.Index * 13d;
            double rotation = (Random(seed + 3) - .5) * 12;
            double outwardX = chosen.X + width / 2, outwardY = chosen.Y - height * .46;
            double length = Math.Max(Hypot(outwardX, outwardY), 1);
            double random = Random(seed + 6);
            double drift = interlude ? 3 + random * 3 : isHero ? 4 + random * 4 : 5 + random * 6;
            double driftX = outwardX / length * drift + (Random(seed + 7) - .5) * 2.4;
            double driftY = outwardY / length * drift * .72 + (Random(seed + 8) - .5) * 2;
            placements.Add(new(first, count, fragment.Word, new(FoliaPlanNumber.ToSingle(chosen.X), FoliaPlanNumber.ToSingle(chosen.Y)),
                new(FoliaPlanNumber.ToSingle(width), FoliaPlanNumber.ToSingle(height)), FoliaPlanNumber.ToSingle(scale),
                FoliaPlanNumber.ToSingle(rotation) * MathF.PI / 180,
                new(FoliaPlanNumber.ToSingle(driftX), FoliaPlanNumber.ToSingle(driftY))));
        }
        return placements.ToArray();
    }

    private static int CompareFragments(in Fragment a, in Fragment b, int heroWord)
    {
        int hero = (b.Word == heroWord).CompareTo(a.Word == heroWord);
        if (hero != 0)
            return hero;
        int row = a.Row.CompareTo(b.Row);
        if (row != 0)
            return row;
        int offset = a.X.CompareTo(b.X);
        return offset != 0 ? offset : a.Index.CompareTo(b.Index);
    }

    private static void PushFromHero(ref double x, ref double y, double width, double height, double heroWidth,
        double heroY, double padding, int row)
    {
        double dx = x + width / 2 - heroWidth / 2, dy = y - height * .46 - heroY;
        double distance = Hypot(dx, dy);
        if (distance < 1)
        {
            dx = x >= 0 ? 1 : -1;
            dy = row % 2 == 0 ? -.65 : .65;
        }
        double minimum = heroWidth * .34 + width * .52 + padding * 2;
        if (distance < minimum)
        {
            double length = Math.Max(Hypot(dx, dy), 1);
            double push = minimum - distance;
            x += dx / length * push;
            y += dy / length * push * .92;
        }
    }

    private static int FirstGlyph(ReadOnlySpan<FoliaPreparedGlyph> glyphs, int word)
    {
        int first = 0, end = glyphs.Length;
        while (first < end)
        {
            int middle = first + (end - first) / 2;
            if (glyphs[middle].Word < word)
                first = middle + 1;
            else
                end = middle;
        }
        return first < glyphs.Length && glyphs[first].Word == word ? first : glyphs.Length;
    }

    private static double Random(double seed)
    {
        double value = Math.Sin(seed) * 10000;
        return value - Math.Floor(value);
    }

    private static double Round(double value)
    {
        double floor = Math.Floor(value);
        return value - floor < .5 ? floor : floor + 1;
    }

    // Jint's Math.hypot uses the unscaled square sum. The C# collision callback uses double.Hypot.
    private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);

}
