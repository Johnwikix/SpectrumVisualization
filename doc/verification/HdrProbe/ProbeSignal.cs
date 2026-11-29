using System.Runtime.CompilerServices;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Model;

/// <summary>Injects deterministic stress input only into the probe's otherwise inactive analyzer.</summary>
internal static class ProbeSignal
{
    internal static AppSettings Settings { get; } = new();

    internal static void Update(SpectrumAnalyzer analyzer, int frame, bool triggers)
    {
        var slot = Published(analyzer);
        var data = slot.Features;
        for (int i = 0; i < data.Length; i++)
            data[i] = .55f + .4f * MathF.Sin(frame * .037f + i * .35f);
        if (!triggers) return;
        slot.PulseStrength = .8f;
        slot.MeteorStrength = .8f;
        if (frame % 20 == 0) slot.PulseCount++;
        if (frame % 360 == 0) slot.MeteorCount++;
    }

    // Single-threaded synthetic injection before the renderer reads the slot.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_published")]
    private static extern ref SpectrumAnalyzer.Publication Published(SpectrumAnalyzer analyzer);
}
