using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SharpGen.Runtime;
using Vortice.Direct3D12;
using WinExSpectrumTest.Rendering;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed unsafe partial class MachiDxrBackend
{
    // Immutable for a D3D12 device. Scene geometry, attachments and vendor contexts stay in the backend.
    internal sealed class TracePipeline : IDisposable
    {
        private readonly List<IDisposable> _owned = [];
        internal readonly ID3D12RootSignature TraceRoot;
        internal readonly ID3D12StateObject? Trace;
        private readonly ID3D12PipelineState[]? _inlineTrace, _opaqueInlineTrace;
        internal readonly DispatchRaysDescription Dispatch;
        internal bool UsesInlineTraversal => _inlineTrace != null;

        internal ID3D12PipelineState[]? GetInlinePasses(bool hasNonOpaqueGeometry) =>
            hasNonOpaqueGeometry ? _inlineTrace : _opaqueInlineTrace ?? _inlineTrace;

        internal TracePipeline(ID3D12Device5 device, long? cacheGeneration = null)
        {
            try
            {
                TraceRoot = Keep(device.CreateRootSignature(new RootSignatureDescription1(RootSignatureFlags.None,
                    [
                        Root(RootParameterType.ConstantBufferView, 0),
                        Root(RootParameterType.ShaderResourceView, 0),
                        Root(RootParameterType.ShaderResourceView, 1),
                        Root(RootParameterType.ShaderResourceView, 2),
                        Table(DescriptorRangeType.UnorderedAccessView, TraceOutputs, 0),
                        Table(DescriptorRangeType.ShaderResourceView, 2, 3),
                        Root(RootParameterType.ShaderResourceView, 5),
                        Root(RootParameterType.ShaderResourceView, 6),
                        Root(RootParameterType.ShaderResourceView, 7),
                        Root(RootParameterType.ShaderResourceView, 8),
                        Root(RootParameterType.UnorderedAccessView, TraceOutputs)
                    ],
                    [new StaticSamplerDescription(0, Filter.MinMagMipLinear, TextureAddressMode.Clamp, TextureAddressMode.Clamp,
                        TextureAddressMode.Clamp, 0, 1, ComparisonFunction.Never, StaticBorderColor.TransparentBlack,
                        0, float.MaxValue, ShaderVisibility.All, 0)])));
                var options = device.CheckFeatureSupport<FeatureDataD3D12Options5>(Feature.Options5);
                if (options.RaytracingTier >= RaytracingTier.Tier1_1 &&
                    device.CheckHighestShaderModel(ShaderModel.Model6_5) >= ShaderModel.Model6_5)
                {
                    (_inlineTrace, _opaqueInlineTrace) = TryCreateInlinePasses(device, cacheGeneration ?? GpuPipelineCache.Generation);
                    if (_inlineTrace != null) return;
                }
                Trace = Keep(CreateStateObject(device, ShaderCompiler.Compile(MachiDxrShaders.Trace, "", "lib_6_3")));
                var shaderTable = Keep(device.CreateCommittedResource(new HeapProperties(HeapType.Upload), HeapFlags.None,
                        ResourceDescription.Buffer(192), ResourceStates.GenericRead));
                using (var properties = Trace.QueryInterface<ID3D12StateObjectProperties>())
                {
                    byte* table = shaderTable.Map<byte>(0);
                    try
                    {
                        new Span<byte>(table, 192).Clear();
                        CopyIdentifier(properties, "RayGen", table);
                        CopyIdentifier(properties, "Miss", table + 64);
                        CopyIdentifier(properties, "MachiTriangles", table + 128);
                    }
                    finally { shaderTable.Unmap(0); }
                }
                ulong address = shaderTable.GPUVirtualAddress;
                Dispatch = new DispatchRaysDescription
                {
                    RayGenerationShaderRecord = new(address, 32),
                    MissShaderTable = new(address + 64, 32, 32),
                    HitGroupTable = new(address + 128, 32, 32),
                    Depth = 1
                };
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private (ID3D12PipelineState[]? General, ID3D12PipelineState[]? Opaque) TryCreateInlinePasses(
            ID3D12Device5 device, long cacheGeneration)
        {
            int count = MachiDxrShaders.InlinePasses.Length;
            var general = new ID3D12PipelineState[count];
            var opaque = new ID3D12PipelineState[count];
            bool keepGeneral = false, keepOpaque = false;
            try
            {
                Parallel.For(0, count * 2, i =>
                {
                    bool opaqueVariant = i >= count;
                    int passIndex = opaqueVariant ? i - count : i;
                    string pass = MachiDxrShaders.InlinePasses[passIndex];
                    string source = opaqueVariant ? MachiDxrShaders.OpaqueInlineTrace : MachiDxrShaders.InlineTrace;
                    string cacheKey = "Machi/Trace/root-v6/" + (opaqueVariant ? "opaque/" : "") + pass;
                    try
                    {
                        var description = new ComputePipelineStateDescription
                        {
                            RootSignature = TraceRoot,
                            ComputeShader = ShaderCompiler.Compile(source, pass, "cs_6_5")
                        };
                        (opaqueVariant ? opaque : general)[passIndex] =
                            GpuPipelineCache.CreateBackgroundCompute(device, description, cacheKey, cacheGeneration);
                    }
                    catch (SharpGenException error) when (error.HResult is unchecked((int)0x80070057) or unchecked((int)0x80004001) or unchecked((int)0x887A0004))
                    {
                        AppLog.Caught(error);
                    }
                });
                if (general.Any(static pass => pass == null)) return (null, null);
                _owned.AddRange(general);
                keepGeneral = true;
                if (opaque.Any(static pass => pass == null)) return (general, null);
                _owned.AddRange(opaque);
                keepOpaque = true;
                return (general, opaque);
            }
            finally
            {
                // Parallel.For joins every worker even when only some PSOs succeeded.
                if (!keepGeneral)
                    foreach (var pass in general) pass?.Dispose();
                if (!keepOpaque)
                    foreach (var pass in opaque) pass?.Dispose();
            }
        }

        private ID3D12StateObject CreateStateObject(ID3D12Device5 device, byte[] library) =>
            device.CreateStateObject<ID3D12StateObject>(new StateObjectDescription(StateObjectType.RaytracingPipeline,
            [
                new(new DxilLibraryDescription(library, [new("RayGen"), new("Miss"), new("ClosestHit"), new("AnyHit")])),
                new(new HitGroupDescription("MachiTriangles", HitGroupType.Triangles,
                    anyHitShaderImport: "AnyHit", closestHitShaderImport: "ClosestHit")),
                new(new GlobalRootSignature(TraceRoot)),
                new(new RaytracingPipelineConfig(1)),
                new(new RaytracingShaderConfig(20, 8))
            ]));

        private T Keep<T>(T item) where T : IDisposable
        {
            _owned.Add(item);
            return item;
        }

        public void Dispose()
        {
            for (int i = _owned.Count - 1; i >= 0; i--)
                GpuGraphics.DisposeResource(_owned[i]);
            _owned.Clear();
        }
        private static RootParameter1 Root(RootParameterType type, uint register) =>
            new(type, new RootDescriptor1(register, 0), ShaderVisibility.All);

        private static void CopyIdentifier(ID3D12StateObjectProperties properties, string name, byte* target)
        {
            nint identifier = properties.GetShaderIdentifier(name);
            if (identifier == 0) throw new InvalidOperationException("Machi ray tracing shader export is missing.");
            NativeMemory.Copy((void*)identifier, target, 32);
        }
    }

    private static RootParameter1 Table(DescriptorRangeType type, uint count, uint register) =>
        new(new RootDescriptorTable1(new DescriptorRange1(type, count, register)), ShaderVisibility.All);
}
