using ComputeSharp;
using ComputeSharp.Interop;
using System;
using System.Threading;
using Vortice.Direct3D12;

namespace WinExSpectrumTest.Rendering;

/// <summary>Keeps the shared ComputeSharp device alive while warmup or a renderer owns resources.</summary>
internal sealed class GpuDeviceLease : IDisposable
{
    private static readonly object Gate = new();
    private static readonly object CapabilityGate = new();
    private static GraphicsDevice? _device;
    private static int _owners;
    private static nint _reconstructionDevice;
    private static bool _retentionAttempted;
    private static int _reconstructionCapabilities = -1;
    private bool _disposed;
    internal GraphicsDevice Device { get; }

    private GpuDeviceLease(GraphicsDevice device) => Device = device;

    internal unsafe ID3D12Device OpenNativeDevice()
    {
        Guid deviceId = new("189819F1-1DB6-4B57-BE54-1821339B85F7");
        void* native = null;
        InteropServices.GetID3D12Device(Device, &deviceId, &native);
        lock (Gate)
        {
            if (!_retentionAttempted)
            {
                _retentionAttempted = true;
                if (TemporalReconstruction.RetainDevice((nint)native)) _reconstructionDevice = (nint)native;
            }
        }
        return new ID3D12Device((nint)native);
    }

    internal uint? PreparedReconstructionCapabilities
    {
        get
        {
            int capabilities = Volatile.Read(ref _reconstructionCapabilities);
            return capabilities < 0 ? null : (uint)capabilities;
        }
    }

    internal uint GetReconstructionCapabilities(ID3D12Device device)
    {
        // SDK discovery can block for a while. Device acquisition and release of other
        // owners must remain independent so they can start rendering spatially.
        lock (CapabilityGate)
        {
            if (PreparedReconstructionCapabilities is uint prepared) return prepared;
            uint capabilities = TemporalReconstruction.Capabilities(device);
            Volatile.Write(ref _reconstructionCapabilities, (int)capabilities);
            return capabilities;
        }
    }

    internal static GpuDeviceLease Acquire()
    {
        lock (Gate)
        {
            _device ??= GraphicsDevice.GetDefault();
            _owners++;
            return new GpuDeviceLease(_device);
        }
    }

    public void Dispose()
    {
        lock (Gate)
        {
            if (_disposed) return;
            _disposed = true;
            if (--_owners != 0) return;
            var device = _device;
            _device = null;
            Volatile.Write(ref _reconstructionCapabilities, -1);
            nint reconstructionDevice = _reconstructionDevice;
            _reconstructionDevice = 0;
            _retentionAttempted = false;
            try
            {
                if (reconstructionDevice != 0) TemporalReconstruction.ReleaseDevice(reconstructionDevice);
            }
            finally
            {
                try { GpuPipelineCache.ReleaseDeviceCache(); }
                finally { device?.Dispose(); }
            }
        }
    }
}
