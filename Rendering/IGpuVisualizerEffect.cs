using ComputeSharp;
using System;
using Vortice.Direct3D12;
using WinExSpectrumTest.Audio;

namespace WinExSpectrumTest.Rendering;

/// <summary>Describes the output and internal scene sizes in physical pixels.</summary>
internal readonly record struct GpuRenderSize(int OutputWidth, int OutputHeight, int Width, int Height)
{
    internal float PixelsPerDip { get; init; } = 1;
    internal int BottomInsetPixels { get; init; }
    public static GpuRenderSize Create(int width, int height, int scale) => new(width, height,
        Math.Max(1, (int)((long)width * Math.Clamp(scale, 1, 100) / 100)),
        Math.Max(1, (int)((long)height * Math.Clamp(scale, 1, 100) / 100)));
}

/// <summary>Provides borrowed devices and the application's existing analyzer.</summary>
internal readonly record struct GpuEffectServices(GraphicsDevice Compute, ID3D12Device Device, SpectrumAnalyzer Analyzer,
    bool HardwareRaytracing = false)
{
    // Provides the output viewport and DPI for CPU scene preparation before the first Resize.
    internal GpuRenderSize InitialSize { get; init; }
    internal int InitialDetail { get; init; }
    internal Action<MachiFrameStatus>? PublishMachiFrameStatus { get; init; }
}

internal enum MachiFrameStatus { None, Loading, Ready, Unsupported, Failed }
internal enum MachiRenderStatus { Idle, Nrd, RayReconstruction, NrdFallback, Unavailable, NrdSuperResolution, Raw, RawSuperResolution }
internal enum MachiDenoisingMode { Nrd, RayReconstruction, None }

internal interface IMachiRenderEffect
{
    // Query before selecting host jitter. The stage owns denoising and reconstruction.
    bool UsesMachiReconstruction { get; }
    MachiDenoisingMode RequestedMachiDenoising { get; }
    ReconstructionMode MachiSuperResolution { get; }
    bool MachiUnsupportedScale { get; }
    void ConfigureMachi(in GpuRenderSize size, ReconstructionMode mode, string preset, MachiDenoisingMode denoising,
        bool waitForVendorInitialization = false);
    void ResetMachiHistory();
    bool HasMachiNeonPeak { get; }
    MachiRenderStatus MachiStatus { get; }
    bool WaitingForMachiVendorInitialization => false;
    void RecordScene(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target, MachiReconstructionTiming timing);
    void MachiFramePresented();
}

/// <summary>Records an opaque linear Rec.709 scene on the owning render thread.</summary>
/// <remarks>The host drains both queues before resize, replacement or disposal. Effects never present or release borrowed devices.</remarks>
internal interface IGpuVisualizerEffect : IDisposable
{
    /// <summary>Reports whether the recorded frame contains displayable content. Pending uploads still reach the GPU.</summary>
    bool CanPresentFrame => true;
    /// <summary>Uses relative scene brightness where 1 is diffuse white and 4 is the top of the HDR highlight range.</summary>
    bool UsesSceneHighlights => false;
    /// <summary>Preserves the diffuse slope as HDR gradients enter the highlight range.</summary>
    bool UsesContinuousHdrHighlights => false;
    /// <summary>Receives the active output mode on the render thread before preparing the frame.</summary>
    void SetHdrOutput(bool active) { }
    /// <summary>Allocates effect resources on the render thread.</summary>
    void Initialize(in GpuEffectServices services);
    /// <summary>Rebuilds size-dependent resources after the host drains all in-flight frames.</summary>
    void Resize(in GpuRenderSize size);
    /// <summary>Updates the simulation and completes compute work before direct rendering.</summary>
    void PrepareFrame(double elapsedSeconds, int detail);
    /// <summary>Records drawing into the supplied FP16 target without submitting the borrowed command list.</summary>
    void RecordScene(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target);
}

/// <summary>Optional frame storage for effects whose scene can overlap the previous frame's reconstruction.</summary>
internal interface IBufferedGpuEffect
{
    /// <summary>Allocates one or two slots at a drained boundary, sharing one ordered simulation.</summary>
    void ConfigureFrames(int count, int detail);
    /// <summary>Selects a slot only after its last GPU consumer has completed.</summary>
    void SelectFrame(int index);
}

/// <summary>Allows a GPU effect to update its bottom taskbar safe inset without rebuilding textures or SDK state.</summary>
internal interface IBottomInsetAwareGpuEffect
{
    void SetBottomInsetPixels(int bottomInsetPixels);
}
