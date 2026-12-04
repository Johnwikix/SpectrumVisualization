using System;
using Vortice.Direct3D12;

namespace WinExSpectrumTest.Rendering;

/// <summary>Borrowed, optional timestamps for the reconstruction recorded by a Machi scene.</summary>
internal readonly struct MachiReconstructionTiming(ID3D12QueryHeap? queries)
{
    // Keep the scene queries separate from host AA if the SDK fails and the host draws a fallback.
    internal const uint FirstQuery = 2;

    internal void Begin(ID3D12GraphicsCommandList commands)
    {
        if (queries != null) commands.EndQuery(queries, QueryType.Timestamp, FirstQuery);
    }

    internal void End(ID3D12GraphicsCommandList commands)
    {
        if (queries != null) commands.EndQuery(queries, QueryType.Timestamp, FirstQuery + 1);
    }
}

internal sealed unsafe partial class GpuGraphics
{
    private ID3D12QueryHeap? _aaQueries;
    private ID3D12Resource? _aaReadback;
    private ulong* _aaTimestamps;
    private double _aaTickMilliseconds;
    private ulong _aaPendingFence;
    private long _aaNextSampleAt;
    private bool _aaMeasureFrame, _aaRecorded, _aaAcceptPending, _aaTimingUnavailable;
    private (ReconstructionMode Mode, bool RayReconstruction) _aaSampleMode;
    private GpuRenderSize _aaSampleSize;

    internal double? LastAntialiasMilliseconds { get; private set; }

    private void BeginAntialiasTimingFrame()
    {
        LastAntialiasMilliseconds = null;
        _aaMeasureFrame = false;
        _aaRecorded = false;
        if (!CaptureTimings)
        {
            _aaAcceptPending = false;
            return;
        }

        if (_aaTimingUnavailable || Environment.TickCount64 < _aaNextSampleAt ||
            (_activeMode == ReconstructionMode.Off &&
                !(_stageOwnsReconstruction && _machiDenoising == MachiDenoisingMode.RayReconstruction)) ||
            (_aaPendingFence != 0 && _fence.CompletedValue < _aaPendingFence)) return;

        if (_aaQueries == null)
        {
            try
            {
                _queue.GetTimestampFrequency(out ulong frequency).CheckError();
                if (frequency == 0) throw new InvalidOperationException("GPU timestamp frequency is zero.");
                _aaTickMilliseconds = 1000d / frequency;
                _aaQueries = _device.CreateQueryHeap<ID3D12QueryHeap>(new QueryHeapDescription
                    { Type = QueryHeapType.Timestamp, Count = MachiReconstructionTiming.FirstQuery + 2 });
                _aaReadback = _device.CreateCommittedResource(new HeapProperties(HeapType.Readback), HeapFlags.None,
                    ResourceDescription.Buffer(2 * sizeof(ulong)), ResourceStates.CopyDest);
                _aaTimestamps = _aaReadback.Map<ulong>(0);
            }
            catch (Exception ex)
            {
                // Optional diagnostics must not take down rendering or retry every frame.
                DisposeAntialiasTiming();
                _aaTimingUnavailable = true;
                App.WriteCrashLog("GPU timing", ex.Message, ex);
                return;
            }
        }
        _aaMeasureFrame = true;
    }

    private void BeginAntialiasTiming()
    {
        if (_aaMeasureFrame) _commands.EndQuery(_aaQueries!, QueryType.Timestamp, 0);
    }

    private void EndAntialiasTiming()
    {
        if (!_aaMeasureFrame) return;
        _commands.EndQuery(_aaQueries!, QueryType.Timestamp, 1);
        _aaRecorded = true;
    }

    private void ResolveAntialiasTiming()
    {
        if (!CaptureTimings || _aaQueries == null) return;

        var reconstruction = Reconstruction;
        var mode = (Mode: reconstruction.Active, RayReconstruction: reconstruction.Machi == MachiRenderStatus.RayReconstruction);
        var size = RenderSize;
        // Compare against what this frame actually recorded. The SDK can fail after the
        // frame starts, and a completed RR sample must never appear beside fallback AA.
        if (_aaPendingFence != 0 && _fence.CompletedValue >= _aaPendingFence)
        {
            if (_aaAcceptPending && _aaSampleMode == mode && _aaSampleSize == size &&
                _aaTimestamps[1] >= _aaTimestamps[0])
                LastAntialiasMilliseconds = (_aaTimestamps[1] - _aaTimestamps[0]) * _aaTickMilliseconds;
            _aaPendingFence = 0;
        }

        bool machiReconstructed = _aaMeasureFrame && _stageOwnsReconstruction &&
            (mode.RayReconstruction || mode.Mode >= ReconstructionMode.XeSS);
        if (!_aaRecorded && !machiReconstructed) return;

        // Both Machi and host AA use the post queue. The pipelined scene list
        // never records these queries, so one fence also protects the readback.
        _commands.ResolveQueryData(_aaQueries, QueryType.Timestamp,
            machiReconstructed ? MachiReconstructionTiming.FirstQuery : 0, 2, _aaReadback!, 0);
        _aaRecorded = true;
        _aaSampleMode = mode;
        _aaSampleSize = size;
    }

    private void CommitAntialiasTiming(ulong fence)
    {
        if (!_aaRecorded) return;
        _aaPendingFence = fence;
        _aaAcceptPending = true;
        _aaNextSampleAt = Environment.TickCount64 + 250;
    }

    private void DisposeAntialiasTiming()
    {
        if (_aaTimestamps != null) _aaReadback!.Unmap(0);
        _aaTimestamps = null;
        DisposeResource(_aaReadback);
        _aaReadback = null;
        DisposeResource(_aaQueries);
        _aaQueries = null;
    }
}
