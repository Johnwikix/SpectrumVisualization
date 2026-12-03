using System;
using System.Globalization;
using System.Numerics;
using System.Threading;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.Effects.Folia;

internal readonly record struct FoliaKeywordRange(int Start, int End, Vector3 Color);

/// <summary>Original non-AI theme generation, executed only on the cancellable CPU worker.</summary>
internal static class FoliaThemePlanner
{
    internal static FoliaSong Resolve(FoliaSong song, FoliaThemeSettings settings, CancellationToken token)
        => new FoliaThemeResolver().Resolve(song, settings, token);

    internal static Vector3[][] Generate(FoliaSong song, FoliaThemeSettings settings, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ReadOnlySpan<byte> pixels = song.CoverWidth > 0
            ? FoliaCoverSampling.PalettePixels(song.CoverRgba, song.CoverWidth, song.CoverHeight) : [];
        Span<FoliaPaletteColor> swatches = stackalloc FoliaPaletteColor[5];
        int count = FoliaVibrantPalette.Extract(pixels, swatches, token);
        Vector3[][] themes = FoliaBuiltInTheme.Generate(swatches[..count], Seed(song, settings));
        token.ThrowIfCancellationRequested();
        return themes;
    }

    internal static Vector3 Rgb(string hex)
    {
        int rgb = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Vector3((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255) / 255;
    }

    internal static uint Seed(FoliaSong song, FoliaThemeSettings settings)
    {
        uint seed = unchecked((uint)settings.Seed) ^ 2166136261;
        foreach (char c in song.Title) seed = unchecked((seed ^ c) * 16777619);
        foreach (char c in song.Artist) seed = unchecked((seed ^ c) * 16777619);
        return seed;
    }
}
