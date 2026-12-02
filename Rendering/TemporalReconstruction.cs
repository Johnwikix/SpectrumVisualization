using WinExSpectrumTest.Service;
using System;
using System.Runtime.InteropServices;
using Vortice.Direct3D12;

namespace WinExSpectrumTest.Rendering;

/// <summary>Stable algorithm identifiers shared with the native adapter ABI.</summary>
internal enum ReconstructionMode { Off, Fxaa, Smaa, XeSS, Fsr, Dlss }

/// <summary>Resources and camera state required by temporal reconstruction. Motion is unjittered current-to-previous input pixels.</summary>
internal readonly record struct TemporalFrame(float JitterX, float JitterY, bool Reset);

/// <summary>Perspective camera metadata matching the effect's non-inverted depth buffer.</summary>
internal readonly record struct TemporalCamera(float NearPlane, float FarPlane, float VerticalFieldOfView);

internal sealed class ReconstructionSizeException : Exception
{
    internal ReconstructionSizeException() : base("The requested reconstruction resolution is outside the SDK's supported range.") { }
}

/// <summary>Optional effect contract. Particles and other non-temporal overlays are drawn after reconstruction.</summary>
internal interface ITemporalGpuEffect
{
    /// <summary>Requests a new history before jitter is selected for a discontinuous scene change.</summary>
    bool ResetHistoryRequested => false;
    /// <summary>Creates or disables temporal-only effect resources at a drained frame boundary.</summary>
    void ConfigureTemporal(bool enabled);
    /// <summary>Supplies jitter and discontinuity state before simulation and scene recording.</summary>
    void SetTemporalFrame(in TemporalFrame frame);
    /// <summary>Gets the current perspective projection used to produce Depth.</summary>
    TemporalCamera Camera { get; }
    /// <summary>Gets non-inverted device depth in [0,1], in NON_PIXEL_SHADER_RESOURCE state after RecordScene.</summary>
    ID3D12Resource Depth { get; }
    /// <summary>Gets unjittered current-to-previous input-pixel velocity, RG16F, in NON_PIXEL_SHADER_RESOURCE state.</summary>
    ID3D12Resource Motion { get; }
    /// <summary>Gets the [0,1] responsive-pixel mask in NON_PIXEL_SHADER_RESOURCE state.</summary>
    ID3D12Resource Reactive { get; }
    /// <summary>Draws output-resolution overlays into the reconstructed linear target.</summary>
    void RecordOverlay(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target);
}

/// <summary>Owns one vendor context on the render thread. No delegate or reflection-based native marshaling.</summary>
internal sealed unsafe partial class TemporalReconstruction : IDisposable
{
    private nint _context;
    private ReconstructionMode _mode;
    private int _preset;
    private uint _frame;
    private bool _reset = true;
    internal GpuRenderSize Size { get; private set; }
    // The pinned DLSS context can corrupt output when Evaluate records
    // while the preceding dispatch is still executing. Scene submission can still overlap it.
    internal bool RequiresPreviousDispatchCompletion { get; private init; }

    internal static bool RetainDevice(nint device)
    {
        try { return ReconstructionRetainDevice(device) != 0; }
        catch (DllNotFoundException ex) { AppLog.Caught(ex); return false; }
        catch (EntryPointNotFoundException ex) { AppLog.Caught(ex); return false; }
        catch (BadImageFormatException ex) { AppLog.Caught(ex); return false; }
    }

    internal static void ReleaseDevice(nint device) => ReconstructionReleaseDevice(device);

    internal static uint Capabilities(ID3D12Device device)
    {
        try { return ReconstructionCapabilities(device.NativePointer); }
        catch (DllNotFoundException caughtException) { AppLog.Caught(caughtException); return 0; }
        catch (EntryPointNotFoundException caughtException2) { AppLog.Caught(caughtException2); return 0; }
        catch (BadImageFormatException caughtException3) { AppLog.Caught(caughtException3); return 0; }
    }

    internal static TemporalReconstruction Create(ID3D12Device device, ID3D12GraphicsCommandList? commands,
        ReconstructionMode mode, string preset, in GpuRenderSize size, bool reactiveMask = true)
    {
        int p = DlssPreset(preset);
        int result = ReconstructionCreate(device.NativePointer, commands?.NativePointer ?? 0, (int)mode, p,
            (uint)size.OutputWidth, (uint)size.OutputHeight, (uint)size.Width, (uint)size.Height, reactiveMask ? 1u : 0, out nint context);
        if (result == -30) throw new ReconstructionSizeException();
        if (result != 0) throw new InvalidOperationException($"{mode} initialization failed ({result}).");
        return new TemporalReconstruction
        {
            _context = context,
            _mode = mode,
            _preset = p,
            Size = size,
            RequiresPreviousDispatchCompletion = mode == ReconstructionMode.Dlss
        };
    }

    /// <summary>Updates dimensions at a drained boundary using the provider's existing context if supported.</summary>
    internal bool TryReconfigure(ReconstructionMode mode, string preset, in GpuRenderSize size)
    {
        if (mode != _mode || (mode == ReconstructionMode.Dlss && _preset != DlssPreset(preset))) return false;
        if ((Size.Width != size.Width || Size.Height != size.Height ||
            Size.OutputWidth != size.OutputWidth || Size.OutputHeight != size.OutputHeight) &&
            (mode == ReconstructionMode.Dlss || ReconstructionTryResize(_context, (uint)size.OutputWidth,
                (uint)size.OutputHeight, (uint)size.Width, (uint)size.Height) == 0)) return false;

        Size = size;
        Reset();
        return true;
    }

    private static int DlssPreset(string preset) => preset switch { "j" => 10, "l" => 12, "m" => 13, _ => 11 };

    internal void Reset() { _reset = true; _frame = 0; }

    internal TemporalFrame BeginFrame(double elapsed)
    {
        if (elapsed > .25 || elapsed <= 0) Reset();
        return Sample(Size, _frame, _reset);
    }

    internal static TemporalFrame Sample(in GpuRenderSize size, uint index, bool reset)
    {
        int phases = Math.Max(8, (int)Math.Ceiling(8.0 * size.OutputWidth * size.OutputWidth / ((double)size.Width * size.Width)));
        uint sample = index % (uint)phases + 1;
        return new(Halton(sample, 2) - .5f, Halton(sample, 3) - .5f, reset);
    }

    private static float Halton(uint index, uint radix)
    {
        float result = 0, fraction = 1;
        while (index > 0) { fraction /= radix; result += fraction * (index % radix); index /= radix; }
        return result;
    }

    /// <summary>Inputs must be NON_PIXEL_SHADER_RESOURCE and output UAV, preserved across the SDK call.</summary>
    internal void Record(ID3D12GraphicsCommandList commands, ID3D12Resource color, ITemporalGpuEffect effect,
        ID3D12Resource output, in TemporalFrame frame, double elapsed)
    {
        int result = Execute(commands, color, effect.Depth, effect.Motion, effect.Reactive, output, effect.Camera, frame, elapsed);
        if (result != 0) throw new InvalidOperationException($"Temporal reconstruction dispatch failed ({result}).");
    }

    internal int Execute(ID3D12GraphicsCommandList commands, ID3D12Resource color, ID3D12Resource depth,
        ID3D12Resource motion, ID3D12Resource? reactive, ID3D12Resource output, in TemporalCamera camera, in TemporalFrame frame, double elapsed)
    {
        NativeFrame args = new()
        {
            Color = color.NativePointer, Depth = depth.NativePointer, Motion = motion.NativePointer,
            Reactive = reactive?.NativePointer ?? 0, Output = output.NativePointer,
            Width = (uint)Size.Width, Height = (uint)Size.Height,
            JitterX = frame.JitterX, JitterY = frame.JitterY, Milliseconds = (float)Math.Clamp(elapsed * 1000, 1, 250), Reset = frame.Reset ? 1u : 0,
            NearPlane = camera.NearPlane, FarPlane = camera.FarPlane, VerticalFieldOfView = camera.VerticalFieldOfView
        };
        int result = ReconstructionExecute(_context, commands.NativePointer, &args);
        if (result == 0)
        {
            _reset = false;
            _frame++;
        }
        return result;
    }

    public void Dispose()
    {
        nint context = _context;
        _context = 0;
        if (context != 0) ReconstructionDestroy(context);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeFrame
    {
        public nint Color, Depth, Motion, Reactive, Output;
        public uint Width, Height;
        public float JitterX, JitterY, Milliseconds;
        public uint Reset;
        public float NearPlane, FarPlane, VerticalFieldOfView, Padding;
    }

    [LibraryImport("Spectrum.Reconstruction", EntryPoint = "ReconstructionCapabilities")]
    private static partial uint ReconstructionCapabilities(nint device);
    [LibraryImport("Spectrum.Reconstruction", EntryPoint = "ReconstructionRetainDevice")]
    private static partial int ReconstructionRetainDevice(nint device);
    [LibraryImport("Spectrum.Reconstruction", EntryPoint = "ReconstructionReleaseDevice")]
    private static partial void ReconstructionReleaseDevice(nint device);
    [LibraryImport("Spectrum.Reconstruction", EntryPoint = "ReconstructionCreateV3")]
    private static partial int ReconstructionCreate(nint device, nint commands, int mode, int preset, uint width, uint height,
        uint inputWidth, uint inputHeight, uint reactiveMask, out nint context);
    [LibraryImport("Spectrum.Reconstruction", EntryPoint = "ReconstructionTryResize")]
    private static partial int ReconstructionTryResize(nint context, uint width, uint height, uint inputWidth, uint inputHeight);
    [LibraryImport("Spectrum.Reconstruction", EntryPoint = "ReconstructionExecute")]
    private static partial int ReconstructionExecute(nint context, nint commands, NativeFrame* frame);
    [LibraryImport("Spectrum.Reconstruction", EntryPoint = "ReconstructionDestroy")]
    private static partial void ReconstructionDestroy(nint context);
}
