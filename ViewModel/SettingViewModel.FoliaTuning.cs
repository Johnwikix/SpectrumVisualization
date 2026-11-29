using WinExSpectrumTest.Model;
namespace WinExSpectrumTest.ViewModel;
/// <summary>Exposes localized Folia tuning controls backed by the shared application settings.</summary>
public partial class SettingViewModel
{
    /// <summary>Gets or sets geometric background.</summary>
    public bool FoliaFumeGeometry { get => _settings.FoliaFumeGeometry; set => _settings.FoliaFumeGeometry = value; }
    /// <summary>Gets or sets geometry opacity.</summary>
    public double FoliaFumeGeometryOpacity { get => _settings.FoliaFumeGeometryOpacity; set => _settings.FoliaFumeGeometryOpacity = (float)value; }
    /// <summary>Gets or sets glow intensity.</summary>
    public double FoliaFumeGlow { get => _settings.FoliaFumeGlow; set => _settings.FoliaFumeGlow = (float)value; }
    /// <summary>Gets or sets soul drift.</summary>
    public bool FoliaDioramaSoul { get => _settings.FoliaDioramaSoul; set => _settings.FoliaDioramaSoul = value; }
    /// <summary>Gets or sets drift while singing.</summary>
    public bool FoliaDioramaSoulActive { get => _settings.FoliaDioramaSoulActive; set => _settings.FoliaDioramaSoulActive = value; }
    /// <summary>Gets or sets soul strength.</summary>
    public double FoliaDioramaSoulStrength { get => _settings.FoliaDioramaSoulStrength; set => _settings.FoliaDioramaSoulStrength = (float)value; }
    /// <summary>Gets or sets singing glow.</summary>
    public bool FoliaDioramaGlow { get => _settings.FoliaDioramaGlow; set => _settings.FoliaDioramaGlow = value; }
    /// <summary>Gets or sets glow strength.</summary>
    public double FoliaDioramaGlowStrength { get => _settings.FoliaDioramaGlowStrength; set => _settings.FoliaDioramaGlowStrength = (float)value; }
    /// <summary>Gets or sets progressive lyric color.</summary>
    public bool FoliaDioramaGradient { get => _settings.FoliaDioramaGradient; set => _settings.FoliaDioramaGradient = value; }
    /// <summary>Gets or sets particle size.</summary>
    public double FoliaDioramaParticleScale { get => _settings.FoliaDioramaParticleScale; set => _settings.FoliaDioramaParticleScale = (float)value; }
    /// <summary>Gets or sets particle glow.</summary>
    public double FoliaDioramaParticleGlow { get => _settings.FoliaDioramaParticleGlow; set => _settings.FoliaDioramaParticleGlow = (float)value; }
    /// <summary>Gets or sets scene transitions.</summary>
    public bool FoliaTemperaTransitions { get => _settings.FoliaTemperaTransitions; set => _settings.FoliaTemperaTransitions = value; }
    /// <summary>Gets or sets composition blocks.</summary>
    public bool FoliaTemperaBlocks { get => _settings.FoliaTemperaBlocks; set => _settings.FoliaTemperaBlocks = value; }
    /// <summary>Gets or sets decorations.</summary>
    public bool FoliaTemperaDecor { get => _settings.FoliaTemperaDecor; set => _settings.FoliaTemperaDecor = value; }
    /// <summary>Gets or sets text inversion.</summary>
    public bool FoliaTemperaInversion { get => _settings.FoliaTemperaInversion; set => _settings.FoliaTemperaInversion = value; }
    /// <summary>Gets or sets post processing.</summary>
    public bool FoliaTemperaPostProcess { get => _settings.FoliaTemperaPostProcess; set => _settings.FoliaTemperaPostProcess = value; }
    /// <summary>Gets or sets grain.</summary>
    public double FoliaTemperaGrain { get => _settings.FoliaTemperaGrain; set => _settings.FoliaTemperaGrain = (float)value; }
    /// <summary>Gets or sets contrast.</summary>
    public double FoliaTemperaContrast { get => _settings.FoliaTemperaContrast; set => _settings.FoliaTemperaContrast = (float)value; }
    /// <summary>Gets or sets rgb shift.</summary>
    public double FoliaTemperaRgbShift { get => _settings.FoliaTemperaRgbShift; set => _settings.FoliaTemperaRgbShift = (float)value; }
    /// <summary>Gets or sets vignette.</summary>
    public double FoliaTemperaVignette { get => _settings.FoliaTemperaVignette; set => _settings.FoliaTemperaVignette = (float)value; }
    /// <summary>Gets or sets lens curvature.</summary>
    public double FoliaTemperaLens { get => _settings.FoliaTemperaLens; set => _settings.FoliaTemperaLens = (float)value; }
    /// <summary>Gets or sets light intensity.</summary>
    public double FoliaLumiereLight { get => _settings.FoliaLumiereLight; set => _settings.FoliaLumiereLight = (float)value; }
    /// <summary>Gets or sets audio response.</summary>
    public double FoliaLumiereAudio { get => _settings.FoliaLumiereAudio; set => _settings.FoliaLumiereAudio = (float)value; }
    /// <summary>Gets or sets fog density.</summary>
    public double FoliaLumiereFog { get => _settings.FoliaLumiereFog; set => _settings.FoliaLumiereFog = (float)value; }
    /// <summary>Gets or sets dark field.</summary>
    public double FoliaLumiereDarkField { get => _settings.FoliaLumiereDarkField; set => _settings.FoliaLumiereDarkField = (float)value; }
    /// <summary>Gets or sets graphics bloom.</summary>
    public double FoliaLumiereBloom { get => _settings.FoliaLumiereBloom; set => _settings.FoliaLumiereBloom = (float)value; }
    /// <summary>Gets or sets text bloom.</summary>
    public double FoliaLumiereTextBloom { get => _settings.FoliaLumiereTextBloom; set => _settings.FoliaLumiereTextBloom = (float)value; }
    /// <summary>Gets or sets unlit text opacity.</summary>
    public double FoliaLumiereUnlitOpacity { get => _settings.FoliaLumiereUnlitOpacity; set => _settings.FoliaLumiereUnlitOpacity = (float)value; }
    /// <summary>Gets or sets mote amount.</summary>
    public double FoliaLumiereMotes { get => _settings.FoliaLumiereMotes; set => _settings.FoliaLumiereMotes = (float)value; }
    /// <summary>Gets or sets background lyric echoes.</summary>
    public double FoliaLumiereEcho { get => _settings.FoliaLumiereEcho; set => _settings.FoliaLumiereEcho = (float)value; }
    /// <summary>Gets or sets trail decay.</summary>
    public double FoliaLumiereDecay { get => _settings.FoliaLumiereDecay; set => _settings.FoliaLumiereDecay = (float)value; }
    /// <summary>Gets or sets line art.</summary>
    public bool FoliaLumiereLineArt { get => _settings.FoliaLumiereLineArt; set => _settings.FoliaLumiereLineArt = value; }
    /// <summary>Gets or sets foreground bokeh.</summary>
    public bool FoliaLumiereFrontBokeh { get => _settings.FoliaLumiereFrontBokeh; set => _settings.FoliaLumiereFrontBokeh = value; }
    /// <summary>Gets or sets text trails.</summary>
    public bool FoliaLumiereTrails { get => _settings.FoliaLumiereTrails; set => _settings.FoliaLumiereTrails = value; }
    /// <summary>Gets or sets overlay frame.</summary>
    public bool FoliaLumiereFrame { get => _settings.FoliaLumiereFrame; set => _settings.FoliaLumiereFrame = value; }
    /// <summary>Gets or sets text only.</summary>
    public bool FoliaLumiereTextOnly { get => _settings.FoliaLumiereTextOnly; set => _settings.FoliaLumiereTextOnly = value; }
    /// <summary>Gets or sets theme color mix.</summary>
    public double FoliaLumiereThemeMix { get => _settings.FoliaLumiereThemeMix; set => _settings.FoliaLumiereThemeMix = (float)value; }
    /// <summary>Gets or sets mesh gradient layer.</summary>
    public bool FoliaLatentMesh { get => _settings.FoliaLatentMesh; set => _settings.FoliaLatentMesh = value; }
    /// <summary>Gets or sets dithering layer.</summary>
    public bool FoliaLatentDither { get => _settings.FoliaLatentDither; set => _settings.FoliaLatentDither = value; }
    /// <summary>Gets or sets enhanced beat response.</summary>
    public bool FoliaLatentBeat { get => _settings.FoliaLatentBeat; set => _settings.FoliaLatentBeat = value; }
    /// <summary>Gets or sets mesh base speed.</summary>
    public double FoliaLatentMeshSpeed { get => _settings.FoliaLatentMeshSpeed; set => _settings.FoliaLatentMeshSpeed = (float)value; }
    /// <summary>Gets or sets mesh audio speed.</summary>
    public double FoliaLatentMeshAudioSpeed { get => _settings.FoliaLatentMeshAudioSpeed; set => _settings.FoliaLatentMeshAudioSpeed = (float)value; }
    /// <summary>Gets or sets dithering base speed.</summary>
    public double FoliaLatentDitherSpeed { get => _settings.FoliaLatentDitherSpeed; set => _settings.FoliaLatentDitherSpeed = (float)value; }
    /// <summary>Gets or sets dithering audio speed.</summary>
    public double FoliaLatentDitherAudioSpeed { get => _settings.FoliaLatentDitherAudioSpeed; set => _settings.FoliaLatentDitherAudioSpeed = (float)value; }
    /// <summary>Gets or sets dithering size.</summary>
    public double FoliaLatentSize { get => _settings.FoliaLatentSize; set => _settings.FoliaLatentSize = (float)value; }
    /// <summary>Gets or sets dithering opacity.</summary>
    public double FoliaLatentOpacity { get => _settings.FoliaLatentOpacity; set => _settings.FoliaLatentOpacity = (float)value; }
    /// <summary>Gets or sets mesh distortion.</summary>
    public double FoliaLatentDistortion { get => _settings.FoliaLatentDistortion; set => _settings.FoliaLatentDistortion = (float)value; }
    /// <summary>Gets or sets mesh swirl.</summary>
    public double FoliaLatentSwirl { get => _settings.FoliaLatentSwirl; set => _settings.FoliaLatentSwirl = (float)value; }
    /// <summary>Gets or sets dithering size.</summary>
    public double FoliaNomandSize { get => _settings.FoliaNomandSize; set => _settings.FoliaNomandSize = (float)value; }
    /// <summary>Gets or sets color steps.</summary>
    public double FoliaNomandSteps { get => _settings.FoliaNomandSteps; set => _settings.FoliaNomandSteps = (float)value; }
    /// <summary>Gets or sets original colors.</summary>
    public bool FoliaNomandOriginal { get => _settings.FoliaNomandOriginal; set => _settings.FoliaNomandOriginal = value; }
    /// <summary>Gets or sets inverted.</summary>
    public bool FoliaNomandInverted { get => _settings.FoliaNomandInverted; set => _settings.FoliaNomandInverted = value; }
    /// <summary>Gets or sets fluted glass size.</summary>
    public double FoliaNomandGlassSize { get => _settings.FoliaNomandGlassSize; set => _settings.FoliaNomandGlassSize = (float)value; }
    /// <summary>Gets or sets fluted glass distortion.</summary>
    public double FoliaNomandGlassDistortion { get => _settings.FoliaNomandGlassDistortion; set => _settings.FoliaNomandGlassDistortion = (float)value; }
    /// <summary>Gets or sets fluted glass blur.</summary>
    public double FoliaNomandGlassBlur { get => _settings.FoliaNomandGlassBlur; set => _settings.FoliaNomandGlassBlur = (float)value; }
    /// <summary>Gets or sets paper contrast.</summary>
    public double FoliaNomandPaperContrast { get => _settings.FoliaNomandPaperContrast; set => _settings.FoliaNomandPaperContrast = (float)value; }
    /// <summary>Gets or sets paper roughness.</summary>
    public double FoliaNomandPaperRoughness { get => _settings.FoliaNomandPaperRoughness; set => _settings.FoliaNomandPaperRoughness = (float)value; }
    /// <summary>Gets or sets paper fiber.</summary>
    public double FoliaNomandPaperFiber { get => _settings.FoliaNomandPaperFiber; set => _settings.FoliaNomandPaperFiber = (float)value; }
    /// <summary>Gets or sets halftone size.</summary>
    public double FoliaNomandDotSize { get => _settings.FoliaNomandDotSize; set => _settings.FoliaNomandDotSize = (float)value; }
    /// <summary>Gets or sets halftone radius.</summary>
    public double FoliaNomandDotRadius { get => _settings.FoliaNomandDotRadius; set => _settings.FoliaNomandDotRadius = (float)value; }
    /// <summary>Gets or sets halftone contrast.</summary>
    public double FoliaNomandDotContrast { get => _settings.FoliaNomandDotContrast; set => _settings.FoliaNomandDotContrast = (float)value; }
    /// <summary>Gets or sets halftone original colors.</summary>
    public bool FoliaNomandDotOriginal { get => _settings.FoliaNomandDotOriginal; set => _settings.FoliaNomandDotOriginal = value; }
    /// <summary>Gets or sets halftone inverted.</summary>
    public bool FoliaNomandDotInverted { get => _settings.FoliaNomandDotInverted; set => _settings.FoliaNomandDotInverted = value; }
    /// <summary>Gets or sets lens spread.</summary>
    public double FoliaNomandLensSpread { get => _settings.FoliaNomandLensSpread; set => _settings.FoliaNomandLensSpread = (float)value; }
    /// <summary>Gets or sets lens bulge.</summary>
    public double FoliaNomandLensBulge { get => _settings.FoliaNomandLensBulge; set => _settings.FoliaNomandLensBulge = (float)value; }
    /// <summary>Gets or sets lens dispersion.</summary>
    public double FoliaNomandLensDispersion { get => _settings.FoliaNomandLensDispersion; set => _settings.FoliaNomandLensDispersion = (float)value; }
    /// <summary>Gets or sets background overlay.</summary>
    public bool FoliaNomandOverlay { get => _settings.FoliaNomandOverlay; set => _settings.FoliaNomandOverlay = value; }
    /// <summary>Gets or sets overlay opacity.</summary>
    public double FoliaNomandOverlayOpacity { get => _settings.FoliaNomandOverlayOpacity; set => _settings.FoliaNomandOverlayOpacity = (float)value; }
    private void NotifyFoliaTuningSettings()
    {
        OnPropertyChanged(nameof(FoliaFumeGeometry));
        OnPropertyChanged(nameof(FoliaFumeGeometryOpacity));
        OnPropertyChanged(nameof(FoliaFumeGlow));
        OnPropertyChanged(nameof(FoliaDioramaSoul));
        OnPropertyChanged(nameof(FoliaDioramaSoulActive));
        OnPropertyChanged(nameof(FoliaDioramaSoulStrength));
        OnPropertyChanged(nameof(FoliaDioramaGlow));
        OnPropertyChanged(nameof(FoliaDioramaGlowStrength));
        OnPropertyChanged(nameof(FoliaDioramaGradient));
        OnPropertyChanged(nameof(FoliaDioramaParticleScale));
        OnPropertyChanged(nameof(FoliaDioramaParticleGlow));
        OnPropertyChanged(nameof(FoliaTemperaTransitions));
        OnPropertyChanged(nameof(FoliaTemperaBlocks));
        OnPropertyChanged(nameof(FoliaTemperaDecor));
        OnPropertyChanged(nameof(FoliaTemperaInversion));
        OnPropertyChanged(nameof(FoliaTemperaPostProcess));
        OnPropertyChanged(nameof(FoliaTemperaGrain));
        OnPropertyChanged(nameof(FoliaTemperaContrast));
        OnPropertyChanged(nameof(FoliaTemperaRgbShift));
        OnPropertyChanged(nameof(FoliaTemperaVignette));
        OnPropertyChanged(nameof(FoliaTemperaLens));
        OnPropertyChanged(nameof(FoliaLumiereLight));
        OnPropertyChanged(nameof(FoliaLumiereAudio));
        OnPropertyChanged(nameof(FoliaLumiereFog));
        OnPropertyChanged(nameof(FoliaLumiereDarkField));
        OnPropertyChanged(nameof(FoliaLumiereBloom));
        OnPropertyChanged(nameof(FoliaLumiereTextBloom));
        OnPropertyChanged(nameof(FoliaLumiereUnlitOpacity));
        OnPropertyChanged(nameof(FoliaLumiereMotes));
        OnPropertyChanged(nameof(FoliaLumiereEcho));
        OnPropertyChanged(nameof(FoliaLumiereDecay));
        OnPropertyChanged(nameof(FoliaLumiereLineArt));
        OnPropertyChanged(nameof(FoliaLumiereFrontBokeh));
        OnPropertyChanged(nameof(FoliaLumiereTrails));
        OnPropertyChanged(nameof(FoliaLumiereFrame));
        OnPropertyChanged(nameof(FoliaLumiereTextOnly));
        OnPropertyChanged(nameof(FoliaLumiereThemeMix));
        OnPropertyChanged(nameof(FoliaLatentMesh));
        OnPropertyChanged(nameof(FoliaLatentDither));
        OnPropertyChanged(nameof(FoliaLatentBeat));
        OnPropertyChanged(nameof(FoliaLatentMeshSpeed));
        OnPropertyChanged(nameof(FoliaLatentMeshAudioSpeed));
        OnPropertyChanged(nameof(FoliaLatentDitherSpeed));
        OnPropertyChanged(nameof(FoliaLatentDitherAudioSpeed));
        OnPropertyChanged(nameof(FoliaLatentSize));
        OnPropertyChanged(nameof(FoliaLatentOpacity));
        OnPropertyChanged(nameof(FoliaLatentDistortion));
        OnPropertyChanged(nameof(FoliaLatentSwirl));
        OnPropertyChanged(nameof(FoliaNomandSize));
        OnPropertyChanged(nameof(FoliaNomandSteps));
        OnPropertyChanged(nameof(FoliaNomandOriginal));
        OnPropertyChanged(nameof(FoliaNomandInverted));
        OnPropertyChanged(nameof(FoliaNomandGlassSize));
        OnPropertyChanged(nameof(FoliaNomandGlassDistortion));
        OnPropertyChanged(nameof(FoliaNomandGlassBlur));
        OnPropertyChanged(nameof(FoliaNomandPaperContrast));
        OnPropertyChanged(nameof(FoliaNomandPaperRoughness));
        OnPropertyChanged(nameof(FoliaNomandPaperFiber));
        OnPropertyChanged(nameof(FoliaNomandDotSize));
        OnPropertyChanged(nameof(FoliaNomandDotRadius));
        OnPropertyChanged(nameof(FoliaNomandDotContrast));
        OnPropertyChanged(nameof(FoliaNomandDotOriginal));
        OnPropertyChanged(nameof(FoliaNomandDotInverted));
        OnPropertyChanged(nameof(FoliaNomandLensSpread));
        OnPropertyChanged(nameof(FoliaNomandLensBulge));
        OnPropertyChanged(nameof(FoliaNomandLensDispersion));
        OnPropertyChanged(nameof(FoliaNomandOverlay));
        OnPropertyChanged(nameof(FoliaNomandOverlayOpacity));
    }
}
