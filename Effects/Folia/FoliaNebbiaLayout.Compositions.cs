using System;
using System.Collections.Generic;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaNebbiaLayout
{
    private const double FlowGap = .3, StackGap = .32;

    private enum Composition { Ribbon, Lines2, Lines3, Cross, Pillar, Header, Badge, Columns, Orbit }
    private readonly record struct MeasuredGlyph(int Index, double Offset, double Size, double Rotation, bool Punctuation);
    private sealed record MeasuredBlock(bool Vertical, List<MeasuredGlyph> Glyphs, double Width, double Height, int Turned);
    private readonly record struct LayoutGlyph(int Index, double X, double Y, double Size, double Rotation);
    private sealed record Form(List<LayoutGlyph> Glyphs, int Turned);
    private sealed record Measurements(Block[] Blocks, MeasuredBlock[] Horizontal, MeasuredBlock[] Vertical, int Hero);

    private static Measurements MeasureAll(Block[] blocks, ReadOnlySpan<Character> chars, int hero)
    {
        var horizontal = new MeasuredBlock[blocks.Length];
        var vertical = new MeasuredBlock[blocks.Length];
        for (int i = 0; i < blocks.Length; i++)
        {
            var words = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(blocks[i].Words);
            horizontal[i] = Measure(words, chars, false);
            vertical[i] = Measure(words, chars, true);
        }
        return new(blocks, horizontal, vertical, hero);
    }

    private static MeasuredBlock Measure(ReadOnlySpan<Word> words, ReadOnlySpan<Character> chars, bool vertical)
    {
        var glyphs = new List<MeasuredGlyph>();
        double pen = 0, thickness = 0;
        int turned = 0;
        for (int wi = 0; wi < words.Length; wi++)
        {
            Word word = words[wi];
            if (wi > 0 && !(vertical && word.Cjk)) pen += words[wi - 1].Cjk && word.Cjk ? .04 : .24;
            foreach (int index in word.Indices)
            {
                Character ch = chars[index];
                bool verticalCjk = vertical && word.Cjk;
                bool punctuation = verticalCjk && IsPunctuation(ch.Text);
                double advance = verticalCjk ? punctuation ? .55 : 1.02 : ch.Advance;
                double rotation = vertical && (!word.Cjk || IsVerticalTurn(ch.Text)) ? Math.PI / 2 : 0;
                double complexity = word.Cjk ? 1 + .25 * Math.Clamp((ch.Strokes - 9) / 10d, 0, 1) / Math.Max(1, word.Scale) : 1;
                double size = word.Scale * complexity;
                glyphs.Add(new(index, pen + advance * size / 2, size, rotation, punctuation));
                pen += advance * size;
                thickness = Math.Max(thickness, size);
                if (rotation != 0) turned = 1;
            }
        }
        return vertical ? new(true, glyphs, thickness, pen, turned) : new(false, glyphs, pen, thickness, turned);
    }

    private static void Emit(MeasuredBlock block, double x, double y, List<LayoutGlyph> output)
    {
        foreach (var glyph in block.Glyphs)
        {
            if (block.Vertical)
                output.Add(new(glyph.Index, x + (glyph.Punctuation ? glyph.Size * .3 : 0),
                    y - block.Height / 2 + glyph.Offset - (glyph.Punctuation ? glyph.Size * .2 : 0), glyph.Size, glyph.Rotation));
            else
                output.Add(new(glyph.Index, x - block.Width / 2 + glyph.Offset, y + block.Height / 2 - glyph.Size / 2, glyph.Size, 0));
        }
    }

    private static Form? Compose(Composition name, Measurements measures, CancellationToken token) => name switch
    {
        Composition.Ribbon => FlowRows(measures.Horizontal, [measures.Blocks.Length], [0]),
        Composition.Lines2 => Lines2(measures.Horizontal),
        Composition.Lines3 => Lines3(measures.Horizontal),
        Composition.Cross => Cross(measures),
        Composition.Pillar => Pillar(measures),
        Composition.Header => Header(measures),
        Composition.Badge => Badge(measures),
        Composition.Columns => Columns(measures),
        _ => Orbit(measures, token),
    };

    private static Form FlowRows(ReadOnlySpan<MeasuredBlock> horizontal, ReadOnlySpan<int> ends, ReadOnlySpan<double> shifts)
    {
        Span<double> widths = stackalloc double[ends.Length];
        Span<double> heights = stackalloc double[ends.Length];
        int start = 0;
        double widest = 0;
        for (int row = 0; row < ends.Length; row++)
        {
            double width = 0, height = 0;
            for (int i = start; i < ends[row]; i++)
            {
                width += horizontal[i].Width;
                height = Math.Max(height, horizontal[i].Height);
            }
            width += FlowGap * (ends[row] - start - 1);
            widths[row] = width;
            heights[row] = height;
            widest = Math.Max(widest, width);
            start = ends[row];
        }
        var result = new List<LayoutGlyph>();
        double y = 0;
        start = 0;
        for (int row = 0; row < ends.Length; row++)
        {
            double x = -widths[row] / 2 + shifts[row] * widest;
            for (int i = start; i < ends[row]; i++)
            {
                var block = horizontal[i];
                Emit(block, x + block.Width / 2, y + heights[row] - block.Height / 2, result);
                x += block.Width + FlowGap;
            }
            y += heights[row] + StackGap;
            start = ends[row];
        }
        return new(result, 0);
    }

    private static double TotalWidth(ReadOnlySpan<MeasuredBlock> blocks)
    {
        double total = 0;
        foreach (var block in blocks) total += block.Width;
        return total;
    }

    private static Form? Lines2(ReadOnlySpan<MeasuredBlock> blocks)
    {
        if (blocks.Length < 2) return null;
        double total = TotalWidth(blocks), accumulated = 0, best = double.PositiveInfinity;
        int cut = 1;
        for (int i = 0; i < blocks.Length - 1; i++)
        {
            accumulated += blocks[i].Width;
            double error = Math.Abs(accumulated - total / 2);
            if (error < best) { best = error; cut = i + 1; }
        }
        return FlowRows(blocks, [cut, blocks.Length], [-.12, .12]);
    }

    private static Form? Lines3(ReadOnlySpan<MeasuredBlock> blocks)
    {
        if (blocks.Length < 3) return null;
        Span<int> ends = stackalloc int[3];
        double total = TotalWidth(blocks), accumulated = 0;
        int row = 0, first = 0;
        for (int i = 0; i < blocks.Length; i++)
        {
            double width = blocks[i].Width;
            if (i > first && row < 2 && (accumulated + width / 2 > total / 3 * (row + 1) || blocks.Length - i <= 2 - row))
            {
                ends[row++] = i;
                first = i;
            }
            accumulated += width;
        }
        ends[row] = blocks.Length;
        return row == 2 ? FlowRows(blocks, ends, [-.14, .1, -.04]) : null;
    }

    private static Form? Cross(Measurements measures)
    {
        int n = measures.Blocks.Length, h = measures.Hero;
        if (n is < 3 or > 7) return null;
        int top = h / 2, right = (n - h) / 2;
        if (top == 0 && h + right + 1 >= n) return null;
        var result = new List<LayoutGlyph>();
        var hero = measures.Horizontal[h];
        Emit(hero, 0, 0, result);
        int turned = 0;
        double x = -hero.Width / 2 - StackGap;
        for (int i = h - 1; i >= top; i--)
        {
            var m = measures.Horizontal[i];
            Emit(m, x - m.Width / 2, (hero.Height - m.Height) / 2, result);
            x -= m.Width + FlowGap;
        }
        double y = -hero.Height / 2 - StackGap;
        for (int i = top - 1; i >= 0; i--)
        {
            var m = measures.Vertical[i];
            turned += m.Turned;
            Emit(m, 0, y - m.Height / 2, result);
            y -= m.Height + StackGap;
        }
        x = hero.Width / 2 + StackGap;
        for (int i = h + 1; i <= h + right; i++)
        {
            var m = measures.Horizontal[i];
            Emit(m, x + m.Width / 2, (hero.Height - m.Height) / 2, result);
            x += m.Width + FlowGap;
        }
        y = hero.Height / 2 + StackGap;
        for (int i = h + right + 1; i < n; i++)
        {
            var m = measures.Vertical[i];
            turned += m.Turned;
            Emit(m, 0, y + m.Height / 2, result);
            y += m.Height + StackGap;
        }
        return new(result, turned);
    }

    private static Form? Pillar(Measurements measures)
    {
        int n = measures.Blocks.Length, h = measures.Hero;
        if (n is < 2 or > 6) return null;
        var result = new List<LayoutGlyph>();
        var hero = measures.Vertical[h];
        Emit(hero, 0, 0, result);
        int turned = hero.Turned;
        double top = -hero.Height / 2 + .15;
        turned += PillarSide(measures.Vertical.AsSpan(0, h), hero, top, -1, result);
        turned += PillarSide(measures.Vertical.AsSpan(h + 1), hero, top, 1, result);
        return new(result, turned);
    }

    private static int PillarSide(ReadOnlySpan<MeasuredBlock> side, MeasuredBlock hero, double top, int direction, List<LayoutGlyph> result)
    {
        Span<int> ends = stackalloc int[6];
        int columnCount = 0, first = 0, turned = 0;
        double y = top;
        for (int i = 0; i < side.Length; i++)
        {
            var block = side[i];
            turned += block.Turned;
            if (y + block.Height > hero.Height / 2 + .6 && i > first)
            {
                ends[columnCount++] = i;
                first = i;
                y = top;
            }
            y += block.Height + StackGap;
        }
        ends[columnCount++] = side.Length;
        double columnX = direction * (hero.Width / 2 + FlowGap);
        for (int i = 0; i < columnCount; i++)
        {
            int column = direction > 0 ? i : columnCount - 1 - i;
            double width = 0;
            y = top;
            for (int j = column == 0 ? 0 : ends[column - 1]; j < ends[column]; j++)
            {
                var block = side[j];
                Emit(block, columnX + direction * block.Width / 2, y + block.Height / 2, result);
                y += block.Height + StackGap;
                width = Math.Max(width, block.Width);
            }
            columnX += direction * (width + FlowGap);
        }
        return turned;
    }

    private static Form? Header(Measurements measures)
    {
        int n = measures.Blocks.Length, h = measures.Hero;
        if (n < 3 || n - 1 - h < 2) return null;
        var result = new List<LayoutGlyph>();
        var hero = measures.Horizontal[h];
        Emit(hero, 0, 0, result);
        double y;
        if (h > 0)
        {
            var before = measures.Horizontal.AsSpan(0, h);
            double rowWidth = TotalWidth(before) + FlowGap * (h - 1);
            double rowHeight = 0;
            foreach (var block in before) rowHeight = Math.Max(rowHeight, block.Height);
            double x = -rowWidth / 2;
            y = -hero.Height / 2 - StackGap - rowHeight / 2;
            foreach (var block in before)
            {
                Emit(block, x + block.Width / 2, y + (rowHeight - block.Height) / 2, result);
                x += block.Width + FlowGap;
            }
        }
        y = hero.Height / 2 + StackGap;
        double left = -hero.Width * .22 - FlowGap / 2, right = hero.Width * .22 + FlowGap / 2;
        for (int i = h + 1; i < n; i += 2)
        {
            var a = measures.Horizontal[i];
            var b = i + 1 < n ? measures.Horizontal[i + 1] : null;
            double rowHeight = Math.Max(a.Height, b?.Height ?? 0);
            Emit(a, left - a.Width / 2, y + rowHeight - a.Height / 2, result);
            if (b != null) Emit(b, right + b.Width / 2, y + rowHeight - b.Height / 2, result);
            y += rowHeight + StackGap;
        }
        return new(result, 0);
    }

    private static Form? Badge(Measurements measures)
    {
        int n = measures.Blocks.Length;
        if (n is < 3 or > 7 || measures.Hero != 0) return null;
        var result = new List<LayoutGlyph>();
        var hero = measures.Vertical[0];
        var remaining = measures.Horizontal.AsSpan(1);
        double columnWidth = hero.Height * .9;
        foreach (var block in remaining) columnWidth = Math.Max(columnWidth, block.Width);
        Emit(hero, hero.Width / 2, hero.Height / 2, result);
        double x = hero.Width + FlowGap, y = 0, rowHeight = 0;
        foreach (var block in remaining)
        {
            if (x > (y < hero.Height ? hero.Width + FlowGap : 0) && x + block.Width > hero.Width + FlowGap + columnWidth)
            {
                y += rowHeight + StackGap;
                x = y < hero.Height ? hero.Width + FlowGap : 0;
                rowHeight = 0;
            }
            Emit(block, x + block.Width / 2, y + block.Height / 2, result);
            x += block.Width + FlowGap;
            rowHeight = Math.Max(rowHeight, block.Height);
        }
        return new(result, hero.Turned);
    }

    private static Form? Columns(Measurements measures)
    {
        int n = measures.Blocks.Length;
        if (n is < 2 or > 5) return null;
        foreach (var block in measures.Blocks)
            foreach (var word in block.Words)
                if (!word.Cjk) return null;
        var result = new List<LayoutGlyph>();
        double x = 0;
        for (int i = 0; i < n; i++)
        {
            var m = measures.Vertical[i];
            Emit(m, x + m.Width / 2, m.Height / 2 + (i % 2) * .5, result);
            x += m.Width + StackGap;
        }
        return new(result, 0);
    }

    private static Form? Orbit(Measurements measures, CancellationToken token)
    {
        int n = measures.Blocks.Length, h = measures.Hero;
        if (n is < 4 or > 7) return null;
        var result = new List<LayoutGlyph>();
        var hero = measures.Horizontal[h];
        Emit(hero, 0, 0, result);
        Span<Rect> occupied = stackalloc Rect[7];
        occupied[0] = Rect.Centered(0, 0, hero.Width, hero.Height);
        int count = 1, turned = 0;
        double angle = -Math.PI * .75;
        double baseRadius = double.Hypot(hero.Width, hero.Height) / 2 + StackGap;
        for (int i = 0; i < n; i++)
        {
            if (i == h) continue;
            token.ThrowIfCancellationRequested();
            double radius = baseRadius, a = angle;
            bool found = false;
            for (int tries = 0; tries < 600; tries++)
            {
                double cosine = Math.Cos(a);
                var block = Math.Abs(cosine) > .75 ? measures.Vertical[i] : measures.Horizontal[i];
                var candidate = Rect.Centered(cosine * radius * 1.25, Math.Sin(a) * radius * .8, block.Width, block.Height);
                if (HasOrbitClearance(occupied[..count], candidate))
                {
                    occupied[count++] = candidate;
                    turned += block.Turned;
                    Emit(block, (candidate.Left + candidate.Right) / 2, (candidate.Top + candidate.Bottom) / 2, result);
                    angle = a + .5;
                    found = true;
                    break;
                }
                a += .08;
                if (tries % 80 == 79) radius += .5;
            }
            if (!found) return null;
        }
        return new(result, turned);
    }

    private static bool HasOrbitClearance(ReadOnlySpan<Rect> occupied, Rect next)
    {
        foreach (var previous in occupied)
        {
            double separation = Math.Max(Math.Max(previous.Left - next.Right, next.Left - previous.Right),
                Math.Max(previous.Top - next.Bottom, next.Top - previous.Bottom));
            if (separation < FlowGap) return false;
        }
        return true;
    }

    private static Form WrapRows(Measurements measures, ReadOnlySpan<Character> chars, double maxWidth)
    {
        var rows = new List<MeasuredBlock>();
        var glyphs = new List<MeasuredGlyph>();
        double rowWidth = 0, rowHeight = 0;
        for (int i = 0; i < measures.Blocks.Length; i++)
        {
            var block = measures.Horizontal[i];
            if (block.Width <= maxWidth)
            {
                Append(block.Glyphs, block.Width, block.Height, FlowGap);
                continue;
            }
            foreach (var word in measures.Blocks[i].Words)
            {
                var run = Measure([word], chars, false);
                if (run.Width <= maxWidth)
                {
                    Append(run.Glyphs, run.Width, run.Height, FlowGap);
                    continue;
                }
                double gap = FlowGap;
                foreach (var glyph in run.Glyphs)
                {
                    double width = chars[glyph.Index].Advance * glyph.Size;
                    AppendGlyph(glyph with { Offset = width / 2 }, width, glyph.Size, gap);
                    gap = 0;
                }
            }
        }
        if (glyphs.Count > 0) rows.Add(new(false, glyphs, rowWidth, rowHeight, 0));
        var result = new List<LayoutGlyph>();
        double top = 0;
        foreach (var row in rows)
        {
            Emit(row, 0, top + row.Height / 2, result);
            top += row.Height + StackGap;
        }
        return new(result, 0);

        void Append(List<MeasuredGlyph> items, double width, double height, double gap)
        {
            double offset = Begin(width, height, gap);
            foreach (var glyph in items) glyphs.Add(glyph with { Offset = glyph.Offset + offset });
        }

        void AppendGlyph(MeasuredGlyph glyph, double width, double height, double gap)
        {
            double offset = Begin(width, height, gap);
            glyphs.Add(glyph with { Offset = glyph.Offset + offset });
        }

        double Begin(double width, double height, double gap)
        {
            if (glyphs.Count > 0 && rowWidth + gap + width > maxWidth)
            {
                rows.Add(new(false, glyphs, rowWidth, rowHeight, 0));
                glyphs = [];
                rowWidth = rowHeight = 0;
            }
            double offset = glyphs.Count > 0 ? rowWidth + gap : 0;
            rowWidth = offset + width;
            rowHeight = Math.Max(rowHeight, height);
            return offset;
        }
    }
}
