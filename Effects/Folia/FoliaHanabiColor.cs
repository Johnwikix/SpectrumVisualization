using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal readonly record struct FoliaHanabiColorPalette(int Ink, int Paper, int Accent, int Glow, int[] Blocks, int[] Sparks);

/// <summary>Hanabi mixed palette and glyph contrast from Folia 6ee9404f (AGPL-3.0).</summary>
internal static class FoliaHanabiColor
{
    private const int Dark = 0x2b1f3d, White = 0xffffff;
    private readonly record struct Role(int[] Blocks, int[] Sparks, int Accent, int Glow);
    private readonly record struct Hsl(double Hue, double Saturation, double Lightness);
    private static readonly Role[] Roles =
    [
        new([0x1d2b7a, 0xd62f74, 0x5b3cc4], [0xffd166, 0xff6fa5, 0x7bdff2, 0xffffff, 0xb79cff], 0xffd166, 0xffe3a3),
        new([0xe60033, 0x1e50a2, 0xd9480f], [0xffcc1a, 0xff3355, 0x3cc8ff, 0x6dff9a, 0xffffff], 0xffc400, 0xffa24a),
        new([0xff9ec0, 0x8fd8ff, 0xfff08a], [0xffc4e1, 0xa8e8ff, 0xfff5b0, 0xd4bfff], 0xff7fb2, 0xfff0f6),
        new([0xf4f1ea, 0xc9c3b3], [0xffffff, 0xe8e2d0, 0xfff3d6], 0xffffff, 0xfff7e6),
        new([0xf2b01e, 0xffd970, 0xfff1c9], [0xffd36e, 0xffae3b, 0xfff1c1, 0xff8a3d], 0xffc94a, 0xffcf70),
        new([0xff2bd6, 0x00e5ff, 0x7a2cff], [0xff2bd6, 0x00f0ff, 0xb8ff1f, 0xffffff, 0x8f6bff], 0x00f0ff, 0xff6bf0),
        new([0xff5f9e, 0xfff4f8, 0xffb8d2], [0xffb7d5, 0xffffff, 0xff6fae, 0xffe0ec], 0xff4f93, 0xffd6e8),
        new([0xff7eb6, 0x7fd8ff, 0xffe066], [0xffb3d9, 0xa0f0ff, 0xfff3a0, 0xd9b8ff, 0xffffff], 0xff5fa2, 0xffd1e8),
        new([0x0a5cff, 0x00c2b8, 0xeaf6ff], [0x5ce1ff, 0x2bffd5, 0xffffff, 0x4d86ff], 0x5ce1ff, 0xa8f0ff),
    ];

    internal static FoliaHanabiColorPalette Resolve(string role, ReadOnlySpan<Vector3> theme)
    {
        int index = role switch
        {
            "festival" => 1, "pastel" => 2, "mono" => 3, "gold" => 4, "neon" => 5,
            "sakura" => 6, "kawaii" => 7, "ocean" => 8, _ => 0,
        };
        Role basis = Roles[index];
        int accent = Pack(theme[3]);
        Hsl target = ToHsl(accent);
        if (target.Saturation >= .2)
        {
            // Mixed mode only consumes the first themed block/spark, the themed accent and the leaned role glow.
            int block = Vivid(accent, .55, .3, .7), spark = Vivid(accent, .6, .58, .8);
            int[] blocks = new int[basis.Blocks.Length], sparks = new int[basis.Sparks.Length];
            blocks[0] = block;
            sparks[0] = spark;
            for (int i = 1; i < blocks.Length; i++) blocks[i] = Lean(basis.Blocks[i], target.Hue);
            for (int i = 1; i < sparks.Length; i++) sparks[i] = Lean(basis.Sparks[i], target.Hue);
            basis = new(blocks, sparks, spark, Lean(basis.Glow, target.Hue));
        }

        int paper = Luminance(Pack(theme[0])) > .4 ? Dark : White;
        double worstDark = double.PositiveInfinity, worstLight = double.PositiveInfinity;
        foreach (int block in basis.Blocks)
        {
            worstDark = Math.Min(worstDark, Contrast(block, Dark));
            worstLight = Math.Min(worstLight, Contrast(block, White));
        }
        int ink = worstDark >= worstLight ? Dark : White;
        var separated = new int[basis.Blocks.Length];
        for (int i = 0; i < separated.Length; i++) separated[i] = Separate(basis.Blocks[i], ink);
        return new(ink, paper, basis.Accent, basis.Glow, separated, basis.Sparks);
    }

    internal static (int Ink, int Sung, int Flash, int Back) Glyph(in FoliaHanabiColorPalette palette, int basis, int under)
    {
        int ink = EnsureContrast(basis, under, 3);
        int sung = -1;
        if (Contrasts(palette.Accent)) sung = palette.Accent;
        else
        {
            foreach (int spark in palette.Sparks)
                if (Contrasts(spark)) { sung = spark; break; }
        }
        if (sung < 0) sung = Contrasts(palette.Glow) ? palette.Glow : EnsureContrast(palette.Accent, under, 3);
        return (ink, sung, EnsureContrast(palette.Glow, under, 2),
            EnsureContrast(palette.Sparks.Length > 0 ? palette.Sparks[0] : palette.Accent, under, 2));

        bool Contrasts(int color) => Contrast(color, under) >= 3 && Contrast(color, ink) >= 1.3;
    }

    internal static int Backdrop(in FoliaHanabiColorPalette palette) => Luminance(palette.Paper) > .5 ? 0x0b0d24 : 0xf3efe9;

    internal static int Pack(Vector3 color) => ((int)MathF.Round(color.X * 255) << 16) |
        ((int)MathF.Round(color.Y * 255) << 8) | (int)MathF.Round(color.Z * 255);

    internal static int Mix(int a, int b, double ratio)
    {
        double k = Math.Clamp(ratio, 0, 1);
        int r = Round(Red(a) + (Red(b) - Red(a)) * k);
        int g = Round(Green(a) + (Green(b) - Green(a)) * k);
        int blue = Round(Blue(a) + (Blue(b) - Blue(a)) * k);
        return r << 16 | g << 8 | blue;
    }

    private static int Red(int packed) => (packed >> 16) & 255;
    private static int Green(int packed) => (packed >> 8) & 255;
    private static int Blue(int packed) => packed & 255;

    internal static int Round(double value)
    {
        double lower = Math.Floor(value);
        return (int)(value - lower >= .5 ? lower + 1 : lower);
    }

    private static int Lean(int color, double target)
    {
        Hsl hsl = ToHsl(color);
        if (hsl.Saturation < .05) return color;
        double delta = target - hsl.Hue;
        if (delta > .5) delta -= 1;
        if (delta < -.5) delta += 1;
        return ToHex(hsl with { Hue = (hsl.Hue + delta * .4 + 1) % 1 });
    }

    private static int Vivid(int color, double saturation, double min, double max)
    {
        Hsl hsl = ToHsl(color);
        return ToHex(hsl with { Saturation = hsl.Saturation < .05 ? hsl.Saturation : Math.Max(hsl.Saturation, saturation),
            Lightness = Math.Clamp(hsl.Lightness, min, max) });
    }

    private static Hsl ToHsl(int color)
    {
        double r = Red(color) / 255d, g = Green(color) / 255d, b = Blue(color) / 255d;
        double max = Math.Max(Math.Max(r, g), b), min = Math.Min(Math.Min(r, g), b), light = (max + min) / 2;
        if (max == min) return new(0, 0, light);
        double delta = max - min;
        double saturation = light > .5 ? delta / (2 - max - min) : delta / (max + min);
        double hue = max == r ? (g - b) / delta + (g < b ? 6 : 0) : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
        return new(hue / 6, saturation, light);
    }

    private static int ToHex(Hsl hsl)
    {
        double l = hsl.Lightness, s = hsl.Saturation;
        int r, g, b;
        if (s == 0)
        {
            r = g = b = Round(Math.Clamp(l, 0, 1) * 255);
        }
        else
        {
            double q = l < .5 ? l * (1 + s) : l + s - l * s;
            double p = 2 * l - q;
            r = Channel(hsl.Hue + 1d / 3);
            g = Channel(hsl.Hue);
            b = Channel(hsl.Hue - 1d / 3);

            int Channel(double value)
            {
                double t = value < 0 ? value + 1 : value > 1 ? value - 1 : value;
                double channel = t < 1d / 6 ? p + (q - p) * 6 * t : t < .5 ? q : t < 2d / 3 ? p + (q - p) * (2d / 3 - t) * 6 : p;
                return Round(Math.Clamp(channel, 0, 1) * 255);
            }
        }
        return r << 16 | g << 8 | b;
    }

    private static double Luminance(int color) => .2126 * Linear(Red(color)) + .7152 * Linear(Green(color)) + .0722 * Linear(Blue(color));

    private static double Linear(int channel)
    {
        double v = channel / 255d;
        return v <= .03928 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
    }

    private static double Contrast(int a, int b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }

    private static int Separate(int block, int ink)
    {
        if (Contrast(block, ink) >= 3.2) return block;
        Hsl hsl = ToHsl(block);
        bool darker = Luminance(ink) > .5;
        for (int step = 1; step <= 20; step++)
        {
            double lightness = darker ? hsl.Lightness - step * .04 : hsl.Lightness + step * .04;
            int next = ToHex(hsl with { Lightness = Math.Clamp(lightness, 0, 1) });
            if (Contrast(next, ink) >= 3.2) return next;
        }
        return darker ? 0 : White;
    }

    private static int EnsureContrast(int color, int against, double minimum)
    {
        if (Contrast(color, against) >= minimum) return color;
        Hsl hsl = ToHsl(color);
        int first = Luminance(against) > .18 ? -1 : 1;
        ReadOnlySpan<int> directions = [first, -first];
        for (int step = 1; step <= 25; step++)
        foreach (int sign in directions)
        {
            int next = ToHex(hsl with { Lightness = Math.Clamp(hsl.Lightness + sign * step * .04, 0, 1) });
            if (Contrast(next, against) >= minimum) return next;
        }
        return Contrast(0, against) >= Contrast(White, against) ? 0 : White;
    }
}
