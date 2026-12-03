using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Paper, ink, halftone and accent generation from Folia Metaphor.</summary>
internal static class FoliaMetaphorPalette
{
    private readonly record struct Color(double Red, double Green, double Blue)
    {
        internal Vector3 ToVector() => new(FoliaPlanNumber.ToSingle(Red), FoliaPlanNumber.ToSingle(Green), FoliaPlanNumber.ToSingle(Blue));
        internal double Luminance => .2126 * Red + .7152 * Green + .0722 * Blue;
    }

    internal static FoliaMetaphor.InkPalette[] Create(ReadOnlySpan<Vector3> palette)
    {
        Color paper = Read(palette[0]), ink = Read(palette[1]), tone = Read(palette[2]), accent = Read(palette[3]);
        if (Math.Abs(ink.Luminance - paper.Luminance) < .18)
            ink = paper.Luminance > .5 ? new(.08, .08, .09) : new(.95, .94, .9);
        return [Resolve(paper, ink, tone, accent), Resolve(ink, paper, tone, accent)];
    }

    private static Color Read(Vector3 color) =>
        new((int)MathF.Round(color.X * 255) / 255d, (int)MathF.Round(color.Y * 255) / 255d, (int)MathF.Round(color.Z * 255) / 255d);

    private static FoliaMetaphor.InkPalette Resolve(Color paper, Color ink, Color tone, Color accent)
    {
        tone = AwayFromPaper(tone, paper, ink, .22);
        accent = AwayFromPaper(accent, paper, ink, .25);
        if (Distance(accent, ink) < .25) accent = Mix(paper, ink, .42);
        return new(paper.ToVector(), ink.ToVector(), tone.ToVector(), accent.ToVector());
    }

    private static Color AwayFromPaper(Color color, Color paper, Color ink, double minimum)
    {
        Color result = color;
        for (double amount = .2; Distance(result, paper) < minimum && amount <= .7; amount += .1)
            result = Mix(color, ink, amount);
        return result;
    }

    private static double Distance(Color a, Color b)
    {
        double r = a.Red - b.Red, g = a.Green - b.Green, blue = a.Blue - b.Blue;
        return Math.Sqrt(r * r + g * g + blue * blue);
    }

    private static Color Mix(Color a, Color b, double amount) =>
        new(a.Red + (b.Red - a.Red) * amount, a.Green + (b.Green - a.Green) * amount, a.Blue + (b.Blue - a.Blue) * amount);
}
