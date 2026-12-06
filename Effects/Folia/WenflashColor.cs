using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

// Zilux2 coverColors.ts and temperaSceneBuilder.ts. See External/Folia/NOTICE.md.
internal static class WenflashColor
{
    internal static Vector3[] Fallback(string title, string artist)
    {
        int hash = unchecked((int)FoliaShotTimeline.Seed(string.Concat(title, "|", artist)));
        float hue = (float)(Math.Abs((long)hash) % 360);
        return
        [
            Hsl(hue / 360, .42f, .62f),
            Hsl((hue + 28) / 360, .46f, .70f),
            Hsl((hue + 330) / 360, .38f, .46f)
        ];
    }

    internal static Vector3[] TextPalette(Vector3 seed)
    {
        float max = Math.Max(seed.X, Math.Max(seed.Y, seed.Z));
        float min = Math.Min(seed.X, Math.Min(seed.Y, seed.Z));
        float lightness = (min + max) * .5f;
        float delta = max - min;
        float hue = 0, saturation = 0;
        if (delta > 0)
        {
            saturation = delta / (1 - Math.Abs(lightness * 2 - 1));
            hue = (max == seed.X ? (seed.Y - seed.Z) / delta
                : max == seed.Y ? (seed.Z - seed.X) / delta + 2 : (seed.X - seed.Y) / delta + 4) / 6;
        }
        var result = new Vector3[10];
        for (int i = 0; i < result.Length; i++)
            result[i] = Hsl(hue + i / (float)result.Length + .025f * MathF.Sin(i * 2.1f),
                Math.Clamp(saturation * .9f + .1f, .55f, .96f),
                Math.Clamp(lightness + (i % 3 - 1) * .08f, .42f, .78f));
        return result;
    }

    internal static Vector3 Quantize(Vector3 value) =>
        new(MathF.Floor(value.X * 255 + .5f) / 255, MathF.Floor(value.Y * 255 + .5f) / 255, MathF.Floor(value.Z * 255 + .5f) / 255);

    private static Vector3 Hsl(float hue, float saturation, float lightness)
    {
        float span = saturation * (1 - Math.Abs(lightness * 2 - 1));
        float sector = (hue - MathF.Floor(hue)) * 6;
        float offset = span * (1 - Math.Abs(sector % 2 - 1));
        var rgb = (int)sector switch
        {
            0 => new Vector3(span, offset, 0),
            1 => new Vector3(offset, span, 0),
            2 => new Vector3(0, span, offset),
            3 => new Vector3(0, offset, span),
            4 => new Vector3(offset, 0, span),
            _ => new Vector3(span, 0, offset)
        };
        return Quantize(rgb + new Vector3(lightness - span * .5f));
    }
}
