using System;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaLumiereProfiles
{
    internal readonly record struct Triple(double X, double Y, double Z);
    internal readonly record struct Region(double Cx, double Cy, double Width, double Height);
    internal readonly record struct Decay(double Strength, double Delay);
    internal readonly record struct Motes(double Count, double Min, double Max, double DriftX, double DriftY,
        double Swirl, double Period, double Twinkle, double Ambient, double Gain);
    internal readonly record struct Stars(double Count, double Rain, double Opening, double Spread, double Speed, double Brightness);
    internal readonly record struct Burst(int Every, int Offset, double Density, bool Sweep, double Size, Triple Tint);
    internal sealed record Descriptor(string Kind, string Family, string Mood, string Typography, Region Region,
        double HeroSize, Triple Camera, Decay Decay, double EchoSize, Motes Motes, Motes? Front, Stars? Stars, Burst? Burst);

    internal static ReadOnlySpan<Descriptor> Catalog => Profiles;
}
