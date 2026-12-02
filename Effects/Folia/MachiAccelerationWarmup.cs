using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Vortice.Direct3D12;
using Vortice.DXGI;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Primes the device's acceleration-structure builder before the first Machi frame.</summary>
internal static unsafe class MachiAccelerationWarmup
{
    // The device owns this marker so address reuse after device recovery cannot skip warmup.
    private static readonly Guid WarmedDevice = new("6118f361-1206-4155-930d-a48d765c3a43");
    private static readonly object Gate = new();
    private static readonly Dictionary<nint, Task> Pending = new();

    internal static Task Begin(ID3D12Device device)
    {
        ID3D12Device5? reference = null;
        try
        {
            reference = device.QueryInterfaceOrNull<ID3D12Device5>();
            if (reference == null) return Task.CompletedTask;

            lock (Gate)
            {
                nint identity = reference.NativePointer;
                if (Pending.TryGetValue(identity, out Task? pending)) return pending;

                uint size = sizeof(byte);
                byte ready = 0;
                if (reference.GetPrivateData(WarmedDevice, ref size, &ready).Success && ready == 1)
                    return Task.CompletedTask;

                var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Pending.Add(identity, completion.Task);
                try
                {
                    var owned = reference;
                    // A cold driver can block inside command recording. Give it its own thread.
                    _ = Task.Factory.StartNew(() => Run(owned, identity, completion), CancellationToken.None,
                        TaskCreationOptions.LongRunning, TaskScheduler.Default);
                    reference = null;
                    return completion.Task;
                }
                catch
                {
                    Pending.Remove(identity);
                    throw;
                }
            }
        }
        catch (Exception error)
        {
            AppLog.Caught(error, "Machi acceleration structure warmup could not start.");
            return Task.CompletedTask;
        }
        finally { reference?.Dispose(); }
    }

    private static void Run(ID3D12Device5 device, nint identity, TaskCompletionSource completion)
    {
        try
        {
            Build(device);
            byte ready = 1;
            device.SetPrivateData(WarmedDevice, sizeof(byte), &ready).CheckError();
        }
        catch (Exception error) { AppLog.Caught(error, "Machi acceleration structure warmup failed."); }
        finally
        {
            // The device pointer cannot be reused while its pending entry is still visible.
            lock (Gate) Pending.Remove(identity);
            try { device.Dispose(); }
            finally { completion.TrySetResult(); }
        }
    }

    private static void Build(ID3D12Device5 device)
    {
        const int VertexStride = 64;
        using var queue = device.CreateCommandQueue(new CommandQueueDescription(CommandListType.Direct));
        using var allocator = device.CreateCommandAllocator(CommandListType.Direct);
        using var commands = device.CreateCommandList<ID3D12GraphicsCommandList4>(0, CommandListType.Direct, allocator);
        using var fence = device.CreateFence(0);
        using var complete = new AutoResetEvent(false);
        using var vertices = Buffer(device, 3 * VertexStride, HeapType.Upload, ResourceStates.GenericRead);
        using var indices = Buffer(device, 3 * sizeof(uint), HeapType.Upload, ResourceStates.GenericRead);

        byte* vertex = vertices.Map<byte>(0);
        new Span<byte>(vertex, 3 * VertexStride).Clear();
        *(Vector3*)vertex = new(-1, -1, 0);
        *(Vector3*)(vertex + VertexStride) = new(1, -1, 0);
        *(Vector3*)(vertex + 2 * VertexStride) = new(0, 1, 0);
        vertices.Unmap(0);
        uint* index = indices.Map<uint>(0);
        index[0] = 0;
        index[1] = 1;
        index[2] = 2;
        indices.Unmap(0);

        var bottom = new BuildRaytracingAccelerationStructureInputs
        {
            Type = RaytracingAccelerationStructureType.BottomLevel,
            Flags = RaytracingAccelerationStructureBuildFlags.PreferFastTrace,
            DescriptorsCount = 1,
            Layout = ElementsLayout.Array,
            GeometryDescriptions = [new RaytracingGeometryDescription(new RaytracingGeometryTrianglesDescription(
                new GpuVirtualAddressAndStride(vertices.GPUVirtualAddress, VertexStride), Format.R32G32B32_Float, 3,
                transform3x4: 0, indexBuffer: indices.GPUVirtualAddress, indexFormat: Format.R32_UInt, indexCount: 3),
                RaytracingGeometryFlags.Opaque)]
        };
        var bottomSizes = device.GetRaytracingAccelerationStructurePrebuildInfo(bottom);
        using var blas = Buffer(device, bottomSizes.ResultDataMaxSizeInBytes, HeapType.Default,
            ResourceStates.RaytracingAccelerationStructure, ResourceFlags.AllowUnorderedAccess);
        using var bottomScratch = Buffer(device, bottomSizes.ScratchDataSizeInBytes, HeapType.Default,
            ResourceStates.UnorderedAccess, ResourceFlags.AllowUnorderedAccess);

        // Prepare one identity TLAS instance using the same layout as Machi's scene geometry.
        using var instances = Buffer(device, 64, HeapType.Upload, ResourceStates.GenericRead);
        byte* instance = instances.Map<byte>(0);
        new Span<byte>(instance, 64).Clear();
        var transform = (float*)instance;
        transform[0] = transform[5] = transform[10] = 1;
        *(uint*)(instance + 48) = 0xff000000;
        *(ulong*)(instance + 56) = blas.GPUVirtualAddress;
        instances.Unmap(0);

        var top = new BuildRaytracingAccelerationStructureInputs
        {
            Type = RaytracingAccelerationStructureType.TopLevel,
            Flags = RaytracingAccelerationStructureBuildFlags.PreferFastTrace | RaytracingAccelerationStructureBuildFlags.AllowUpdate,
            DescriptorsCount = 1,
            Layout = ElementsLayout.Array,
            InstanceDescriptions = instances.GPUVirtualAddress
        };
        var topSizes = device.GetRaytracingAccelerationStructurePrebuildInfo(top);
        using var tlas = Buffer(device, topSizes.ResultDataMaxSizeInBytes, HeapType.Default,
            ResourceStates.RaytracingAccelerationStructure, ResourceFlags.AllowUnorderedAccess);
        using var topScratch = Buffer(device, topSizes.ScratchDataSizeInBytes, HeapType.Default,
            ResourceStates.UnorderedAccess, ResourceFlags.AllowUnorderedAccess);

        commands.BuildRaytracingAccelerationStructure(new(blas.GPUVirtualAddress, bottom, 0, bottomScratch.GPUVirtualAddress));
        commands.ResourceBarrierUnorderedAccessView(blas);
        commands.BuildRaytracingAccelerationStructure(new(tlas.GPUVirtualAddress, top, 0, topScratch.GPUVirtualAddress));
        commands.ResourceBarrierUnorderedAccessView(tlas);
        commands.Close();
        queue.ExecuteCommandList(commands);
        queue.Signal(fence, 1).CheckError();

        // Once submitted, this worker retains its temporary buffers until completion or device removal.
        bool usesEvent = fence.SetEventOnCompletion(1, complete.SafeWaitHandle.DangerousGetHandle()).Success;
        while (fence.CompletedValue < 1)
        {
            if (usesEvent) complete.WaitOne(100);
            else Thread.Sleep(1);
            device.DeviceRemovedReason.CheckError();
        }
        device.DeviceRemovedReason.CheckError();
    }

    private static ID3D12Resource Buffer(ID3D12Device device, ulong size, HeapType heap, ResourceStates state,
        ResourceFlags flags = ResourceFlags.None) => device.CreateCommittedResource(new HeapProperties(heap), HeapFlags.None,
        ResourceDescription.Buffer(size, flags), state);
}
