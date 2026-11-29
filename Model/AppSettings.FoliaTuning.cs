using System;
namespace WinExSpectrumTest.Model;
/// <summary>Contains renderer tuning with Folia-compatible defaults.</summary>
public partial class AppSettings
{
    private bool _FoliaFumeGeometry = false;
    /// <summary>Gets or sets geometric background.</summary>
    public bool FoliaFumeGeometry { get => _FoliaFumeGeometry; set => Set(ref _FoliaFumeGeometry, value); }
    private float _FoliaFumeGeometryOpacity = .5f;
    /// <summary>Gets or sets geometry opacity.</summary>
    public float FoliaFumeGeometryOpacity { get => _FoliaFumeGeometryOpacity; set => Set(ref _FoliaFumeGeometryOpacity, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .5f); }
    private float _FoliaFumeGlow = 1;
    /// <summary>Gets or sets glow intensity.</summary>
    public float FoliaFumeGlow { get => _FoliaFumeGlow; set => Set(ref _FoliaFumeGlow, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : 1); }
    private bool _FoliaDioramaSoul = true;
    /// <summary>Gets or sets soul drift.</summary>
    public bool FoliaDioramaSoul { get => _FoliaDioramaSoul; set => Set(ref _FoliaDioramaSoul, value); }
    private bool _FoliaDioramaSoulActive = false;
    /// <summary>Gets or sets drift while singing.</summary>
    public bool FoliaDioramaSoulActive { get => _FoliaDioramaSoulActive; set => Set(ref _FoliaDioramaSoulActive, value); }
    private float _FoliaDioramaSoulStrength = 1;
    /// <summary>Gets or sets soul strength.</summary>
    public float FoliaDioramaSoulStrength { get => _FoliaDioramaSoulStrength; set => Set(ref _FoliaDioramaSoulStrength, float.IsFinite(value) ? Math.Clamp(value, 0f, 1.5f) : 1); }
    private bool _FoliaDioramaGlow = true;
    /// <summary>Gets or sets singing glow.</summary>
    public bool FoliaDioramaGlow { get => _FoliaDioramaGlow; set => Set(ref _FoliaDioramaGlow, value); }
    private float _FoliaDioramaGlowStrength = 1;
    /// <summary>Gets or sets glow strength.</summary>
    public float FoliaDioramaGlowStrength { get => _FoliaDioramaGlowStrength; set => Set(ref _FoliaDioramaGlowStrength, float.IsFinite(value) ? Math.Clamp(value, 0f, 1.5f) : 1); }
    private bool _FoliaDioramaGradient = false;
    /// <summary>Gets or sets progressive lyric color.</summary>
    public bool FoliaDioramaGradient { get => _FoliaDioramaGradient; set => Set(ref _FoliaDioramaGradient, value); }
    private float _FoliaDioramaParticleScale = 1;
    /// <summary>Gets or sets particle size.</summary>
    public float FoliaDioramaParticleScale { get => _FoliaDioramaParticleScale; set => Set(ref _FoliaDioramaParticleScale, float.IsFinite(value) ? Math.Clamp(value, 0.25f, 3f) : 1); }
    private float _FoliaDioramaParticleGlow = .65f;
    /// <summary>Gets or sets particle glow.</summary>
    public float FoliaDioramaParticleGlow { get => _FoliaDioramaParticleGlow; set => Set(ref _FoliaDioramaParticleGlow, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : .65f); }
    private bool _FoliaTemperaTransitions = true;
    /// <summary>Gets or sets scene transitions.</summary>
    public bool FoliaTemperaTransitions { get => _FoliaTemperaTransitions; set => Set(ref _FoliaTemperaTransitions, value); }
    private bool _FoliaTemperaBlocks = true;
    /// <summary>Gets or sets composition blocks.</summary>
    public bool FoliaTemperaBlocks { get => _FoliaTemperaBlocks; set => Set(ref _FoliaTemperaBlocks, value); }
    private bool _FoliaTemperaDecor = true;
    /// <summary>Gets or sets decorations.</summary>
    public bool FoliaTemperaDecor { get => _FoliaTemperaDecor; set => Set(ref _FoliaTemperaDecor, value); }
    private bool _FoliaTemperaInversion = true;
    /// <summary>Gets or sets text inversion.</summary>
    public bool FoliaTemperaInversion { get => _FoliaTemperaInversion; set => Set(ref _FoliaTemperaInversion, value); }
    private bool _FoliaTemperaPostProcess = true;
    /// <summary>Gets or sets post processing.</summary>
    public bool FoliaTemperaPostProcess { get => _FoliaTemperaPostProcess; set => Set(ref _FoliaTemperaPostProcess, value); }
    private float _FoliaTemperaGrain = .2f;
    /// <summary>Gets or sets grain.</summary>
    public float FoliaTemperaGrain { get => _FoliaTemperaGrain; set => Set(ref _FoliaTemperaGrain, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .2f); }
    private float _FoliaTemperaContrast = 0;
    /// <summary>Gets or sets contrast.</summary>
    public float FoliaTemperaContrast { get => _FoliaTemperaContrast; set => Set(ref _FoliaTemperaContrast, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0); }
    private float _FoliaTemperaRgbShift = 0;
    /// <summary>Gets or sets rgb shift.</summary>
    public float FoliaTemperaRgbShift { get => _FoliaTemperaRgbShift; set => Set(ref _FoliaTemperaRgbShift, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0); }
    private float _FoliaTemperaVignette = .85f;
    /// <summary>Gets or sets vignette.</summary>
    public float FoliaTemperaVignette { get => _FoliaTemperaVignette; set => Set(ref _FoliaTemperaVignette, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : .85f); }
    private float _FoliaTemperaLens = .3f;
    /// <summary>Gets or sets lens curvature.</summary>
    public float FoliaTemperaLens { get => _FoliaTemperaLens; set => Set(ref _FoliaTemperaLens, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : .3f); }
    private float _FoliaLumiereLight = 1;
    /// <summary>Gets or sets light intensity.</summary>
    public float FoliaLumiereLight { get => _FoliaLumiereLight; set => Set(ref _FoliaLumiereLight, float.IsFinite(value) ? Math.Clamp(value, 0.3f, 2f) : 1); }
    private float _FoliaLumiereAudio = 1;
    /// <summary>Gets or sets audio response.</summary>
    public float FoliaLumiereAudio { get => _FoliaLumiereAudio; set => Set(ref _FoliaLumiereAudio, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : 1); }
    private float _FoliaLumiereFog = 1;
    /// <summary>Gets or sets fog density.</summary>
    public float FoliaLumiereFog { get => _FoliaLumiereFog; set => Set(ref _FoliaLumiereFog, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : 1); }
    private float _FoliaLumiereDarkField = .75f;
    /// <summary>Gets or sets dark field.</summary>
    public float FoliaLumiereDarkField { get => _FoliaLumiereDarkField; set => Set(ref _FoliaLumiereDarkField, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .75f); }
    private float _FoliaLumiereBloom = 1;
    /// <summary>Gets or sets graphics bloom.</summary>
    public float FoliaLumiereBloom { get => _FoliaLumiereBloom; set => Set(ref _FoliaLumiereBloom, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : 1); }
    private float _FoliaLumiereTextBloom = 1;
    /// <summary>Gets or sets text bloom.</summary>
    public float FoliaLumiereTextBloom { get => _FoliaLumiereTextBloom; set => Set(ref _FoliaLumiereTextBloom, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : 1); }
    private float _FoliaLumiereUnlitOpacity = .22f;
    /// <summary>Gets or sets unlit text opacity.</summary>
    public float FoliaLumiereUnlitOpacity { get => _FoliaLumiereUnlitOpacity; set => Set(ref _FoliaLumiereUnlitOpacity, float.IsFinite(value) ? Math.Clamp(value, .05f, .6f) : .22f); }
    private float _FoliaLumiereMotes = 1;
    /// <summary>Gets or sets mote amount.</summary>
    public float FoliaLumiereMotes { get => _FoliaLumiereMotes; set => Set(ref _FoliaLumiereMotes, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : 1); }
    private float _FoliaLumiereEcho = 1;
    /// <summary>Gets or sets background lyric echoes.</summary>
    public float FoliaLumiereEcho { get => _FoliaLumiereEcho; set => Set(ref _FoliaLumiereEcho, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : 1); }
    private float _FoliaLumiereDecay = 1;
    /// <summary>Gets or sets trail decay.</summary>
    public float FoliaLumiereDecay { get => _FoliaLumiereDecay; set => Set(ref _FoliaLumiereDecay, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : 1); }
    private bool _FoliaLumiereLineArt = true;
    /// <summary>Gets or sets line art.</summary>
    public bool FoliaLumiereLineArt { get => _FoliaLumiereLineArt; set => Set(ref _FoliaLumiereLineArt, value); }
    private bool _FoliaLumiereFrontBokeh = true;
    /// <summary>Gets or sets foreground bokeh.</summary>
    public bool FoliaLumiereFrontBokeh { get => _FoliaLumiereFrontBokeh; set => Set(ref _FoliaLumiereFrontBokeh, value); }
    private bool _FoliaLumiereTrails = true;
    /// <summary>Gets or sets text trails.</summary>
    public bool FoliaLumiereTrails { get => _FoliaLumiereTrails; set => Set(ref _FoliaLumiereTrails, value); }
    private bool _FoliaLumiereFrame = true;
    /// <summary>Gets or sets overlay frame.</summary>
    public bool FoliaLumiereFrame { get => _FoliaLumiereFrame; set => Set(ref _FoliaLumiereFrame, value); }
    private bool _FoliaLumiereTextOnly = false;
    /// <summary>Gets or sets text only.</summary>
    public bool FoliaLumiereTextOnly { get => _FoliaLumiereTextOnly; set => Set(ref _FoliaLumiereTextOnly, value); }
    private float _FoliaLumiereThemeMix = .3f;
    /// <summary>Gets or sets theme color mix.</summary>
    public float FoliaLumiereThemeMix { get => _FoliaLumiereThemeMix; set => Set(ref _FoliaLumiereThemeMix, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .3f); }
    private bool _FoliaLatentMesh = true;
    /// <summary>Gets or sets mesh gradient layer.</summary>
    public bool FoliaLatentMesh { get => _FoliaLatentMesh; set => Set(ref _FoliaLatentMesh, value); }
    private bool _FoliaLatentDither = true;
    /// <summary>Gets or sets dithering layer.</summary>
    public bool FoliaLatentDither { get => _FoliaLatentDither; set => Set(ref _FoliaLatentDither, value); }
    private bool _FoliaLatentBeat = true;
    /// <summary>Gets or sets enhanced beat response.</summary>
    public bool FoliaLatentBeat { get => _FoliaLatentBeat; set => Set(ref _FoliaLatentBeat, value); }
    private float _FoliaLatentMeshSpeed = .3f;
    /// <summary>Gets or sets mesh base speed.</summary>
    public float FoliaLatentMeshSpeed { get => _FoliaLatentMeshSpeed; set => Set(ref _FoliaLatentMeshSpeed, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : .3f); }
    private float _FoliaLatentMeshAudioSpeed = 2;
    /// <summary>Gets or sets mesh audio speed.</summary>
    public float FoliaLatentMeshAudioSpeed { get => _FoliaLatentMeshAudioSpeed; set => Set(ref _FoliaLatentMeshAudioSpeed, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : 2); }
    private float _FoliaLatentDitherSpeed = .1f;
    /// <summary>Gets or sets dithering base speed.</summary>
    public float FoliaLatentDitherSpeed { get => _FoliaLatentDitherSpeed; set => Set(ref _FoliaLatentDitherSpeed, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : .1f); }
    private float _FoliaLatentDitherAudioSpeed = 1.2f;
    /// <summary>Gets or sets dithering audio speed.</summary>
    public float FoliaLatentDitherAudioSpeed { get => _FoliaLatentDitherAudioSpeed; set => Set(ref _FoliaLatentDitherAudioSpeed, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : 1.2f); }
    private float _FoliaLatentSize = 2.5f;
    /// <summary>Gets or sets dithering size.</summary>
    public float FoliaLatentSize { get => _FoliaLatentSize; set => Set(ref _FoliaLatentSize, float.IsFinite(value) ? Math.Clamp(value, 0.5f, 8f) : 2.5f); }
    private float _FoliaLatentOpacity = .55f;
    /// <summary>Gets or sets dithering opacity.</summary>
    public float FoliaLatentOpacity { get => _FoliaLatentOpacity; set => Set(ref _FoliaLatentOpacity, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .55f); }
    private float _FoliaLatentDistortion = .8f;
    /// <summary>Gets or sets mesh distortion.</summary>
    public float FoliaLatentDistortion { get => _FoliaLatentDistortion; set => Set(ref _FoliaLatentDistortion, float.IsFinite(value) ? Math.Clamp(value, 0f, 2f) : .8f); }
    private float _FoliaLatentSwirl = .1f;
    /// <summary>Gets or sets mesh swirl.</summary>
    public float FoliaLatentSwirl { get => _FoliaLatentSwirl; set => Set(ref _FoliaLatentSwirl, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .1f); }
    private float _FoliaNomandSize = 3;
    /// <summary>Gets or sets dithering size.</summary>
    public float FoliaNomandSize { get => _FoliaNomandSize; set => Set(ref _FoliaNomandSize, float.IsFinite(value) ? Math.Clamp(value, 0.5f, 20f) : 3); }
    private float _FoliaNomandSteps = 4;
    /// <summary>Gets or sets color steps.</summary>
    public float FoliaNomandSteps { get => _FoliaNomandSteps; set => Set(ref _FoliaNomandSteps, float.IsFinite(value) ? MathF.Round(Math.Clamp(value, 1f, 7f)) : 4); }
    private bool _FoliaNomandOriginal = false;
    /// <summary>Gets or sets original colors.</summary>
    public bool FoliaNomandOriginal { get => _FoliaNomandOriginal; set => Set(ref _FoliaNomandOriginal, value); }
    private bool _FoliaNomandInverted = false;
    /// <summary>Gets or sets inverted.</summary>
    public bool FoliaNomandInverted { get => _FoliaNomandInverted; set => Set(ref _FoliaNomandInverted, value); }
    private float _FoliaNomandGlassSize = .5f;
    /// <summary>Gets or sets fluted glass size.</summary>
    public float FoliaNomandGlassSize { get => _FoliaNomandGlassSize; set => Set(ref _FoliaNomandGlassSize, float.IsFinite(value) ? Math.Clamp(value, 0.1f, 1f) : .5f); }
    private float _FoliaNomandGlassDistortion = .5f;
    /// <summary>Gets or sets fluted glass distortion.</summary>
    public float FoliaNomandGlassDistortion { get => _FoliaNomandGlassDistortion; set => Set(ref _FoliaNomandGlassDistortion, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .5f); }
    private float _FoliaNomandGlassBlur = .08f;
    /// <summary>Gets or sets fluted glass blur.</summary>
    public float FoliaNomandGlassBlur { get => _FoliaNomandGlassBlur; set => Set(ref _FoliaNomandGlassBlur, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .08f); }
    private float _FoliaNomandPaperContrast = .32f;
    /// <summary>Gets or sets paper contrast.</summary>
    public float FoliaNomandPaperContrast { get => _FoliaNomandPaperContrast; set => Set(ref _FoliaNomandPaperContrast, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .32f); }
    private float _FoliaNomandPaperRoughness = .42f;
    /// <summary>Gets or sets paper roughness.</summary>
    public float FoliaNomandPaperRoughness { get => _FoliaNomandPaperRoughness; set => Set(ref _FoliaNomandPaperRoughness, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .42f); }
    private float _FoliaNomandPaperFiber = .3f;
    /// <summary>Gets or sets paper fiber.</summary>
    public float FoliaNomandPaperFiber { get => _FoliaNomandPaperFiber; set => Set(ref _FoliaNomandPaperFiber, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .3f); }
    private float _FoliaNomandDotSize = .5f;
    /// <summary>Gets or sets halftone size.</summary>
    public float FoliaNomandDotSize { get => _FoliaNomandDotSize; set => Set(ref _FoliaNomandDotSize, float.IsFinite(value) ? Math.Clamp(value, .1f, 1f) : .5f); }
    private float _FoliaNomandDotRadius = 1.25f;
    /// <summary>Gets or sets halftone radius.</summary>
    public float FoliaNomandDotRadius { get => _FoliaNomandDotRadius; set => Set(ref _FoliaNomandDotRadius, float.IsFinite(value) ? Math.Clamp(value, .1f, 2f) : 1.25f); }
    private float _FoliaNomandDotContrast = .4f;
    /// <summary>Gets or sets halftone contrast.</summary>
    public float FoliaNomandDotContrast { get => _FoliaNomandDotContrast; set => Set(ref _FoliaNomandDotContrast, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .4f); }
    private bool _FoliaNomandDotOriginal = false;
    /// <summary>Gets or sets halftone original colors.</summary>
    public bool FoliaNomandDotOriginal { get => _FoliaNomandDotOriginal; set => Set(ref _FoliaNomandDotOriginal, value); }
    private bool _FoliaNomandDotInverted = false;
    /// <summary>Gets or sets halftone inverted.</summary>
    public bool FoliaNomandDotInverted { get => _FoliaNomandDotInverted; set => Set(ref _FoliaNomandDotInverted, value); }
    private float _FoliaNomandLensSpread = .45f;
    /// <summary>Gets or sets lens spread.</summary>
    public float FoliaNomandLensSpread { get => _FoliaNomandLensSpread; set => Set(ref _FoliaNomandLensSpread, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .45f); }
    private float _FoliaNomandLensBulge = .3f;
    /// <summary>Gets or sets lens bulge.</summary>
    public float FoliaNomandLensBulge { get => _FoliaNomandLensBulge; set => Set(ref _FoliaNomandLensBulge, float.IsFinite(value) ? Math.Clamp(value, -1f, 1f) : .3f); }
    private float _FoliaNomandLensDispersion = .65f;
    /// <summary>Gets or sets lens dispersion.</summary>
    public float FoliaNomandLensDispersion { get => _FoliaNomandLensDispersion; set => Set(ref _FoliaNomandLensDispersion, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .65f); }
    private bool _FoliaNomandOverlay = true;
    /// <summary>Gets or sets background overlay.</summary>
    public bool FoliaNomandOverlay { get => _FoliaNomandOverlay; set => Set(ref _FoliaNomandOverlay, value); }
    private float _FoliaNomandOverlayOpacity = .35f;
    /// <summary>Gets or sets overlay opacity.</summary>
    public float FoliaNomandOverlayOpacity { get => _FoliaNomandOverlayOpacity; set => Set(ref _FoliaNomandOverlayOpacity, float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : .35f); }
}
