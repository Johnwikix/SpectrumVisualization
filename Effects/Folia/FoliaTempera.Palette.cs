using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private static ArtPalette ResolveArtPalette(Vector3[]? colors)
    {
        int paper = colors is null ? 0x0e1118 : Pack(colors[0]);
        int ink = colors is null ? 0xb8d6cc : Pack(colors[1]);
        int secondary = colors is null ? 0x4f6982 : Pack(colors[2]);
        int accent = colors is null ? 0xc47a9c : Pack(colors[3]);
        if (Math.Abs(Luminance(ink) - Luminance(paper)) < 96)
        {
            int target = Luminance(paper) < 128 ? 0xf4f4f2 : 0x141414;
            int tinted = Mix(target, ink, .14);
            ink = Math.Abs(Luminance(tinted) - Luminance(paper)) >= 96 ? tinted : target;
        }
        int Tone(double stop, int tint)
        {
            int rung = Mix(paper, ink, stop), blended = Mix(rung, tint, .3);
            double current = Luminance(blended), wanted = Luminance(rung);
            if (current <= .5) return rung;
            double gain = wanted / current;
            int Adjust(int channel) => (int)Math.Floor(Math.Min(255, channel * gain) + .5);
            int scaled = Adjust(blended >> 16) << 16 | Adjust(blended >> 8 & 255) << 8 | Adjust(blended & 255);
            return Math.Abs(Luminance(scaled) - wanted) > 1.5 ? rung : scaled;
        }
        return new(paper, ink, Tone(.12, accent), Tone(.3, secondary), Tone(.52, accent), Mix(paper, ink, .72),
            accent, Mix(paper, ink, .6));
    }

    private static int Pack(Vector3 c) => (int)MathF.Round(c.X * 255) << 16 | (int)MathF.Round(c.Y * 255) << 8 | (int)MathF.Round(c.Z * 255);
    private static double Luminance(int rgb) => (rgb >> 16) * .2126 + (rgb >> 8 & 255) * .7152 + (rgb & 255) * .0722;
    private static int Mix(int from, int to, double amount)
    {
        int Channel(int shift)
        {
            int first = from >> shift & 255, second = to >> shift & 255;
            return (int)Math.Floor(first + (second - first) * amount + .5);
        }
        return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }
}
