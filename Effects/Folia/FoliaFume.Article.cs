using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaFume
{
    private sealed record Article(double Width, double Height, PaperBounds Bounds, FoliaFumeCameraSamples.Block[] Blocks);
    private readonly record struct PaperBounds(double Left, double Top, double Right, double Bottom);
    private sealed record ArticleLine(FoliaLine Source, int Index, string[] Graphemes, int Visible, FoliaFumeFontSearch.Advance[] FitAdvances);
    private readonly record struct ColumnEntry(ArticleLine Line, double Order);
    private readonly record struct ColumnPlan(ArticleLine Line, bool Hero);

    private static Article? PlanArticle(FoliaTextAtlas atlas, double width, double height, double fontScale, CancellationToken token)
    {
        if (width <= 0 || height <= 0 || atlas.Lines.Length == 0)
            return null;
        var lines = new List<ArticleLine>(atlas.Lines.Length);
        for (int i = 0; i < atlas.Lines.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var source = atlas.Lines[i].Source;
            if (FoliaLyricLayoutWords.Trim(source.Text).IsEmpty)
                continue;
            string[] graphemes = FoliaNativeStageText.Split(source.Text);
            int visible = 0;
            foreach (string grapheme in graphemes)
                if (!FoliaLyricLayoutWords.Trim(grapheme).IsEmpty)
                    visible++;
            lines.Add(new(source, i, graphemes, visible, FoliaFumeFontSearch.Measure(source.Text, atlas.CharacterGlyphs, token)));
        }

        double paperWidth = Math.Clamp(Math.Max(width * 1.95, width + 520), 920, 2400);
        double horizontal = Math.Max(width * .86, 280), vertical = Math.Max(height * .82, 220);
        double targetHeight = Math.Max(height, 240) * 2.45;
        int maxColumns = paperWidth >= 1120 ? 4 : 3;
        ColumnPlan[] bestLines = [];
        int bestColumns = maxColumns;
        double bestScore = double.PositiveInfinity, bestGap = 0, bestDensity = 1;
        for (int columns = maxColumns; columns >= 1; columns--)
        {
            token.ThrowIfCancellationRequested();
            string key = FormattableString.Invariant($"Spectrum reference:{columns}:{paperWidth:R}");
            var ordered = OrderColumns(lines, key);
            double gap = Math.Clamp(Round(paperWidth * (columns >= 4 ? .0065 : columns == 3 ? .0085 : .0115)), 6, 14);
            double low = .82, high = 1.42;
            for (int iteration = 0; iteration < 8; iteration++)
            {
                double density = (low + high) / 2;
                double measured = PlaceColumns(ordered, columns, paperWidth, gap, horizontal, vertical, fontScale,
                    density, atlas.CharacterGlyphs, null, token);
                double score = Math.Abs(measured - targetHeight) + (measured < targetHeight ? 0 : (measured - targetHeight) * .14);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestColumns = columns;
                    bestGap = gap;
                    bestDensity = density;
                    bestLines = ordered;
                }
                if (measured < targetHeight)
                    low = density;
                else
                    high = density;
            }
        }
        var blocks = new FoliaFumeCameraSamples.Block[bestLines.Length];
        double articleHeight = PlaceColumns(bestLines, bestColumns, paperWidth, bestGap, horizontal, vertical,
            fontScale, bestDensity, atlas.CharacterGlyphs, blocks, token);
        return new(paperWidth + horizontal * 2, articleHeight,
            new(horizontal, vertical, horizontal + paperWidth, Math.Max(articleHeight - vertical, vertical)), blocks);
    }

    private static ColumnPlan[] OrderColumns(List<ArticleLine> source, string seed)
    {
        var order = new ColumnEntry[source.Count];
        for (int i = 0; i < source.Count; i++)
        {
            var line = source[i];
            order[i] = new(line, Seeded(FormattableString.Invariant($"{seed}:{line.Index}:{line.Source.Text}")));
        }
        Array.Sort(order, static (a, b) => a.Order == b.Order ? a.Line.Index.CompareTo(b.Line.Index) : a.Order.CompareTo(b.Order));
        var plan = new ColumnPlan[order.Length];
        bool anyHero = false;
        int fallback = -1, shortest = -1, shortestCount = int.MaxValue;
        double best = double.NegativeInfinity;
        for (int i = 0; i < order.Length; i++)
        {
            var line = order[i].Line;
            int visible = line.Visible;
            double center = Math.Abs(i - order.Length / 2d) / Math.Max(order.Length, 1);
            string lineSeed = FormattableString.Invariant($"{line.Source.Text}:{i}");
            bool hero = visible > 0 && ((line.Source.IsChorus && visible <= 22)
                || (visible is >= 4 and <= 28 && center < .72 && ((i + 1) % 6 == 0 || Seeded(lineSeed) > .965)));
            anyHero |= hero;
            plan[i] = new(line, hero);
            if (visible == 0)
                continue;
            if (visible < shortestCount)
            {
                shortestCount = visible;
                shortest = i;
            }
            if (visible > 36)
                continue;
            double length = visible is >= 6 and <= 22 ? 1 : visible <= 28 ? .72 : .36;
            double score = (1 - center) * .62 + length * .34 + (line.Source.IsChorus ? .28 : 0)
                + Seeded(lineSeed + ":fallback-hero") * .04;
            if (score > best)
            {
                fallback = i;
                best = score;
            }
        }
        if (!anyHero)
        {
            int index = fallback >= 0 ? fallback : shortest;
            if (index >= 0)
                plan[index] = plan[index] with { Hero = true };
        }
        return plan;
    }

    private static double PlaceColumns(ColumnPlan[] plans, int columns, double paperWidth, double gap, double horizontal,
        double vertical, double scale, double density, IReadOnlyDictionary<string, FoliaGlyph> glyphs,
        FoliaFumeCameraSamples.Block[]? blocks, CancellationToken token)
    {
        Span<double> heights = stackalloc double[columns];
        heights.Fill(vertical);
        Span<int> candidates = stackalloc int[columns];
        int bodyTie = 0, heroTie = 0;
        double columnWidth = (paperWidth - gap * (columns - 1)) / columns;
        for (int i = 0; i < plans.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var (line, hero) = plans[i];
            int span = hero && columns > 1 ? 2 : 1;
            double spanWidth = span > 1 ? columnWidth * span + gap * (span - 1) : paperWidth;
            double blockWidth = !hero ? columnWidth : span == 1 ? paperWidth : columns == 2 ? columnWidth * 1.5 + gap * .5 : spanWidth;
            double innerWidth = Math.Max(blockWidth, 120);
            double font = FoliaFumeFontSearch.Fit(line.FitAdvances, innerWidth, hero, scale, density);
            double lineHeight = Round(font * (hero ? 1.02 : 1.06));
            double blockGap = hero ? Math.Max(Round(lineHeight * .2), 6) : Math.Max(Round(lineHeight * .08), 2);
            var rows = blocks != null ? BuildRows(line.Graphemes, glyphs, font, innerWidth, blockWidth, lineHeight, hero, token) : null;
            int rowCount = rows?.Length ?? FoliaFumeFontSearch.CountLines(line.FitAdvances, font, innerWidth);
            double blockHeight = rowCount * lineHeight;
            double y = double.PositiveInfinity;
            int count = 0;
            for (int column = 0; column <= columns - span; column++)
            {
                double coveredHeight = span == 1 ? heights[column] : Math.Max(Math.Max(0, heights[column]), heights[column + 1]);
                if (coveredHeight < y)
                {
                    y = coveredHeight;
                    count = 0;
                }
                if (coveredHeight == y)
                    candidates[count++] = column;
            }
            int tie = hero ? span == 1 ? 0 : heroTie++ : bodyTie++;
            int target = candidates[tie % count];
            double x = horizontal + target * (columnWidth + gap) + (hero && span > 1 ? Math.Max((spanWidth - blockWidth) * .5, 0) : 0);
            heights.Slice(target, span).Fill(y + blockHeight + blockGap);
            if (blocks != null)
                blocks[i] = new(line.Index, x, y, blockWidth, blockHeight, font, lineHeight, hero, line.Source.Start, line.Source.End,
                    line.Graphemes.Length, rows!, BuildWordRanges(line));
        }
        double bottom = 0;
        foreach (double columnHeight in heights)
            bottom = Math.Max(bottom, columnHeight);
        return bottom + vertical;
    }

    private static FoliaFumeCameraSamples.Row[] BuildRows(string[] graphemes, IReadOnlyDictionary<string, FoliaGlyph> glyphs,
        double font, double width, double blockWidth, double lineHeight, bool hero, CancellationToken token)
    {
        var rows = new List<FoliaFumeCameraSamples.Row>();
        var prefix = new List<double>();
        int start = 0;
        double advance = 0;
        for (int i = 0; i < graphemes.Length; i++)
        {
            if ((i & 255) == 0)
                token.ThrowIfCancellationRequested();
            string grapheme = graphemes[i];
            if (grapheme == "\n")
            {
                Finish(i);
                start = i + 1;
                continue;
            }
            double next = FoliaLyricLayoutMetrics.Advance(glyphs, grapheme) * font;
            if (i > start && advance + next > width)
                Finish(i);
            prefix.Add(advance);
            advance += next;
        }
        if (start < graphemes.Length || rows.Count == 0)
            Finish(graphemes.Length);
        return rows.ToArray();

        void Finish(int end)
        {
            prefix.Add(advance);
            double left = hero ? Math.Max((blockWidth - advance) * .08, 0) : 0;
            rows.Add(new(start, end, left, rows.Count * lineHeight, advance, prefix.ToArray()));
            start = end;
            advance = 0;
            prefix.Clear();
        }
    }

    private static FoliaFumeCameraSamples.Word[] BuildWordRanges(ArticleLine line)
    {
        if (line.Graphemes.Length == 0)
            return [];
        var words = new List<FoliaFumeCameraSamples.Word>(line.Source.Words.Length);
        int cursor = 0;
        foreach (var word in line.Source.Words)
        {
            int count = 0;
            var text = word.Text.AsSpan();
            while (!text.IsEmpty)
            {
                text = text[StringInfo.GetNextTextElementLength(text)..];
                count++;
            }
            if (count == 0)
                continue;
            int end = Math.Min(cursor + count, line.Graphemes.Length);
            while (end < line.Graphemes.Length && HasWhitespace(line.Graphemes[end]))
                end++;
            words.Add(new(cursor, end, word.Start, word.End));
            cursor = end;
        }
        return words.ToArray();
    }

    private static bool HasWhitespace(ReadOnlySpan<char> text)
    {
        foreach (char character in text)
            if (FoliaLyricLayoutWords.IsWhitespace(character))
                return true;
        return false;
    }

    private static double Seeded(ReadOnlySpan<char> seed)
    {
        uint hash = 2166136261;
        foreach (char character in seed)
            hash = unchecked((hash ^ character) * 16777619);
        return hash % 10000 / 10000d;
    }

    private static double Round(double value)
    {
        double floor = Math.Floor(value);
        return value - floor < .5 ? floor : floor + 1;
    }
}
