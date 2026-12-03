using System;
using System.Buffers;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Population-weighted median cut from Folia colorPalette.ts (AGPL-3.0).</summary>
internal static class FoliaRepresentativePalette
{
    private const int BinCount = 16 * 16 * 16;

    private struct WeightedColor(int red, int green, int blue, int weight)
    {
        internal int Red = red;
        internal int Green = green;
        internal int Blue = blue;
        internal int Weight = weight;

        internal readonly int Channel(int channel) => channel switch { 0 => Red, 1 => Green, _ => Blue };

        // Positive integer ratios round toward the higher channel at exact half values.
        internal readonly FoliaPaletteColor Average() =>
            new((byte)((Red + Weight / 2) / Weight), (byte)((Green + Weight / 2) / Weight),
                (byte)((Blue + Weight / 2) / Weight));
    }

    private readonly record struct Bucket(int Start, int Length, int Weight);

    internal static int Extract(ReadOnlySpan<byte> pixels, Span<FoliaPaletteColor> swatches, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (pixels.IsEmpty || swatches.IsEmpty) return 0;

        // 直方图与稳定排序共用一个租用缓冲，返回的色板不依赖池内存。
        int capacity = Math.Min(pixels.Length / 4, BinCount);
        var storage = ArrayPool<WeightedColor>.Shared.Rent(capacity * 2);
        try
        {
            Span<WeightedColor> colors = storage.AsSpan(0, capacity);
            int colorCount = BuildHistogram(pixels, colors, token, out int weight);
            token.ThrowIfCancellationRequested();
            if (colorCount == 0) return 0;

            Span<Bucket> buckets = stackalloc Bucket[Math.Min(6, swatches.Length)];
            buckets[0] = new(0, colorCount, weight);
            int bucketCount = 1;
            while (bucketCount < Math.Min(buckets.Length, colorCount))
            {
                token.ThrowIfCancellationRequested();
                int bestIndex = -1, channel = 0;
                double bestScore = -1;
                for (int i = 0; i < bucketCount; i++)
                {
                    Bucket bucket = buckets[i];
                    if (bucket.Length < 2) continue;
                    int range = WidestChannel(colors.Slice(bucket.Start, bucket.Length), out int widest);
                    double score = range * Math.Sqrt(bucket.Weight);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestIndex = i;
                        channel = widest;
                    }
                }
                if (bestIndex < 0) break;

                Bucket current = buckets[bestIndex];
                Span<WeightedColor> ordered = colors.Slice(current.Start, current.Length);
                SortByChannel(ordered, storage.AsSpan(capacity, ordered.Length), channel);
                int leftWeight = 0, leftCount = 0;
                while (leftCount < ordered.Length - 1)
                {
                    leftWeight += ordered[leftCount++].Weight;
                    if (leftWeight >= current.Weight / 2d) break;
                }
                buckets[(bestIndex + 1)..bucketCount].CopyTo(buckets[(bestIndex + 2)..]);
                buckets[bestIndex] = new(current.Start, leftCount, leftWeight);
                buckets[bestIndex + 1] = new(current.Start + leftCount, current.Length - leftCount, current.Weight - leftWeight);
                bucketCount++;
            }

            // Equal populations stay in the order created by the left/right bucket splits.
            for (int i = 1; i < bucketCount; i++)
            {
                Bucket bucket = buckets[i];
                int j = i;
                while (j > 0 && buckets[j - 1].Weight < bucket.Weight)
                {
                    buckets[j] = buckets[j - 1];
                    j--;
                }
                buckets[j] = bucket;
            }
            for (int i = 0; i < bucketCount; i++)
            {
                Bucket bucket = buckets[i];
                var total = new WeightedColor(0, 0, 0, bucket.Weight);
                foreach (var color in colors.Slice(bucket.Start, bucket.Length))
                {
                    total.Red += color.Red * color.Weight;
                    total.Green += color.Green * color.Weight;
                    total.Blue += color.Blue * color.Weight;
                }
                swatches[i] = total.Average();
            }
            token.ThrowIfCancellationRequested();
            return bucketCount;
        }
        finally
        {
            ArrayPool<WeightedColor>.Shared.Return(storage);
        }
    }

    private static int BuildHistogram(ReadOnlySpan<byte> pixels, Span<WeightedColor> colors,
        CancellationToken token, out int weight)
    {
        // Slots point into first-occurrence order, matching iteration over the source Map.
        Span<ushort> bins = stackalloc ushort[BinCount];
        bins.Clear();
        int count = 0;
        weight = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if ((i & 1023) == 0) token.ThrowIfCancellationRequested();
            if (pixels[i + 3] < FoliaPaletteColor.MinimumAlpha) continue;
            FoliaPaletteColor color = FoliaPaletteColor.FromPremultiplied(pixels, i);
            int key = ((color.Red >> 4) << 8) | ((color.Green >> 4) << 4) | (color.Blue >> 4);
            int slot = bins[key] - 1;
            if (slot < 0)
            {
                colors[count++] = new(color.Red, color.Green, color.Blue, 1);
                bins[key] = (ushort)count;
            }
            else
            {
                ref WeightedColor total = ref colors[slot];
                total.Red += color.Red;
                total.Green += color.Green;
                total.Blue += color.Blue;
                total.Weight++;
            }
            weight++;
        }
        for (int i = 0; i < count; i++)
        {
            ref WeightedColor total = ref colors[i];
            FoliaPaletteColor average = total.Average();
            total = new(average.Red, average.Green, average.Blue, total.Weight);
        }
        return count;
    }

    private static int WidestChannel(ReadOnlySpan<WeightedColor> colors, out int channel)
    {
        int minR = 255, minG = 255, minB = 255, maxR = 0, maxG = 0, maxB = 0;
        foreach (var color in colors)
        {
            minR = Math.Min(minR, color.Red);
            minG = Math.Min(minG, color.Green);
            minB = Math.Min(minB, color.Blue);
            maxR = Math.Max(maxR, color.Red);
            maxG = Math.Max(maxG, color.Green);
            maxB = Math.Max(maxB, color.Blue);
        }
        int red = maxR - minR, green = maxG - minG, blue = maxB - minB;
        channel = red >= green && red >= blue ? 0 : green >= blue ? 1 : 2;
        return Math.Max(red, Math.Max(green, blue));
    }

    private static void SortByChannel(Span<WeightedColor> colors, Span<WeightedColor> scratch, int channel)
    {
        // Equal channels must retain the order of this bucket, including earlier splits.
        Span<int> offsets = stackalloc int[256];
        offsets.Clear();
        foreach (var color in colors)
            offsets[color.Channel(channel)]++;

        int start = 0;
        for (int i = 0; i < offsets.Length; i++)
        {
            int count = offsets[i];
            offsets[i] = start;
            start += count;
        }
        foreach (var color in colors)
            scratch[offsets[color.Channel(channel)]++] = color;
        scratch.CopyTo(colors);
    }
}
