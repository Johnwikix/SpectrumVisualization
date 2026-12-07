using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Scales the visible response downstream of the raw envelope and beat detectors.</summary>
internal readonly struct FoliaAudioProfile(FoliaAudioResponse response)
{
    internal bool Enabled => response != FoliaAudioResponse.Off;
    internal bool IsCustom => response == FoliaAudioResponse.Custom;

    internal float Gain => response switch
    {
        FoliaAudioResponse.Off => 0,
        FoliaAudioResponse.Soft => .55f,
        FoliaAudioResponse.Strong => 1.5f,
        _ => 1
    };

    // A normalized control keeps its ceiling, and Strong still increases its response below it.
    internal float Curve(float amount) => response == FoliaAudioResponse.Strong
        ? amount + amount * (1 - amount) * .5f
        : amount * Gain;
}
