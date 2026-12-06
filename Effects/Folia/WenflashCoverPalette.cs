using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Zilux2's Windows cover-colors quantizer for the local SMTC image.</summary>
internal static class WenflashCoverPalette
{
    internal static Vector3[] Extract(FoliaSong song, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        int sourceWidth = song.CoverWidth, sourceHeight = song.CoverHeight;
        var rgba = song.CoverRgba;
        if (sourceWidth <= 0 || sourceHeight <= 0 || (long)sourceWidth * sourceHeight * 4 != rgba.Length)
            return [];

        double scale = 40d / Math.Max(sourceWidth, sourceHeight);
        int width = Math.Max(1, (int)Math.Round(sourceWidth * scale));
        int height = Math.Max(1, (int)Math.Round(sourceHeight * scale));
        var buckets = new Dictionary<int, (int Count, int R, int G, int B)>();
        for (int y = 0; y < height; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < width; x++)
            {
                var pixel = AreaPixel(rgba, sourceWidth, sourceHeight, x, y, width, height);
                int r = (int)pixel.X, g = (int)pixel.Y, b = (int)pixel.Z;
                double luminance = .299 * r + .587 * g + .114 * b;
                if (pixel.W < 128 || luminance < 26 || luminance > 232 || Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) < 10)
                    continue;
                int key = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
                buckets.TryGetValue(key, out var bucket);
                buckets[key] = (bucket.Count + 1, bucket.R + r, bucket.G + g, bucket.B + b);
            }
        }

        // The host ranks by 5-bit bucket coverage and preserves encounter order for ties.
        // Wenflash consumes only the first three of the returned host colors.
        Span<(double R, double G, double B)> picked = stackalloc (double, double, double)[3];
        int count = 0;
        foreach (var bucket in buckets.Values.OrderByDescending(bucket => bucket.Count))
        {
            double r = (double)bucket.R / bucket.Count, g = (double)bucket.G / bucket.Count, b = (double)bucket.B / bucket.Count;
            bool distinct = true;
            foreach (var previous in picked[..count])
            {
                if (Math.Abs(previous.R - r) + Math.Abs(previous.G - g) + Math.Abs(previous.B - b) >= 44) continue;
                distinct = false;
                break;
            }
            if (!distinct) continue;
            picked[count++] = (r, g, b);
            if (count == picked.Length) break;
        }
        if (count == 0) return [];
        if (count == 1) picked[count++] = Shift(picked[0], 26, .9, 1.14);
        if (count == 2) picked[count] = Shift(picked[0], -30, .92, .8);
        return [ToSrgb(picked[0]), ToSrgb(picked[1]), ToSrgb(picked[2])];
    }

    private static Vector4 AreaPixel(ReadOnlySpan<byte> pixels, int sourceWidth, int sourceHeight, int x, int y, int width, int height)
    {
        // WPF's TransformedBitmap uses WIC Fant area sampling. Partition the
        // destination footprint into source pixel coverage in each dimension.
        int left = x * sourceWidth, right = (x + 1) * sourceWidth;
        int top = y * sourceHeight, bottom = (y + 1) * sourceHeight;
        double red = 0, green = 0, blue = 0, opacity = 0;
        for (int row = top / height; row * height < bottom; row++)
        {
            int yWeight = Math.Min(bottom, (row + 1) * height) - Math.Max(top, row * height);
            for (int column = left / width; column * width < right; column++)
            {
                int xWeight = Math.Min(right, (column + 1) * width) - Math.Max(left, column * width);
                int weight = xWeight * yWeight;
                int offset = (row * sourceWidth + column) * 4;
                red += pixels[offset] * weight;
                green += pixels[offset + 1] * weight;
                blue += pixels[offset + 2] * weight;
                opacity += pixels[offset + 3] * weight;
            }
        }
        double area = (double)sourceWidth * sourceHeight;
        return new((float)Math.Round(red / area), (float)Math.Round(green / area), (float)Math.Round(blue / area), (float)Math.Round(opacity / area));
    }

    private static (double R, double G, double B) Shift((double R, double G, double B) color, double degrees, double saturationScale, double valueScale)
    {
        var (r, g, b) = color;
        double maximum = Math.Max(r, Math.Max(g, b));
        double delta = maximum - Math.Min(r, Math.Min(g, b));
        double hue = 0;
        if (delta > .0001)
        {
            if (Math.Abs(maximum - r) < .0001) hue = 60 * (((g - b) / delta) % 6);
            else if (Math.Abs(maximum - g) < .0001) hue = 60 * ((b - r) / delta + 2);
            else hue = 60 * ((r - g) / delta + 4);
        }
        hue = ((hue + degrees) % 360 + 360) % 360;
        double saturation = maximum <= 0 ? 0 : delta / maximum * saturationScale;
        double value = Math.Min(255, maximum * valueScale), chroma = value * saturation;
        double x = chroma * (1 - Math.Abs(hue / 60 % 2 - 1)), minimum = value - chroma;
        var (red, green, blue) = hue switch
        {
            < 60 => (chroma, x, 0d),
            < 120 => (x, chroma, 0d),
            < 180 => (0d, chroma, x),
            < 240 => (0d, x, chroma),
            < 300 => (x, 0d, chroma),
            _ => (chroma, 0d, x)
        };
        return (red + minimum, green + minimum, blue + minimum);
    }

    private static Vector3 ToSrgb((double R, double G, double B) color) =>
        new((float)(Math.Round(color.R) / 255), (float)(Math.Round(color.G) / 255), (float)(Math.Round(color.B) / 255));
}
