using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>One quantized cover or theme color in sRGB code values.</summary>
internal readonly record struct FoliaPaletteColor(byte Red, byte Green, byte Blue)
{
    internal const byte MinimumAlpha = 128;

    internal static FoliaPaletteColor FromPremultiplied(ReadOnlySpan<byte> rgba, int offset)
    {
        int alpha = rgba[offset + 3];
        return new(Unpremultiply(rgba[offset], alpha), Unpremultiply(rgba[offset + 1], alpha),
            Unpremultiply(rgba[offset + 2], alpha));
    }

    internal Vector3 ToVector() => new Vector3(Red, Green, Blue) / 255;

    private static byte Unpremultiply(byte channel, int alpha) =>
        alpha == 0 ? (byte)0 : (byte)Math.Min(255, (channel * 255 + alpha / 2) / alpha);
}
