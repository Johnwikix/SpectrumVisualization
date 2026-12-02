using System;
using System.Threading;
using Jint;
using Jint.Native;
using Jint.Native.Object;
using Jint.Runtime.Interop;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Samples the original Fume camera once per playback tick using the prepared article's typography.</summary>
internal static class FoliaFumeCameraSamples
{
    private readonly record struct Point(double X, double Y);
    private readonly record struct Row(int Start, int End, double Left, double Top, double Width, int GlyphCount, double[] PrefixWidths);
    private readonly record struct Word(int Start, int End, double BeginsAt, double EndsAt, double[] Syllables);
    private sealed record Block(double X, double Y, double Width, double Height, double LineHeight, double BeginsAt, double EndsAt,
        int Graphemes, Row[] Rows, Word[] Words);

    internal static void Install(Engine engine, CancellationToken token) => engine.SetValue("nativeFumeCamera",
        new ClrFunction(engine, "nativeFumeCamera", (_, args) => Sample(engine, args, token)));

    private static JsValue Sample(Engine engine, JsValue[] args, CancellationToken token)
    {
        var source = args[0].AsArray();
        var lines = args[1].AsArray();
        var blocks = new Block[source.Length];
        var byLine = new Block?[lines.Length];
        var starts = new double[lines.Length];
        for (uint i = 0; i < lines.Length; i++)
            starts[i] = Number(lines.Get(i).AsObject(), "startTime");
        for (uint i = 0; i < source.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var input = source.Get(i).AsObject();
            var line = input.Get("line").AsObject();
            var block = new Block(Number(input, "x"), Number(input, "y"), Number(input, "width"), Number(input, "height"),
                Number(input, "lineHeight"), Number(line, "startTime"), Number(line, "endTime"),
                (int)input.Get("graphemes").AsArray().Length, ReadRows(input), ReadWords(input));
            blocks[i] = block;
            byLine[(int)Number(input, "sourceLineIndex")] = block;
        }
        if (blocks.Length == 0) return new JsArray(engine, []);

        double lastEnd = args[5].AsNumber();
        double targetHeight = Clamp(Math.Max(Math.Min(args[3].AsNumber(), args[4].AsNumber()), 1) * .115, 64, 124);
        var frames = new JsValue[checked((int)Math.Ceiling(args[2].AsNumber() * 20) + 1)];
        int lineIndex = -1;
        for (int i = 0; i < frames.Length; i++)
        {
            if ((i & 127) == 0) token.ThrowIfCancellationRequested();
            double time = i / 20d;
            while (lineIndex + 1 < starts.Length && starts[lineIndex + 1] <= time) lineIndex++;
            var block = (lineIndex >= 0 ? byLine[lineIndex] : null) ?? FocusBlock(blocks, lastEnd, time);
            var point = FocusPoint(block, Printed(block, time, discrete: false));
            double scale = Clamp(targetHeight / Math.Max(block.LineHeight, 1), .88, 2.2);
            frames[i] = new JsArray(engine, [(JsValue)point.X, (JsValue)point.Y, (JsValue)scale]);
        }
        return new JsArray(engine, frames);
    }

    private static Row[] ReadRows(ObjectInstance block)
    {
        var source = block.Get("renderLines").AsArray();
        var rows = new Row[source.Length];
        for (uint i = 0; i < source.Length; i++)
        {
            var row = source.Get(i).AsObject();
            var sourceWidths = row.Get("nativeFocusWidths").AsArray();
            var widths = new double[sourceWidths.Length];
            for (uint j = 0; j < sourceWidths.Length; j++) widths[j] = sourceWidths.Get(j).AsNumber();
            rows[i] = new((int)Number(row, "start"), (int)Number(row, "end"), Number(row, "left"), Number(row, "top"),
                Number(row, "width"), (int)row.Get("glyphOffsets").AsArray().Length, widths);
        }
        return rows;
    }

    private static Word[] ReadWords(ObjectInstance block)
    {
        var source = block.Get("wordRanges").AsArray();
        var words = new Word[source.Length];
        for (uint i = 0; i < source.Length; i++)
        {
            var range = source.Get(i).AsObject();
            var word = range.Get("word").AsObject();
            int start = (int)Number(range, "start"), end = (int)Number(range, "end");
            double[] syllables = [];
            if (word.Get("syllables") is JsArray { Length: > 0 })
            {
                var timings = range.Get("graphemeTimings").AsArray();
                syllables = new double[Math.Min((int)timings.Length, Math.Max(0, end - start))];
                for (uint j = 0; j < syllables.Length; j++) syllables[j] = Number(timings.Get(j).AsObject(), "startTime");
            }
            words[i] = new(start, end, Number(word, "startTime"), Number(word, "endTime"), syllables);
        }
        return words;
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
        if (word.Syllables.Length == 0)
            return progress >= 1 ? length : Clamp(Math.Floor(progress * length + .2), progress > 0 ? 1 : 0, length);
        if (time >= word.EndsAt) return length;
        int printed = 0;
        for (int i = 0; i < word.Syllables.Length; i++)
            if (time >= word.Syllables[i]) printed = i + 1;
        return printed;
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
        double advance = local >= row.GlyphCount || whole == row.End ? 0
            : Math.Max((local + 1 < row.GlyphCount ? row.PrefixWidths[local + 1] : row.Width) - width, 0);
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
    private static double Number(ObjectInstance source, string name) => source.Get(name).AsNumber();
}
