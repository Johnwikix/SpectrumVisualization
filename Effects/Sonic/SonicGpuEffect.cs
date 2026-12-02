using ComputeSharp;
using ComputeSharp.Interop;
using System;
using System.Threading.Tasks;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using WinExSpectrumTest.Rendering;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.Effects.Sonic;

/// <summary>Renders instanced terrain and projected particles into the host's linear scene.</summary>
internal sealed unsafe partial class SonicGpuEffect(AppSettings settings) : IGpuVisualizerEffect, ITemporalGpuEffect, IBufferedGpuEffect
{
    private const int ParticleCapacity = (40 * 2 + 200) * 6;
    // 29 float4 scene constants, rounded to the 256-byte CBV alignment.
    private const int ParticleOffset = 512;
    private const float NearPlane = .5f;
    private const float FarPlane = 1000;
    private ID3D12Device _device = null!;
    private SonicTopographyEffect _simulation = null!;
    private ID3D12RootSignature _root = null!;
    private ID3D12RootSignature _particleRoot = null!;
    private ID3D12PipelineState _terrain = null!;
    private ID3D12PipelineState _particles = null!;
    private ID3D12PipelineState? _temporalTerrain;
    private Task? _rasterPreparation;
    private readonly FrameResources[] _buffers = [new(), new()];
    private FrameResources _buffer = null!;
    private int _frameIndex;
    private int _frameCount = 1;
    private int _srvStride;
    private int _dsvStride;
    private float4* _constantData => (float4*)_buffer.Mapped;
    private readonly float4[] _previousData = new float4[13];
    private ID3D12Resource? _previousField;
    private ID3D12Resource? _motion { get => _buffer.Motion; set => _buffer.Motion = value; }
    private ID3D12Resource? _reactive { get => _buffer.Reactive; set => _buffer.Reactive = value; }
    private ID3D12DescriptorHeap _temporalRtv = null!;
    private int _rtvStride;
    private bool _temporal;
    private bool _depthReadable { get => _buffer.DepthReadable; set => _buffer.DepthReadable = value; }
    private bool _copyHistory;
    private TemporalFrame _frame;
    public TemporalCamera Camera => new(NearPlane, FarPlane, SonicTopographyEffect.FieldOfViewY * (MathF.PI / 180));
    public ID3D12Resource Depth => _depth!;
    public ID3D12Resource Motion => _motion!;
    public ID3D12Resource Reactive => _reactive!;
    private ID3D12DescriptorHeap _srv = null!;
    private ID3D12DescriptorHeap _dsv = null!;
    private ID3D12Resource? _depth { get => _buffer.Depth; set => _buffer.Depth = value; }
    private ID3D12Resource? _field => _buffer.Field;
    private ReadWriteTexture2D<float4>? _fieldOwner => _buffer.FieldOwner;
    private GpuRenderSize _size;
    private int _vertexCount;
    private bool _disposed;

    private sealed class FrameResources : IDisposable
    {
        internal ID3D12Resource? Upload;
        internal byte* Mapped;
        internal ID3D12Resource? Depth, Motion, Reactive, Field;
        internal ReadWriteTexture2D<float4>? FieldOwner;
        internal bool DepthReadable;

        internal void ReleaseUpload()
        {
            GpuGraphics.DisposeResource(Upload);
            Upload = null;
            Mapped = null;
        }

        public void Dispose()
        {
            ReleaseUpload();
            GpuGraphics.DisposeResource(Depth);
            GpuGraphics.DisposeResource(Motion);
            GpuGraphics.DisposeResource(Reactive);
            GpuGraphics.DisposeResource(Field);
        }
    }

    public void Initialize(in GpuEffectServices services)
    {
        _device = services.Device;
        // The fixed raster PSOs and ComputeSharp height field are independent.
        // Overlap their cold setup while the host prepares its presentation resources.
        bool prepareHeightField = services.InitialDetail > 0 && !SonicTopographyEffect.IsHeightFieldPipelineReady(services.Compute);
        if (prepareHeightField) _rasterPreparation = Task.Run(PrepareRasterPipelines);
        SelectFrame(0);
        _simulation = new SonicTopographyEffect(services.Compute, services.Analyzer, settings);
        if (prepareHeightField)
        {
            _simulation.ConfigureHeightFields(services.InitialDetail, 1);
            _simulation.PrepareHeightFieldPipeline(services.InitialDetail);
        }
        _srv = _device.CreateDescriptorHeap(new(DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 4, DescriptorHeapFlags.ShaderVisible));
        _dsv = _device.CreateDescriptorHeap(new(DescriptorHeapType.DepthStencilView, 2));
        _temporalRtv = _device.CreateDescriptorHeap(new(DescriptorHeapType.RenderTargetView, 4));
        _rtvStride = (int)_device.GetDescriptorHandleIncrementSize(DescriptorHeapType.RenderTargetView);
        _srvStride = (int)_device.GetDescriptorHandleIncrementSize(DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView);
        _dsvStride = (int)_device.GetDescriptorHandleIncrementSize(DescriptorHeapType.DepthStencilView);
        if (_rasterPreparation == null) PrepareRasterPipelines();
    }

    private void PrepareRasterPipelines()
    {
        _root = _device.CreateRootSignature(new RootSignatureDescription1(RootSignatureFlags.AllowInputAssemblerInputLayout,
            [new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.All),
             new RootParameter1(new RootDescriptorTable1([new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 2, 0, 0, 0, DescriptorRangeFlags.None)]), ShaderVisibility.Vertex)]));
        _terrain = CreatePipeline("TerrainVS", "TerrainPS", false);
        _particleRoot = _device.CreateRootSignature(new RootSignatureDescription1(RootSignatureFlags.AllowInputAssemblerInputLayout));
        _particles = CreatePipeline("ParticleVS", "ParticlePS", true);
    }

    private void FinishRasterPreparation()
    {
        var pending = _rasterPreparation;
        _rasterPreparation = null;
        pending?.GetAwaiter().GetResult();
    }

    public void Resize(in GpuRenderSize size)
    {
        FinishRasterPreparation();
        bool inputChanged = _size.Width != size.Width || _size.Height != size.Height;
        for (int i = 0; i < _buffers.Length; i++)
        {
            SelectFrame(i);
            if (i >= _frameCount)
            {
                GpuGraphics.DisposeResource(_depth);
                GpuGraphics.DisposeResource(_motion);
                GpuGraphics.DisposeResource(_reactive);
                _depth = null;
                _motion = null;
                _reactive = null;
                _depthReadable = false;
                continue;
            }
            if (_depth == null || inputChanged)
            {
                var replacement = _device.CreateCommittedResource(new HeapProperties(HeapType.Default), HeapFlags.None,
                    ResourceDescription.Texture2D(Format.D32_Float, (uint)size.Width, (uint)size.Height, 1, 1, 1, 0, ResourceFlags.AllowDepthStencil),
                    ResourceStates.DepthWrite, new ClearValue(Format.D32_Float, 1, 0));
                _device.CreateDepthStencilView(replacement, null, _dsv.GetCPUDescriptorHandleForHeapStart() + i * _dsvStride);
                GpuGraphics.DisposeResource(_depth);
                _depth = replacement;
                _depthReadable = false;
            }
            if (!inputChanged && (_motion != null) == _temporal) continue;
            GpuGraphics.DisposeResource(_motion);
            GpuGraphics.DisposeResource(_reactive);
            _motion = null;
            _reactive = null;
            if (_temporal)
            {
                _motion = CreateTemporalTexture(Format.R16G16_Float, size, i * 2);
                _reactive = CreateTemporalTexture(Format.R8_UNorm, size, i * 2 + 1);
            }
        }
        _size = size;
        SelectFrame(0);
    }

    public void ConfigureTemporal(bool enabled)
    {
        if (enabled && _temporalTerrain == null)
        {
            FinishRasterPreparation();
            _temporalTerrain = CreatePipeline("TerrainVS", "TerrainTemporalPS", false, true);
        }
        if (_temporal != enabled)
        {
            GpuGraphics.DisposeResource(_previousField);
            _previousField = null;
            _copyHistory = true;
        }
        _temporal = enabled;
    }

    public void SetTemporalFrame(in TemporalFrame frame) => _frame = frame;

    public void SelectFrame(int index)
    {
        _frameIndex = index;
        _buffer = _buffers[index];
    }

    public void ConfigureFrames(int count, int detail)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, _buffers.Length);
        _frameCount = count;
        _simulation.ConfigureHeightFields(detail, count);
        _simulation.PrepareHeightFieldPipeline(detail);
        int grid = _simulation.GetHeightField(0).Width;
        if (_temporal && (_previousField == null || _previousField.Description.Width != (ulong)grid))
        {
            GpuGraphics.DisposeResource(_previousField);
            _previousField = _device.CreateCommittedResource(new HeapProperties(HeapType.Default), HeapFlags.None,
                ResourceDescription.Texture2D(Format.R32G32B32A32_Float, (uint)grid, (uint)grid, 1, 1), ResourceStates.NonPixelShaderResource);
            _copyHistory = true;
        }
        for (int i = 0; i < _buffers.Length; i++)
        {
            var buffer = _buffers[i];
            if (i >= count)
            {
                GpuGraphics.DisposeResource(buffer.Field);
                buffer.Field = null;
                buffer.FieldOwner = null;
                buffer.ReleaseUpload();
                continue;
            }
            if (buffer.Upload == null)
            {
                buffer.Upload = _device.CreateCommittedResource(new HeapProperties(HeapType.Upload), HeapFlags.None,
                    ResourceDescription.Buffer((ulong)(ParticleOffset + ParticleCapacity * sizeof(ParticleVertex))), ResourceStates.GenericRead);
                try { buffer.Mapped = buffer.Upload.Map<byte>(0); }
                catch { buffer.ReleaseUpload(); throw; }
            }
            var descriptor = _srv.GetCPUDescriptorHandleForHeapStart() + i * 2 * _srvStride;
            var field = _simulation.GetHeightField(i);
            if (!ReferenceEquals(buffer.FieldOwner, field))
            {
                Guid iid = new("696442BE-A72E-4059-BC79-5B5C98040FAD");
                void* native = null;
                InteropServices.GetID3D12Resource(field, &iid, &native);
                GpuGraphics.DisposeResource(buffer.Field);
                buffer.Field = new ID3D12Resource((nint)native);
                buffer.FieldOwner = field;
                _device.CreateShaderResourceView(buffer.Field, null, descriptor);
            }
            _device.CreateShaderResourceView(_temporal ? _previousField! : buffer.Field, null, descriptor + _srvStride);
        }
        SelectFrame(0);
    }

    private ID3D12Resource CreateTemporalTexture(Format format, in GpuRenderSize size, int slot)
    {
        var texture = _device.CreateCommittedResource(new HeapProperties(HeapType.Default), HeapFlags.None,
            ResourceDescription.Texture2D(format, (uint)size.Width, (uint)size.Height, 1, 1, 1, 0, ResourceFlags.AllowRenderTarget), ResourceStates.NonPixelShaderResource);
        _device.CreateRenderTargetView(texture, null, _temporalRtv.GetCPUDescriptorHandleForHeapStart() + slot * _rtvStride);
        return texture;
    }

    public void PrepareFrame(double elapsedSeconds, int detail)
    {
        _simulation.Update(elapsedSeconds);
        _simulation.PrepareHeightField(detail, _frameIndex);
        // .NET 10: persistently mapped storage and stack constants avoid per-frame managed buffers.
        _vertexCount = _simulation.WriteParticles(new Span<ParticleVertex>(_buffer.Mapped + ParticleOffset, ParticleCapacity),
            _temporal ? _size.OutputWidth : _size.Width, _temporal ? _size.OutputHeight : _size.Height);
        // CPU reads from write-combined upload memory can stall even for a few constants.
        Span<float4> current = stackalloc float4[13];
        _simulation.WriteSceneData(current, (float)_size.OutputWidth / _size.OutputHeight);
        current.CopyTo(new Span<float4>(_constantData, 13));
        if (_frame.Reset || _copyHistory) current.CopyTo(_previousData);
        _previousData.CopyTo(new Span<float4>(_constantData + 13, 13));
        float reactive = 0;
        for (int i = 4; i < 13; i++)
        {
            float4 delta = current[i] - _previousData[i];
            reactive = Math.Max(reactive, Math.Max(Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)), Math.Max(Math.Abs(delta.Z), Math.Abs(delta.W))));
        }
        _constantData[26] = new float4(_frame.JitterX, _frame.JitterY, 0, 0);
        _constantData[27] = new float4(_size.Width, _size.Height, Math.Min(1, reactive * 2), _temporal ? 1 : 0);
        _constantData[28] = new float4(NearPlane, FarPlane, 0, 0);
        current.CopyTo(_previousData);
    }

    public void RecordScene(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target)
    {
        // Height history is shared safely: every scene list executes in order on the scene queue.
        // SR only consumes the selected slot's depth/motion/reactive textures, never this history.
        if (_temporal && (_copyHistory || _frame.Reset)) CopyHistory(commands, ResourceStates.UnorderedAccess);
        commands.ResourceBarrierTransition(_field!, ResourceStates.UnorderedAccess, ResourceStates.NonPixelShaderResource);
        if (_depthReadable) commands.ResourceBarrierTransition(_depth!, ResourceStates.NonPixelShaderResource, ResourceStates.DepthWrite);
        var depth = _dsv.GetCPUDescriptorHandleForHeapStart() + _frameIndex * _dsvStride;
        var background = _simulation.BackgroundColor;
        commands.ClearRenderTargetView(target, new Vortice.Mathematics.Color4(background.X, background.Y, background.Z, 1));
        commands.ClearDepthStencilView(depth, ClearFlags.Depth, 1, 0);
        commands.OMSetRenderTargets(target, depth);
        if (_temporal)
        {
            var motion = _temporalRtv.GetCPUDescriptorHandleForHeapStart() + _frameIndex * 2 * _rtvStride;
            var reactive = motion + _rtvStride;
            commands.ResourceBarrierTransition(_motion!, ResourceStates.NonPixelShaderResource, ResourceStates.RenderTarget);
            commands.ResourceBarrierTransition(_reactive!, ResourceStates.NonPixelShaderResource, ResourceStates.RenderTarget);
            commands.ClearRenderTargetView(motion, default);
            commands.ClearRenderTargetView(reactive, default);
            ReadOnlySpan<CpuDescriptorHandle> targets = stackalloc CpuDescriptorHandle[3] { target, motion, reactive };
            commands.OMSetRenderTargets(3, targets, false, depth);
        }
        commands.RSSetViewport(0, 0, _size.Width, _size.Height, 0, 1);
        commands.RSSetScissorRect(_size.Width, _size.Height);
        commands.SetDescriptorHeaps(_srv);
        commands.SetGraphicsRootSignature(_root);
        commands.SetGraphicsRootConstantBufferView(0, _buffer.Upload!.GPUVirtualAddress);
        commands.SetGraphicsRootDescriptorTable(1, _srv.GetGPUDescriptorHandleForHeapStart() + _frameIndex * 2 * _srvStride);
        commands.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        commands.SetPipelineState(_temporal ? _temporalTerrain! : _terrain);
        uint grid = (uint)_fieldOwner!.Width;
        commands.DrawInstanced(30, grid * grid, 0, 0);
        if (!_temporal) RecordOverlay(commands, target);
        else
        {
            commands.ResourceBarrierTransition(_depth!, ResourceStates.DepthWrite, ResourceStates.NonPixelShaderResource);
            commands.ResourceBarrierTransition(_motion!, ResourceStates.RenderTarget, ResourceStates.NonPixelShaderResource);
            commands.ResourceBarrierTransition(_reactive!, ResourceStates.RenderTarget, ResourceStates.NonPixelShaderResource);
            CopyHistory(commands, ResourceStates.NonPixelShaderResource);
        }
        _depthReadable = _temporal;
        commands.ResourceBarrierTransition(_field!, ResourceStates.NonPixelShaderResource, ResourceStates.UnorderedAccess);
    }

    private void CopyHistory(ID3D12GraphicsCommandList commands, ResourceStates fieldState)
    {
        commands.ResourceBarrierTransition(_field!, fieldState, ResourceStates.CopySource);
        commands.ResourceBarrierTransition(_previousField!, ResourceStates.NonPixelShaderResource, ResourceStates.CopyDest);
        commands.CopyResource(_previousField!, _field!);
        commands.ResourceBarrierTransition(_previousField!, ResourceStates.CopyDest, ResourceStates.NonPixelShaderResource);
        commands.ResourceBarrierTransition(_field!, ResourceStates.CopySource, fieldState);
        _copyHistory = false;
    }

    public void RecordOverlay(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target)
    {
        if (_vertexCount == 0) return;
        commands.SetGraphicsRootSignature(_particleRoot);
        commands.RSSetViewport(0, 0, _temporal ? _size.OutputWidth : _size.Width, _temporal ? _size.OutputHeight : _size.Height, 0, 1);
        commands.RSSetScissorRect(_temporal ? _size.OutputWidth : _size.Width, _temporal ? _size.OutputHeight : _size.Height);
        commands.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        commands.OMSetRenderTargets(target, null);
        commands.SetPipelineState(_particles);
        var view = new VertexBufferView(_buffer.Upload!.GPUVirtualAddress + ParticleOffset, (uint)(ParticleCapacity * sizeof(ParticleVertex)), (uint)sizeof(ParticleVertex));
        commands.IASetVertexBuffers(0, 1, &view);
        commands.DrawInstanced((uint)_vertexCount, 1, 0, 0);
    }

    private ID3D12PipelineState CreatePipeline(string vs, string ps, bool particles, bool temporal = false) => GpuPipelineCache.Create(_device, new GraphicsPipelineStateDescription
    {
        RootSignature = particles ? _particleRoot : _root,
        VertexShader = ShaderCompiler.Compile(SonicTerrainSource.Code, vs, "vs_5_0"),
        PixelShader = ShaderCompiler.Compile(SonicTerrainSource.Code, ps, "ps_5_0"),
        InputLayout = particles ? new InputLayoutDescription([
            new InputElementDescription("POSITION", 0, Format.R32G32_Float, 0, 0),
            new InputElementDescription("COLOR", 0, Format.R32G32B32A32_Float, 8, 0)]) : default,
        PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
        RenderTargetFormats = temporal ? [Format.R16G16B16A16_Float, Format.R16G16_Float, Format.R8_UNorm] : [Format.R16G16B16A16_Float],
        DepthStencilFormat = particles ? Format.Unknown : Format.D32_Float,
        SampleDescription = new SampleDescription(1, 0),
        SampleMask = uint.MaxValue,
        BlendState = particles ? BlendDescription.AlphaBlend : BlendDescription.Opaque,
        RasterizerState = new RasterizerDescription { CullMode = particles ? CullMode.None : CullMode.Back, FrontCounterClockwise = true, FillMode = FillMode.Solid, DepthClipEnable = true },
        DepthStencilState = new DepthStencilDescription { DepthEnable = !particles, DepthWriteMask = DepthWriteMask.All, DepthFunc = ComparisonFunction.Less, StencilEnable = false }
    }, $"Sonic/root-v1/{vs}/{ps}/{particles}/{temporal}");

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // A constructor failure can reach here before Resize acquires the pipelines.
        // Keep the borrowed D3D12 device and every completed PSO alive until the task exits.
        try { FinishRasterPreparation(); }
        catch (Exception error) { App.WriteCrashLog("Sonic raster pipeline preparation", error.Message, error); }
        foreach (var buffer in _buffers) GpuGraphics.DisposeResource(buffer);
        GpuGraphics.DisposeResource(_previousField);
        GpuGraphics.DisposeResource(_temporalTerrain);
        GpuGraphics.DisposeResource(_temporalRtv);
        GpuGraphics.DisposeResource(_terrain);
        GpuGraphics.DisposeResource(_particles);
        GpuGraphics.DisposeResource(_root);
        GpuGraphics.DisposeResource(_particleRoot);
        GpuGraphics.DisposeResource(_srv);
        GpuGraphics.DisposeResource(_dsv);
        GpuGraphics.DisposeResource(_simulation);
    }
}
