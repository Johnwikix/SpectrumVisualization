using System;
using System.Globalization;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Parser timing and grapheme alignment from the Folia native stage bundle.</summary>
internal static class FoliaNativeStageText
{
    internal readonly record struct Grapheme(string Text, double Start, double End, int Word);

    internal static Grapheme[] Timeline(FoliaLine line, CancellationToken token)
    {
        string[] source = Split(line.Text);
        var result = new Grapheme[source.Length];
        if (source.Length == 0) return result;
        if (line.Words.Length == 0)
        {
            WriteTimed(source, result, line.Start, line.End, source.Length, -1);
            return result;
        }

        int cursor = 0;
        double latestEnd = line.Start;
        for (int wi = 0; wi < line.Words.Length; wi++)
        {
            token.ThrowIfCancellationRequested();
            FoliaWord word = line.Words[wi];
            string[] target = Split(word.Text);
            if (target.Length == 0) continue;
            int start = Find(source, target, cursor);
            if (start < 0) start = cursor;
            int end = Math.Min(start + target.Length, source.Length);
            for (int i = cursor; i < start; i++)
                result[i] = new(source[i], word.Start, word.Start, -1);
            WriteTimed(source.AsSpan(start, end - start), result.AsSpan(start, end - start),
                word.Start, word.End, target.Length, wi);
            for (int i = start; i < end; i++)
                latestEnd = Math.Max(latestEnd, result[i].End);
            cursor = Math.Max(cursor, end);
        }
        for (int i = 0; i < result.Length; i++)
            if (result[i].Text == null)
                result[i] = new(source[i], latestEnd, latestEnd, -1);
        return result;
    }

    internal static string[] Split(string text)
    {
        int[] starts = StringInfo.ParseCombiningCharacters(text);
        var result = new string[starts.Length];
        for (int i = 0; i < result.Length; i++)
            result[i] = text[starts[i]..(i + 1 < starts.Length ? starts[i + 1] : text.Length)];
        return result;
    }

    private static int Find(ReadOnlySpan<string> source, ReadOnlySpan<string> target, int start)
    {
        for (int i = start; i <= source.Length - target.Length; i++)
            if (source.Slice(i, target.Length).SequenceEqual(target)) return i;
        return -1;
    }

    private static void WriteTimed(ReadOnlySpan<string> graphemes, Span<Grapheme> result,
        double start, double end, int units, int word)
    {
        double duration = Math.Max(end - start, 0) / units;
        for (int i = 0; i < result.Length; i++)
            result[i] = new(graphemes[i], start + duration * i, i == units - 1 ? end : start + duration * (i + 1), word);
    }

    internal static double RenderEnd(FoliaLine line)
    {
        // 规划器的时间运算保留双精度，至绘制边界再使用 Float32。
        double duration = Math.Max(line.End - line.Start, 0);
        if (duration < .10) return Math.Max(line.End, line.Start + .067);
        bool shortLine = duration < .18;
        double exit = shortLine ? Math.Clamp(duration * .22, .03, .04) : Math.Clamp(Math.Max(duration, .12) * .18, .18, .32);
        double last = line.Words.Length == 0 ? line.End : line.Words[^1].End;
        double pass = Math.Max(last, line.Start) + (shortLine ? .03 : .06);
        double exitStart = Math.Max(pass, line.End - exit);
        if (shortLine) exitStart = Math.Max(line.Start + Math.Clamp(duration * .45, .045, .06) + .01, exitStart);
        return Math.Max(line.End, exitStart + exit);
    }

    internal struct Random(uint seed)
    {
        private const uint Step = 0x6d2b79f5u;
        private uint _state = seed;

        internal double Between(double min, double max) => min + Next() * (max - min);
        internal int Sign() => Next() < .5 ? -1 : 1;

        internal double Next()
        {
            unchecked
            {
                uint value = _state += Step;
                value = (value ^ (value >> 15)) * (1 | value);
                value = (value + (value ^ (value >> 7)) * (61 | value)) ^ value;
                return (value ^ (value >> 14)) / 4294967296d;
            }
        }
    }
}
