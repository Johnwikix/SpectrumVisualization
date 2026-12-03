using System;

namespace WinExSpectrumTest.Effects.Folia;

internal readonly record struct FoliaThemeHsl(double Hue, double Saturation, double Lightness);

/// <summary>HSL and display contrast from Folia themeColorMath.ts (AGPL-3.0, 581ae3c2).</summary>
internal static class FoliaThemeColorMath
{
    internal static double NormalizeHue(double hue) => ((hue % 360) + 360) % 360;

    internal static double HueDistance(double a, double b)
    {
        double distance = Math.Abs(NormalizeHue(a) - NormalizeHue(b));
        return Math.Min(distance, 360 - distance);
    }

    internal static FoliaThemeHsl ToHsl(FoliaPaletteColor color)
    {
        double red = color.Red / 255d, green = color.Green / 255d, blue = color.Blue / 255d;
        double max = Math.Max(red, Math.Max(green, blue));
        double min = Math.Min(red, Math.Min(green, blue));
        double delta = max - min;
        double lightness = (max + min) / 2;
        if (delta == 0) return new(0, 0, lightness);

        double saturation = delta / (1 - Math.Abs(2 * lightness - 1));
        double hue;
        if (max == red) hue = ((green - blue) / delta) % 6;
        else if (max == green) hue = (blue - red) / delta + 2;
        else hue = (red - green) / delta + 4;
        return new(NormalizeHue(hue * 60), Math.Clamp(saturation, 0, 1), Math.Clamp(lightness, 0, 1));
    }

    internal static FoliaPaletteColor ToRgb(FoliaThemeHsl hsl)
    {
        double hue = NormalizeHue(hsl.Hue);
        double saturation = Math.Clamp(hsl.Saturation, 0, 1);
        double lightness = Math.Clamp(hsl.Lightness, 0, 1);
        double chroma = (1 - Math.Abs(2 * lightness - 1)) * saturation;
        double secondary = chroma * (1 - Math.Abs(((hue / 60) % 2) - 1));
        double offset = lightness - chroma / 2;

        var (red, green, blue) = ((int)Math.Floor(hue / 60) % 6) switch
        {
            0 => (chroma, secondary, 0d),
            1 => (secondary, chroma, 0d),
            2 => (0d, chroma, secondary),
            3 => (0d, secondary, chroma),
            4 => (secondary, 0d, chroma),
            _ => (chroma, 0d, secondary),
        };
        return new(RoundChannel((red + offset) * 255), RoundChannel((green + offset) * 255),
            RoundChannel((blue + offset) * 255));
    }

    private static byte RoundChannel(double value)
    {
        // Match Math.round at half values and at doubles immediately below a half.
        double lower = Math.Floor(value);
        return (byte)Math.Clamp(value - lower >= .5 ? lower + 1 : lower, 0, 255);
    }

    private static double Luminance(FoliaPaletteColor color) =>
        .2126 * Linear(color.Red) + .7152 * Linear(color.Green) + .0722 * Linear(color.Blue);

    private static double Linear(byte channel)
    {
        double normalized = channel / 255d;
        return normalized <= .03928
            ? normalized / 12.92
            : Math.Pow((normalized + .055) / 1.055, 2.4);
    }

    internal static double Contrast(FoliaPaletteColor foreground, FoliaPaletteColor background) =>
        Contrast(Luminance(foreground), Luminance(background));

    private static double Contrast(double a, double b) => (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);

    internal static FoliaPaletteColor AdjustContrast(FoliaPaletteColor color, FoliaPaletteColor background, double minimum)
    {
        // The source quantizes to hex before solving and after each lightness step.
        FoliaThemeHsl hsl = ToHsl(color);
        double backgroundLuminance = Luminance(background);
        int direction = backgroundLuminance > .35 ? -1 : 1;
        FoliaPaletteColor best = ToRgb(hsl);
        double bestRatio = Contrast(Luminance(best), backgroundLuminance);
        for (int step = 0; step <= 50; step++)
        {
            double lightness = Math.Clamp(hsl.Lightness + direction * .02 * step, 0, 1);
            FoliaPaletteColor candidate = ToRgb(hsl with { Lightness = lightness });
            double ratio = Contrast(Luminance(candidate), backgroundLuminance);
            if (ratio > bestRatio)
            {
                bestRatio = ratio;
                best = candidate;
            }
            if (ratio >= minimum) return candidate;
            if (step > 0 && (lightness == 0 || lightness == 1)) break;
        }
        return best;
    }
}
