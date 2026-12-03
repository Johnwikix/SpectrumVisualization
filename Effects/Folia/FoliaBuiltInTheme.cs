using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Seeded dual theme colors from Folia builtinTheme (AGPL-3.0, 581ae3c2).</summary>
internal static class FoliaBuiltInTheme
{
    private enum Scheme { Duotone, Analogous, Complementary, Split, Triadic, Monochrome }
    private enum Tone { Ink, Tinted, Rich }

    private readonly record struct Palette(double BaseHue, double BaseSaturation, double AccentHue, Tone Tone);
    private readonly record struct Range(double Min, double Max);
    private readonly record struct ColorRanges(Range Saturation, Range Lightness);

    private struct RandomStream(uint seed)
    {
        private uint _state = seed == 0 ? 1 : seed;

        internal double Next()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return _state / 4294967296d;
        }

        internal double Between(Range range) => range.Min + Next() * (range.Max - range.Min);
    }

    internal static Vector3[][] Generate(ReadOnlySpan<FoliaPaletteColor> swatches, uint seed)
    {
        var random = new RandomStream(seed);
        Palette palette = Analyze(swatches, ref random);

        // 名称和描述的五次抽取会推进上游随机序列，颜色必须从同一状态起算。
        for (int i = 0; i < 5; i++) random.Next();
        Vector3[] light = BuildModeTheme(palette, true, ref random);
        Vector3[] dark = BuildModeTheme(palette, false, ref random);
        return [dark, light];
    }

    private static Palette Analyze(ReadOnlySpan<FoliaPaletteColor> swatches, ref RandomStream random)
    {
        Span<FoliaThemeHsl> colors = stackalloc FoliaThemeHsl[swatches.Length];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = FoliaThemeColorMath.ToHsl(swatches[i]);

        FoliaThemeHsl leading = PickBase(colors, ref random);
        double? supportHue = PickSupportHue(colors, leading);
        Scheme scheme = PickScheme(leading.Saturation, supportHue, ref random);
        double jitter = scheme == Scheme.Monochrome ? 0 : (random.Next() - .5) * 16;
        double accentHue = FoliaThemeColorMath.NormalizeHue(ResolveAccentHue(scheme, leading.Hue, supportHue, ref random) + jitter);
        Tone tone = PickWeighted<Tone>([(Tone.Ink, 3), (Tone.Tinted, 4), (Tone.Rich, 2.5)], ref random);
        return new(FoliaThemeColorMath.NormalizeHue(leading.Hue), leading.Saturation, accentHue, tone);
    }

    private static FoliaThemeHsl PickBase(ReadOnlySpan<FoliaThemeHsl> colors, ref RandomStream random)
    {
        if (colors.IsEmpty)
            return new(random.Next() * 360, .35 + random.Next() * .3, .5);

        FoliaThemeHsl best = colors[0];
        double bestScore = Score(best);
        foreach (var candidate in colors[1..])
        {
            double score = Score(candidate);
            if (score > bestScore)
            {
                best = candidate;
                bestScore = score;
            }
        }
        return bestScore > .02 ? best : colors[0];

        static double Score(FoliaThemeHsl color) =>
            color.Saturation * Math.Max(0, 1 - Math.Abs(color.Lightness - .5) * 1.2);
    }

    private static double? PickSupportHue(ReadOnlySpan<FoliaThemeHsl> colors, FoliaThemeHsl leading)
    {
        foreach (var candidate in colors)
            if (candidate.Saturation >= .15 && FoliaThemeColorMath.HueDistance(candidate.Hue, leading.Hue) is >= 25 and <= 160)
                return candidate.Hue;
        return null;
    }

    private static Scheme PickScheme(double saturation, double? supportHue, ref RandomStream random)
    {
        if (supportHue.HasValue && random.Next() < .65) return Scheme.Duotone;
        return PickWeighted<Scheme>(
            [(Scheme.Analogous, 3), (Scheme.Complementary, 2), (Scheme.Split, 2), (Scheme.Triadic, 1.5),
             (Scheme.Monochrome, saturation < .18 ? 2.5 : 0)], ref random);
    }

    private static T PickWeighted<T>(ReadOnlySpan<(T Value, double Weight)> entries, ref RandomStream random)
        where T : struct, Enum
    {
        double total = 0;
        foreach (var entry in entries) total += entry.Weight;
        double cursor = random.Next() * total;
        foreach (var entry in entries)
        {
            cursor -= entry.Weight;
            if (cursor <= 0) return entry.Value;
        }
        return entries[^1].Value;
    }

    private static double ResolveAccentHue(Scheme scheme, double baseHue, double? supportHue, ref RandomStream random)
    {
        int sign = random.Next() < .5 ? -1 : 1;
        return scheme switch
        {
            Scheme.Duotone => supportHue ?? baseHue,
            Scheme.Analogous => baseHue + sign * (20 + random.Next() * 15),
            Scheme.Complementary => baseHue + 150 + random.Next() * 30,
            Scheme.Split => baseHue + (sign < 0 ? 150 : 210),
            Scheme.Triadic => baseHue + sign * 120,
            _ => baseHue,
        };
    }

    private static Vector3[] BuildModeTheme(Palette palette, bool light, ref RandomStream random)
    {
        FoliaPaletteColor background = BuildBackground(palette, light, ref random);
        ColorRanges primaryRanges = light ? new(new(.15, .40), new(.10, .20)) : new(new(.10, .30), new(.90, .96));
        FoliaPaletteColor primary = FoliaThemeColorMath.AdjustContrast(
            FoliaThemeColorMath.ToRgb(new(palette.BaseHue, random.Between(primaryRanges.Saturation),
                random.Between(primaryRanges.Lightness))), background, 9);

        FoliaPaletteColor accent = BuildAccent(palette, light, background, primary, ref random);
        ColorRanges secondaryRanges = light ? new(new(.15, .45), new(.32, .46)) : new(new(.15, .45), new(.62, .76));
        double hueDelta = ((palette.AccentHue - palette.BaseHue + 540) % 360) - 180;
        double secondaryHue = FoliaThemeColorMath.NormalizeHue(palette.BaseHue + hueDelta * (.2 + random.Next() * .4));
        FoliaPaletteColor secondary = FoliaThemeColorMath.AdjustContrast(
            FoliaThemeColorMath.ToRgb(new(secondaryHue, random.Between(secondaryRanges.Saturation),
                random.Between(secondaryRanges.Lightness))), background, 4.5);
        return [background.ToVector(), primary.ToVector(), secondary.ToVector(), accent.ToVector()];
    }

    private static FoliaPaletteColor BuildBackground(Palette palette, bool light, ref RandomStream random)
    {
        ColorRanges ranges = (palette.Tone, light) switch
        {
            (Tone.Ink, false) => new(new(.10, .22), new(.055, .085)),
            (Tone.Ink, true) => new(new(.05, .12), new(.940, .965)),
            (Tone.Tinted, false) => new(new(.20, .36), new(.075, .110)),
            (Tone.Tinted, true) => new(new(.10, .20), new(.920, .950)),
            (Tone.Rich, false) => new(new(.32, .50), new(.095, .140)),
            _ => new(new(.18, .30), new(.900, .935)),
        };
        double coverWeight = .55 + .45 * Math.Clamp(palette.BaseSaturation / .7, 0, 1);
        return FoliaThemeColorMath.ToRgb(new(palette.BaseHue,
            Math.Max(.04, random.Between(ranges.Saturation) * coverWeight), random.Between(ranges.Lightness)));
    }

    private static FoliaPaletteColor BuildAccent(Palette palette, bool light, FoliaPaletteColor background,
        FoliaPaletteColor primary, ref RandomStream random)
    {
        ColorRanges ranges = light ? new(new(.55, .88), new(.38, .55)) : new(new(.55, .92), new(.55, .72));
        var hsl = new FoliaThemeHsl(palette.AccentHue, random.Between(ranges.Saturation), random.Between(ranges.Lightness));
        FoliaPaletteColor accent = FoliaThemeColorMath.AdjustContrast(FoliaThemeColorMath.ToRgb(hsl), background, 3.2);
        if (FoliaThemeColorMath.HueDistance(palette.AccentHue, palette.BaseHue) < 15 &&
            FoliaThemeColorMath.Contrast(accent, primary) < 1.3)
        {
            hsl = hsl with { Hue = FoliaThemeColorMath.NormalizeHue(palette.AccentHue + 40) };
            accent = FoliaThemeColorMath.AdjustContrast(FoliaThemeColorMath.ToRgb(hsl), background, 3.2);
        }
        return accent;
    }
}
