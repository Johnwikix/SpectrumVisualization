using System;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Samples the original Fume camera once per playback tick using the prepared article's typography.</summary>
internal static class FoliaFumeCameraSamples
{
    private readonly record struct Point(double X, double Y);
    internal readonly record struct Row(int Start, int End, double Left, double Top, double Width, double[] PrefixWidths);
    internal readonly record struct Word(int Start, int End, double BeginsAt, double EndsAt);
    internal sealed record Block(int Line, double X, double Y, double Width, double Height, double Font, double LineHeight, bool Hero, double BeginsAt, double EndsAt,
        int Graphemes, Row[] Rows, Word[] Words);

    internal static Vector3[] Sample(Block[] blocks, FoliaPreparedLine[] lines, double width, double height, CancellationToken token)
    {
        if (blocks.Length == 0) return [];
        var byLine = new Block?[lines.Length];
        foreach (var block in blocks)
            byLine[block.Line] = block;
        var chronological = new Block[blocks.Length];
        double end = double.NegativeInfinity;
        int index = 0;
        for (int i = 0; i < byLine.Length; i++)
        {
            end = Math.Max(end, lines[i].Source.End);
            if (byLine[i] is { } block)
                chronological[index++] = block;
        }
        double lastEnd = FoliaNativeStageText.RenderEnd(lines[chronological[^1].Line].Source);
        double targetHeight = Clamp(Math.Max(Math.Min(width, height), 1) * .115, 64, 124);
        var frames = new Vector3[checked((int)Math.Ceiling((end + 4) * 20) + 1)];
        int lineIndex = -1;
        for (int i = 0; i < frames.Length; i++)
        {
            if ((i & 127) == 0) token.ThrowIfCancellationRequested();
            double time = i / 20d;
            while (lineIndex + 1 < lines.Length && lines[lineIndex + 1].Source.Start <= time) lineIndex++;
            var block = (lineIndex >= 0 ? byLine[lineIndex] : null) ?? FocusBlock(chronological, lastEnd, time);
            var point = FocusPoint(block, Printed(block, time, discrete: false));
            double scale = Clamp(targetHeight / Math.Max(block.LineHeight, 1), .88, 2.2);
            frames[i] = new(FoliaPlanNumber.ToSingle(point.X), FoliaPlanNumber.ToSingle(point.Y), FoliaPlanNumber.ToSingle(scale));
        }
        return frames;
    }

    private static Block FocusBlock(Block[] blocks, double lastEnd, double time)
    {
        if (time >= lastEnd) return blocks[^1];
        for (int i = blocks.Length - 1; i >= 0; i--)
            if (Printed(blocks[i], time, discrete: true) > 0) return blocks[i];
        return blocks[0];
    }

    private static double Printed(Block block, double time, bool discrete)
    {
        if (time < block.BeginsAt || block.Graphemes == 0) return 0;
        if (time >= block.EndsAt) return block.Graphemes;
        if (block.Words.Length == 0)
        {
            double progress = Clamp((time - block.BeginsAt) / Math.Max(block.EndsAt - block.BeginsAt, .12), 0, 1);
            double position = progress * block.Graphemes;
            return Clamp(discrete ? Math.Floor(position + (progress > 0 ? 1 : 0)) : position, 0, block.Graphemes);
        }

        double printed = 0;
        foreach (ref readonly var word in block.Words.AsSpan())
        {
            if (!discrete && time < word.BeginsAt) break;
            int length = Math.Max(0, word.End - word.Start);
            double progress = word.EndsAt <= word.BeginsAt ? (time >= word.EndsAt ? 1 : 0)
                : Clamp((time - word.BeginsAt) / Math.Max(word.EndsAt - word.BeginsAt, .08), 0, 1);
            double partial = discrete ? PrintedSyllables(word, time, length, progress) : progress * length;
            printed = word.Start + partial;
            if (discrete ? partial < word.End - word.Start : progress < 1) break;
        }
        return Clamp(printed, 0, block.Graphemes);
    }

    private static double PrintedSyllables(in Word word, double time, int length, double progress)
    {
        if (time < word.BeginsAt || length == 0) return 0;
        return progress >= 1 ? length : Clamp(Math.Floor(progress * length + .2), progress > 0 ? 1 : 0, length);
    }

    private static Point FocusPoint(Block block, double offset)
    {
        var rows = block.Rows;
        if (rows.Length == 0) return new(block.X + block.Width * .5, block.Y + block.Height * .5);
        int row = 0;
        while (row < rows.Length - 1 && offset > rows[row].End) row++;
        var point = OnRow(block, rows[row], offset);
        const double blendWindow = .7;
        if (row > 0 && offset < rows[row].Start + blendWindow)
            return Blend(point, OnRow(block, rows[row - 1], rows[row - 1].End), 1 - (offset - rows[row - 1].End) / blendWindow);
        if (row < rows.Length - 1 && offset > rows[row].End - blendWindow)
            return Blend(point, OnRow(block, rows[row + 1], rows[row + 1].Start), (offset - (rows[row].End - blendWindow)) / blendWindow);
        return point;
    }

    private static Point OnRow(Block block, in Row row, double offset)
    {
        double clamped = Clamp(offset, row.Start, row.End);
        int whole = (int)Math.Floor(clamped);
        int local = whole - row.Start;
        double width = row.PrefixWidths[local];
        double advance = whole == row.End ? 0 : Math.Max(row.PrefixWidths[local + 1] - width, 0);
        double left = block.X + row.Left;
        return new(Clamp(left + width + advance * (clamped - whole), left, left + row.Width), block.Y + row.Top + block.LineHeight * .5);
    }

    private static Point Blend(Point from, Point to, double value)
    {
        double t = Clamp(value, 0, 1);
        double eased = t < .5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
        return new(from.X + (to.X - from.X) * eased, from.Y + (to.Y - from.Y) * eased);
    }

    private static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(maximum, value));
}
