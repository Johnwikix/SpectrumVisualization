using System;
using System.Buffers;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Distinct high-chroma swatches from Folia colorExtractor.ts (AGPL-3.0, 581ae3c2).</summary>
internal static class FoliaVibrantPalette
{
    private readonly record struct Candidate(FoliaPaletteColor Color, int Chroma, int Order);

    internal static int Extract(ReadOnlySpan<byte> pixels, Span<FoliaPaletteColor> swatches, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (pixels.IsEmpty || swatches.IsEmpty) return 0;

        // 上游每隔一个像素取样，仅在同步规划期间租用候选色缓冲。
        var candidates = ArrayPool<Candidate>.Shared.Rent((pixels.Length + 7) / 8);
        try
        {
            int count = 0;
            for (int i = 0; i < pixels.Length; i += 8)
            {
                if ((i & 1023) == 0) token.ThrowIfCancellationRequested();
                if (pixels[i + 3] < FoliaPaletteColor.MinimumAlpha) continue;

                FoliaPaletteColor color = FoliaPaletteColor.FromPremultiplied(pixels, i);
                int max = Math.Max(color.Red, Math.Max(color.Green, color.Blue));
                int min = Math.Min(color.Red, Math.Min(color.Green, color.Blue));
                int chroma = max - min;
                double lightness = (max + min) / 2d;
                double saturation = chroma == 0 ? 0 : (double)chroma / (255 - Math.Abs(max + min - 255));
                if ((saturation > .2 && lightness > 30 && lightness < 220) || count < 100)
                {
                    candidates[count] = new(color, chroma, count);
                    count++;
                }
            }

            var sorted = candidates.AsSpan(0, count);
            sorted.Sort(static (a, b) => a.Chroma == b.Chroma ? a.Order.CompareTo(b.Order) : b.Chroma.CompareTo(a.Chroma));
            int selected = 0;
            foreach (var candidate in sorted)
            {
                if (selected == swatches.Length) break;
                if (IsDistinct(candidate.Color, swatches[..selected]))
                    swatches[selected++] = candidate.Color;
            }
            token.ThrowIfCancellationRequested();
            return selected;
        }
        finally
        {
            ArrayPool<Candidate>.Shared.Return(candidates);
        }
    }

    private static bool IsDistinct(FoliaPaletteColor color, ReadOnlySpan<FoliaPaletteColor> selected)
    {
        foreach (var other in selected)
        {
            int red = color.Red - other.Red;
            int green = color.Green - other.Green;
            int blue = color.Blue - other.Blue;
            if (red * red + green * green + blue * blue <= 20 * 20)
                return false;
        }
        return true;
    }
}
