using WinExSpectrumTest.Service;
using System;
using System.Diagnostics;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using Vortice.DXGI;

namespace WinExSpectrumTest.Rendering;

internal sealed unsafe partial class GpuGraphics
{
    private const int BackBufferCount = 2;
    private const int PresentationPollMilliseconds = 50;
    private SwapChainFlags _swapChainFlags;
    private WaitHandle? _frameLatencyHandle;
    private WaitHandle[]? _presentationWaits;
    private bool _presentationSlotReserved;

    internal bool VerticalSyncEnabled { get; set; }
    internal bool AllowsTearing => (_swapChainFlags & SwapChainFlags.AllowTearing) != 0;
    internal bool PresentAllowsTearing => !VerticalSyncEnabled && AllowsTearing;
    internal uint PresentationSyncInterval => VerticalSyncEnabled ? 1u : 0u;

    private void CreatePresentationSwapChain(int width, int height, bool requestTearing)
    {
        _swapChainFlags = SwapChainFlags.FrameLatencyWaitableObject;
        if (requestTearing && _factory.PresentAllowTearing)
        {
            try
            {
                _swapChain = CreateCompositionChain(width, height, _swapChainFlags | SwapChainFlags.AllowTearing);
                _swapChainFlags |= SwapChainFlags.AllowTearing;
            }
            catch (Exception ex) when (ex.HResult is unchecked((int)0x887A0001) or unchecked((int)0x887A0004) or unchecked((int)0x80070057))
            {
                AppLog.Caught(ex);
                // Some composition configurations reject tearing despite factory support.
                // Keep rendering with an explicitly reported composed presentation path.
            }
        }
        _swapChain ??= CreateCompositionChain(width, height, _swapChainFlags);
        _swapChain.MaximumFrameLatency = BackBufferCount;
        _frameLatencyHandle = new FrameLatencyWaitHandle(_swapChain.FrameLatencyWaitableObject);
    }

    private IDXGISwapChain3 CreateCompositionChain(int width, int height, SwapChainFlags flags)
    {
        using var chain = _factory.CreateSwapChainForComposition(_queue,
            new SwapChainDescription1((uint)width, (uint)height, OutputFormat, false, Usage.RenderTargetOutput,
                BackBufferCount, Scaling.Stretch, SwapEffect.FlipSequential, AlphaMode.Ignore, flags), null);
        return chain.QueryInterface<IDXGISwapChain3>();
    }

    private PresentFlags PresentationFlags(bool nonblocking) =>
        (PresentAllowsTearing ? PresentFlags.AllowTearing : PresentFlags.None) |
        (nonblocking ? PresentFlags.DoNotWait : PresentFlags.None);

    internal bool WaitForPresentationSlot(WaitHandle wake, long rebuildDeadline)
    {
        // The first complete image binds the composition chain. Resizes similarly
        // submit a replacement before publishing the new dimensions to the panel.
        if (!VerticalSyncEnabled || !_attached || _resized || _presentationSlotReserved ||
            _frameLatencyHandle is not { SafeWaitHandle.IsInvalid: false } latency) return true;

        long now = Stopwatch.GetTimestamp();
        if (now >= rebuildDeadline) return false;
        // Bound the wait if composition stalls. The next Present remains nonblocking
        // and requests the same sync interval even if the latency handle timed out.
        int timeout = PresentationPollMilliseconds;
        if (rebuildDeadline != long.MaxValue)
            timeout = (int)Math.Ceiling(Math.Min(timeout, Stopwatch.GetElapsedTime(now, rebuildDeadline).TotalMilliseconds));

        _presentationWaits ??= [wake, latency];
        int ready = WaitHandle.WaitAny(_presentationWaits, timeout);
        if (ready == 0) return false;

        // Carry readiness through frames that only advance uploads. Present consumes it.
        _presentationSlotReserved = ready == 1;
        return rebuildDeadline == long.MaxValue || Stopwatch.GetTimestamp() < rebuildDeadline;
    }

    private sealed class FrameLatencyWaitHandle : WaitHandle
    {
        internal FrameLatencyWaitHandle(nint handle) => SafeWaitHandle = new SafeWaitHandle(handle, ownsHandle: true);
    }
}
