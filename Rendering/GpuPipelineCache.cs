using WinExSpectrumTest.Service;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using SharpGen.Runtime;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace WinExSpectrumTest.Rendering;

/// <summary>Reuses immutable PSOs on the leased device; driver blobs accelerate later processes.</summary>
internal static class GpuPipelineCache
{
    private static readonly object Gate = new();
    private static long _cacheGeneration;
    private static readonly string CacheDirectory = GetCacheDirectory();
    private static string GetCacheDirectory()
    {
        try { return Path.Combine(Windows.Storage.ApplicationData.Current.LocalCacheFolder.Path, "PipelineCache"); }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            return RenderCacheFile.DirectoryFor("PipelineCache");
        }
    }
    private static readonly Dictionary<(nint Device, string Key), ID3D12PipelineState> Pipelines = new();
    private static readonly Dictionary<nint, (string Key, bool Persistent)> Drivers = new();
    private static (string Key, bool Persistent) DriverIdentity(ID3D12Device device)
    {
        if (Drivers.TryGetValue(device.NativePointer, out var known)) return known;
        var identity = ReadDriverIdentity(device);
        Drivers.Add(device.NativePointer, identity);
        return identity;
    }

    private static (string Key, bool Persistent) ReadDriverIdentity(ID3D12Device device)
    {
        (string, bool) identity;
        try
        {
            using var factory = DXGI.CreateDXGIFactory2<IDXGIFactory4>(false);
            using var adapter = factory.EnumAdapterByLuid<IDXGIAdapter1>(System.Runtime.CompilerServices.Unsafe.BitCast<long, Vortice.Luid>(device.AdapterLuid));
            var info = adapter.Description1;
            bool available = adapter.CheckInterfaceSupport(typeof(IDXGIDevice).GUID, out long driver).Success && driver != 0;
            identity = (FormattableString.Invariant($"{device.AdapterLuid:X16}/{info.VendorId:X8}/{info.DeviceId:X8}/{info.SubsystemId:X8}/{info.Revision:X8}/{driver:X16}/{Environment.OSVersion.Version}"), available);
        }
        catch (SharpGenException caughtException) { AppLog.Caught(caughtException); identity = (device.AdapterLuid.ToString(), false); }
        return identity;
    }
    internal static int MemoryHits { get; private set; }
    internal static int DiskHits { get; private set; }
    internal static int Created { get; private set; }

    internal static ID3D12RootSignature CreateRootSignature(ID3D12Device device, RootSignatureDescription1 description, out string layoutKey)
    {
        var error = D3D12.D3D12SerializeVersionedRootSignature(new VersionedRootSignatureDescription(description), out var serialized);
        using (serialized)
        {
            if (serialized == null) throw new InvalidOperationException(error ?? "Could not serialize the D3D12 root signature.");
            layoutKey = Convert.ToHexString(SHA256.HashData(serialized.AsSpan()));
            return device.CreateRootSignature(0, serialized);
        }
    }

    // layout identifies the root signature and fixed pipeline variant at the call site. Shader edits invalidate automatically.
    internal static unsafe ID3D12PipelineState Create(ID3D12Device device, GraphicsPipelineStateDescription description, string layout)
    {
        lock (Gate)
        {
            var driver = DriverIdentity(device);
            string material = "graphics-pso-v2\n" + driver.Key + "\n" + layout + "\n"
                + Convert.ToHexString(SHA256.HashData(description.VertexShader.Span)) + "\n"
                + Convert.ToHexString(SHA256.HashData(description.PixelShader.Span));
            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
            var identity = (device.NativePointer, key);
            if (Pipelines.TryGetValue(identity, out var existing))
            {
                MemoryHits++;
                return existing.QueryInterface<ID3D12PipelineState>();
            }
            string directory = CacheDirectory;
            byte[]? cached = driver.Persistent ? RenderCacheFile.Read(directory, key, 64 * 1024 * 1024) : null;
            ID3D12PipelineState? pipeline = null;
            if (cached != null)
            {
                fixed (byte* pointer = cached)
                {
                    description.CachedPSO = new CachedPipelineState { CachedBlob = (nint)pointer, CachedBlobSizeInBytes = (nuint)cached.Length };
                    try { pipeline = device.CreateGraphicsPipelineState(description); DiskHits++; }
                    // Cached PSOs are driver-specific. An upgrade or incompatible blob simply rebuilds this pipeline.
                    catch (SharpGenException caughtException2) { AppLog.Caught(caughtException2); }
                    finally { description.CachedPSO = default; }
                }
            }
            if (pipeline == null)
            {
                pipeline = device.CreateGraphicsPipelineState(description);
                Created++;
                try
                {
                    using var blob = pipeline.CachedBlob;
                    byte[] bytes = new byte[checked((int)(ulong)blob.BufferSize)];
                    Marshal.Copy(blob.BufferPointer, bytes, 0, bytes.Length);
                    if (driver.Persistent) RenderCacheFile.Write(directory, key, bytes);
                }
                catch (SharpGenException caughtException3) { AppLog.Caught(caughtException3); } // Some drivers do not expose a serializable PSO.
            }
            Pipelines.Add(identity, pipeline.QueryInterface<ID3D12PipelineState>());
            return pipeline;
        }
    }

    internal static void ClearForRebuild()
    {
        lock (Gate)
        {
            ReleaseDeviceCache();
            _cacheGeneration++;
            RenderCacheFile.Clear(CacheDirectory);
        }
    }

    // A trace PSO can take seconds to compile. Its worker owns the returned COM reference
    // and must not serialize unrelated graphics/preview PSOs behind that driver call.
    internal static ID3D12PipelineState CreateBackgroundCompute(ID3D12Device device, ComputePipelineStateDescription description, string layout)
    {
        var driver = ReadDriverIdentity(device);
        long generation;
        lock (Gate) generation = _cacheGeneration;
        return BuildCompute(device, description, ComputeKey(driver.Key, layout, description), driver.Persistent, generation);
    }

    internal static ID3D12PipelineState Create(ID3D12Device device, ComputePipelineStateDescription description, string layout)
    {
        lock (Gate)
        {
            var driver = DriverIdentity(device);
            string key = ComputeKey(driver.Key, layout, description);
            var identity = (device.NativePointer, key);
            if (Pipelines.TryGetValue(identity, out var existing)) { MemoryHits++; return existing.QueryInterface<ID3D12PipelineState>(); }
            var pipeline = BuildCompute(device, description, key, driver.Persistent, _cacheGeneration);
            Pipelines.Add(identity, pipeline.QueryInterface<ID3D12PipelineState>());
            return pipeline;
        }
    }

    private static string ComputeKey(string driver, string layout, ComputePipelineStateDescription description)
    {
        string material = "compute-pso-v1\n" + driver + "\n" + layout + "\n"
            + Convert.ToHexString(SHA256.HashData(description.ComputeShader.Span));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }

    private static unsafe ID3D12PipelineState BuildCompute(ID3D12Device device, ComputePipelineStateDescription description,
        string key, bool persistent, long generation)
    {
        byte[]? cached = persistent ? RenderCacheFile.Read(CacheDirectory, key, 64 * 1024 * 1024) : null;
        if (cached != null)
            fixed (byte* pointer = cached)
            {
                description.CachedPSO = new CachedPipelineState { CachedBlob = (nint)pointer, CachedBlobSizeInBytes = (nuint)cached.Length };
                try
                {
                    var restored = device.CreateComputePipelineState(description);
                    lock (Gate) DiskHits++;
                    return restored;
                }
                catch (SharpGenException error) { AppLog.Caught(error); }
                finally { description.CachedPSO = default; }
            }
        var pipeline = device.CreateComputePipelineState(description);
        lock (Gate) Created++;
        if (persistent)
        {
            try
            {
                using var blob = pipeline.CachedBlob;
                byte[] bytes = new byte[checked((int)(ulong)blob.BufferSize)];
                Marshal.Copy(blob.BufferPointer, bytes, 0, bytes.Length);
                lock (Gate)
                    if (_cacheGeneration == generation) RenderCacheFile.Write(CacheDirectory, key, bytes);
            }
            catch (SharpGenException error) { AppLog.Caught(error); }
        }
        return pipeline;
    }

    /// <summary>Releases cache-owned references. Live effects retain separate COM references;
    /// the last device lease also calls this after every owning renderer has drained.</summary>
    internal static void ReleaseDeviceCache()
    {
        lock (Gate)
        {
            foreach (var pipeline in Pipelines.Values) pipeline.Dispose();
            Pipelines.Clear();
            Drivers.Clear();
        }
    }
}
