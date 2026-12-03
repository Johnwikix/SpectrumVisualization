using System;

namespace WinExSpectrumTest.Effects.Folia;

internal readonly record struct FoliaHanabiBurstSpec(string Kind, int Count, double Radius, double Duration,
    double Trail, double Twinkle, int[] Colors);
internal readonly record struct FoliaHanabiTextStyle(string Layout, string Block, string Enter, string Sing, string Exit,
    double HeroSize, double Emphasis, double Tilt, double Stagger, bool Outline, bool HardShadow);
internal readonly record struct FoliaHanabiRegion(double X, double Y, double Width, double Height);
internal readonly record struct FoliaHanabiCameraStyle(double Rise, double Push, double Roll, double Punch);
internal readonly record struct FoliaHanabiOrnamentSpec(string Kind, string Placement, string Layer, double Density, double Scale,
    string Color, double Delay);
internal sealed record FoliaHanabiProfile(string Kind, string Family, string Mood, string Palette, string BurstAt,
    FoliaHanabiTextStyle Text, FoliaHanabiRegion Region, FoliaHanabiCameraStyle Camera, bool Launch,
    FoliaHanabiBurstSpec? Burst, FoliaHanabiBurstSpec? SungBurst, FoliaHanabiOrnamentSpec[] Ornaments);

internal static partial class FoliaHanabiProfiles
{
    internal static FoliaHanabiProfile Find(ReadOnlySpan<char> kind) => All[Index(kind)];

    internal static int Index(ReadOnlySpan<char> kind)
    {
        for (int i = 0; i < All.Length; i++)
            if (kind.SequenceEqual(All[i].Kind)) return i;
        return 0;
    }

    internal static FoliaHanabiBurstSpec BurstPreset(ReadOnlySpan<char> kind, int[] colors)
    {
        foreach (ref readonly var preset in Presets.AsSpan())
            if (kind.SequenceEqual(preset.Kind))
                return preset with { Colors = colors };
        throw new ArgumentOutOfRangeException(nameof(kind));
    }
}
