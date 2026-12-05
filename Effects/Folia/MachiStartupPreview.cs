using System;
using System.Numerics;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;
using WinExSpectrumTest.Rendering;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Draws the requested scene geometry while the hardware ray tracing driver initializes.</summary>
internal sealed unsafe class MachiStartupPreview : IDisposable
{
    private readonly record struct Frame(Matrix4x4 ViewProjection, Matrix4x4 RayBasis, Vector4 Sky, Vector4 Ground,
        Vector4 SunDirection, Vector4 SunRadiance, Vector4 HorizonHeadlights, Vector4 SkyTopHaze, Vector4 Ocean,
        Vector4 MoonDirection, Vector4 MoonRadiance);

    private readonly ID3D12Device _device;
    private ID3D12RootSignature? _root;
    private ID3D12PipelineState? _pipeline, _horizonPipeline;
    private ID3D12Resource? _vertices, _indices, _constants, _depth;
    private ID3D12DescriptorHeap? _depthView;
    private Frame* _frame;
    private int _width, _height;

    internal FoliaMachi Scene { get; }

    internal MachiStartupPreview(ID3D12Device device, FoliaMachi scene)
    {
        _device = device;
        Scene = scene;
        try
        {
            _root = device.CreateRootSignature(new RootSignatureDescription1(RootSignatureFlags.AllowInputAssemblerInputLayout,
                [new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.All),
                 new RootParameter1(new RootConstants(1, 0, 16), ShaderVisibility.Vertex)]));
            string shader = FoliaShaderLibrary.Load("MachiStartup");
            _pipeline = GpuPipelineCache.Create(device, new GraphicsPipelineStateDescription
            {
                RootSignature = _root,
                VertexShader = ShaderCompiler.Compile(shader, "PreviewVS", "vs_5_0"),
                PixelShader = ShaderCompiler.Compile(shader, "PreviewPS", "ps_5_0"),
                InputLayout = new InputLayoutDescription([
                    new InputElementDescription("POSITION", 0, Format.R32G32B32A32_Float, 0, 0),
                    new InputElementDescription("COLOR", 0, Format.R32G32B32A32_Float, 16, 0),
                    new InputElementDescription("NORMAL", 0, Format.R32G32B32A32_Float, 32, 0),
                    new InputElementDescription("TEXCOORD", 0, Format.R32G32B32A32_Float, 48, 0)]),
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = [Format.R16G16B16A16_Float],
                DepthStencilFormat = Format.D32_Float,
                BlendState = BlendDescription.Opaque,
                SampleDescription = new(1, 0),
                SampleMask = uint.MaxValue,
                RasterizerState = new() { CullMode = CullMode.None, FillMode = FillMode.Solid, DepthClipEnable = true },
                DepthStencilState = new() { DepthEnable = true, DepthWriteMask = DepthWriteMask.All, DepthFunc = ComparisonFunction.Less }
            }, "Machi/Startup/root-v2/mesh64/v5");
            if (scene.SceneId == "cruise")
            {
                _horizonPipeline = GpuPipelineCache.Create(device, new GraphicsPipelineStateDescription
                {
                    RootSignature = _root,
                    VertexShader = ShaderCompiler.Compile(shader, "PreviewHorizonVS", "vs_5_0"),
                    PixelShader = ShaderCompiler.Compile(shader, "PreviewHorizonPS", "ps_5_0"),
                    PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                    RenderTargetFormats = [Format.R16G16B16A16_Float],
                    DepthStencilFormat = Format.D32_Float,
                    BlendState = BlendDescription.Opaque,
                    SampleDescription = new(1, 0),
                    SampleMask = uint.MaxValue,
                    RasterizerState = new() { CullMode = CullMode.None, FillMode = FillMode.Solid, DepthClipEnable = true },
                    DepthStencilState = new() { DepthEnable = true, DepthWriteMask = DepthWriteMask.Zero, DepthFunc = ComparisonFunction.Less }
                }, "Machi/Startup/root-v2/horizon/v4");
            }
            _vertices = Upload<FoliaMachi.Vertex>(scene.Mesh);
            _indices = Upload<uint>(scene.Indices);
            _constants = Buffer((uint)((sizeof(Frame) + 255) & ~255));
            _frame = _constants.Map<Frame>(0);
            _depthView = device.CreateDescriptorHeap(new(DescriptorHeapType.DepthStencilView, 1));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Resize(int width, int height)
    {
        if (_width == width && _height == height) return;
        var depth = _device.CreateCommittedResource(new HeapProperties(HeapType.Default), HeapFlags.None,
            ResourceDescription.Texture2D(Format.D32_Float, (uint)width, (uint)height, 1, 1, 1, 0, ResourceFlags.AllowDepthStencil),
            ResourceStates.DepthWrite, new ClearValue(Format.D32_Float, 1, 0));
        _device.CreateDepthStencilView(depth, null, _depthView!.GetCPUDescriptorHandleForHeapStart());
        GpuGraphics.DisposeResource(_depth);
        _depth = depth;
        _width = width;
        _height = height;
    }

    internal void Record(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target,
        in MachiCamera camera, in FoliaMachi.EnvironmentFrame environment, double ambientTime)
    {
        // 每帧只写已映射的常量，复用预览网格和深度缓冲。
        var sky = Vector3.Lerp(environment.SkyTop, environment.SkyBottom, .42f);
        var ocean = Vector4.Zero;
        if (_horizonPipeline != null)
        {
            float seaStrength = FoliaMachi.CruiseSea.At(ambientTime, environment.Haze, environment.Rain, environment.SnowCover).Strength;
            ocean = new(2 / (camera.Projection.M22 * _height), seaStrength, environment.Rain, environment.Daylight);
        }
        *_frame = new(camera.ViewProjection, camera.RayBasis, new(environment.HemiSky, 0), new(environment.HemiGround, 0),
            new(environment.SunDirection, (float)ambientTime), new(environment.SunRadiance, 0),
            new(environment.SkyBottom, environment.Artificial > 0 ? environment.Headlights : 0), new(environment.SkyTop, environment.Haze), ocean,
            new(environment.MoonDirection, 0), new(environment.MoonRadiance, 0));
        var depth = _depthView!.GetCPUDescriptorHandleForHeapStart();
        commands.ClearDepthStencilView(depth, ClearFlags.Depth, 1, 0, 0, null);
        commands.ClearRenderTargetView(target, new Color4(sky.X, sky.Y, sky.Z, 1));
        commands.RSSetViewport(0, 0, _width, _height, 0, 1);
        commands.RSSetScissorRect(_width, _height);
        commands.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        commands.OMSetRenderTargets(target, depth);
        commands.SetGraphicsRootSignature(_root!);
        commands.SetGraphicsRootConstantBufferView(0, _constants!.GPUVirtualAddress);
        if (_horizonPipeline != null)
        {
            commands.SetPipelineState(_horizonPipeline);
            commands.DrawInstanced(3, 1, 0, 0);
        }
        commands.SetPipelineState(_pipeline!);
        var vertices = new VertexBufferView(_vertices!.GPUVirtualAddress, (uint)(Scene.Mesh.Length * sizeof(FoliaMachi.Vertex)), (uint)sizeof(FoliaMachi.Vertex));
        var indices = new IndexBufferView(_indices!.GPUVirtualAddress, (uint)(Scene.Indices.Length * sizeof(uint)), Format.R32_UInt);
        commands.IASetVertexBuffers(0, 1, &vertices);
        commands.IASetIndexBuffer(&indices);
        var world = Matrix4x4.Identity;
        commands.SetGraphicsRoot32BitConstants(1, 16, &world, 0);
        commands.DrawIndexedInstanced((uint)Scene.StaticIndexCount, 1, 0, 0, 0);
        foreach (ref readonly var actor in Scene.Actors.AsSpan())
            if (actor.Kind != FoliaMachi.TrafficActorKind)
                commands.DrawIndexedInstanced(actor.IndexCount, 1, actor.FirstIndex, 0, 0);
        foreach (ref readonly var actor in Scene.Actors.AsSpan())
        {
            if (actor.Kind != FoliaMachi.TrafficActorKind) continue;
            world = Scene.TrafficPose(ambientTime);
            if (!FoliaMachi.IsActorVisible(actor.Kind, world)) continue;
            commands.SetGraphicsRoot32BitConstants(1, 16, &world, 0);
            commands.DrawIndexedInstanced(actor.IndexCount, 1, actor.FirstIndex, 0, 0);
        }
    }

    private ID3D12Resource Upload<T>(ReadOnlySpan<T> values) where T : unmanaged
    {
        var resource = Buffer((ulong)values.Length * (uint)sizeof(T));
        try
        {
            values.CopyTo(new Span<T>(resource.Map<T>(0), values.Length));
            resource.Unmap(0);
            return resource;
        }
        catch
        {
            resource.Dispose();
            throw;
        }
    }

    private ID3D12Resource Buffer(ulong size) => _device.CreateCommittedResource(new HeapProperties(HeapType.Upload),
        HeapFlags.None, ResourceDescription.Buffer(size), ResourceStates.GenericRead);

    public void Dispose()
    {
        if (_frame != null) _constants!.Unmap(0);
        _frame = null;
        GpuGraphics.DisposeResource(_depth);
        GpuGraphics.DisposeResource(_depthView);
        GpuGraphics.DisposeResource(_constants);
        GpuGraphics.DisposeResource(_indices);
        GpuGraphics.DisposeResource(_vertices);
        GpuGraphics.DisposeResource(_horizonPipeline);
        GpuGraphics.DisposeResource(_pipeline);
        GpuGraphics.DisposeResource(_root);
        _depth = _constants = _indices = _vertices = null;
        _depthView = null;
        _horizonPipeline = null;
        _pipeline = null;
        _root = null;
    }
}
