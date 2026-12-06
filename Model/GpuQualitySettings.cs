namespace WinExSpectrumTest.Model;

/// <summary>Shared quality settings for every effect hosted by the D3D12 swap chain.</summary>
public readonly record struct GpuQualitySettings(int RenderScalePercent, string AntiAliasing, string DlssPreset = "k")
{
    internal const string AutoSuperResolution = "auto";

    /// <summary>Gets the defaults for new configurations.</summary>
    public static GpuQualitySettings Default => new(100, "fxaa");

    /// <summary>Normalizes persisted values without changing existing effect identifiers.</summary>
    public GpuQualitySettings Normalize() => Normalize(allowAutoSuperResolution: false);

    internal GpuQualitySettings Normalize(bool allowAutoSuperResolution) => new(
        RenderScalePercent is >= 1 and <= 100 ? RenderScalePercent : 100,
        AntiAliasing switch
        {
            "off" or "fxaa" or "smaa" or "xess" or "fsr" or "dlss" => AntiAliasing,
            AutoSuperResolution when allowAutoSuperResolution => AutoSuperResolution,
            _ => "fxaa"
        },
        NormalizeDlssPreset(DlssPreset));

    internal static string NormalizeDlssPreset(string preset) => preset is "j" or "k" or "l" or "m" ? preset : "k";

    /// <summary>Gets whether the selection requests temporal reconstruction.</summary>
    public bool IsTemporal => AntiAliasing is "xess" or "fsr" or "dlss" or AutoSuperResolution;

    /// <summary>Migrates the old SDK-owned resolution once; newer saves use the common scale.</summary>
    public static GpuQualitySettings FromSaved(SaveSetting saved)
    {
        int scale = saved.SonicRenderScalePercent;
        if (saved.SonicResolutionVersion == 0 && saved.SonicAntiAliasing is "xess" or "fsr" or "dlss")
        {
            scale = (saved.SonicAntiAliasing, saved.SonicUpscaleQuality) switch
            {
                (_, "native") => 100,
                ("xess", "performance") => 43,
                ("xess", "balanced") => 50,
                ("xess", _) => 59,
                (_, "performance") => 50,
                (_, "balanced") => 59,
                _ => 67
            };
        }
        return new GpuQualitySettings(scale, saved.SonicAntiAliasing, saved.SonicDlssPreset).Normalize();
    }
}
