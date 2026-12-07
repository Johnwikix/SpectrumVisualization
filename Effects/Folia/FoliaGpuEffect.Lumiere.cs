using System.Threading;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed unsafe partial class FoliaGpuEffect
{
    private ID3D12PipelineState? _lightFieldWithCoverage, _lumiereSpriteCoverage;

    private void PrepareLumiereLightPipelines(CancellationToken token)
    {
        _lightField ??= Pipeline("Lumiere", "Fullscreen", "PS", preparation: token);
        var maximum = new BlendDescription(Blend.One, Blend.One, Blend.One, Blend.One);
        maximum.RenderTarget[0].BlendOperation = BlendOperation.Max;
        maximum.RenderTarget[0].BlendOperationAlpha = BlendOperation.Max;
        _lumiereSpriteCoverage ??= StagePipeline("Stage", "LumiereSpriteCoverageVS", "LumiereSpriteCoveragePS", token,
            maximum, Format.R8_UNorm);

        // Preserve the opaque field color while merging its light coverage with the glyphs and sprites.
        var field = BlendDescription.Opaque;
        field.IndependentBlendEnable = true;
        field.RenderTarget[1] = maximum.RenderTarget[0];
        _lightFieldWithCoverage ??= StagePipeline("Lumiere", "Fullscreen", "LumiereFieldCoveragePS", token,
            field, Format.R16G16B16A16_Float, Format.R8_UNorm, depth: false);
    }

    private void RenderLumiere(ID3D12GraphicsCommandList commands)
    {
        if (!_lumiere.HasScene)
        {
            DrawLumiereForeground(commands, _backgroundCount, _count);
            return;
        }
        // Graphics and text have independent bloom. The shared background is composed afterwards.
        if (_lumiere.DarkCount > 0)
        {
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            DrawRange(commands, Rtv(0), _backgroundCount, _lumiere.DarkCount);
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        }
        CopyScratch(commands, 3, 4, ResourceStates.PixelShaderResource);
        var graphics = _bloom!.Begin(commands);
        SetFoliaState(commands);
        if (!_settings.FoliaLumiereTextOnly)
            RecordLumiereLightField(commands, graphics);
        DrawRange(commands, graphics, _backgroundCount + _lumiere.DarkCount, _lumiere.GraphicsCount - _lumiere.DarkCount);
        _bloom.Apply(commands, _textures[3]!, Rtv(0), false, _settings.FoliaLumiereBloom, preserveHighlights: _hdrOutput);

        CopyScratch(commands, 3, 4, ResourceStates.PixelShaderResource);
        var text = _bloom.Begin(commands);
        DrawRange(commands, text, _backgroundCount + _lumiere.GraphicsCount, _lumiere.TextCount);
        _bloom.Apply(commands, _textures[3]!, Rtv(0), true, _settings.FoliaLumiereTextBloom, preserveHighlights: _hdrOutput);

        // Front bokeh and the optical frame sit outside both filters in the original.
        int filtered = _lumiere.GraphicsCount + _lumiere.TextCount;
        DrawLumiereForeground(commands, _backgroundCount + filtered, _count - filtered);
    }

    private void RecordLumiereLightField(ID3D12GraphicsCommandList commands, CpuDescriptorHandle graphics)
    {
        Bind(commands, 1);
        if (_data[40].W != 4)
        {
            commands.OMSetRenderTargets(graphics);
            commands.SetPipelineState(_lightField!);
            commands.DrawInstanced(3, 1, 0, 0);
            return;
        }

        var mask = _lyricPaperMask!;
        commands.ResourceBarrierTransition(mask, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
        CpuDescriptorHandle* targets = stackalloc CpuDescriptorHandle[2] { graphics, Rtv(6) };
        commands.OMSetRenderTargets(2, targets, false, null);
        commands.SetPipelineState(_lightFieldWithCoverage!);
        commands.DrawInstanced(3, 1, 0, 0);
        commands.ResourceBarrierTransition(mask, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
    }
    private void DrawLumiereForeground(ID3D12GraphicsCommandList commands, int first, int count)
    {
        // The output copy needs the stage root signature even when the foreground is empty.
        SetFoliaState(commands);
        if (count <= 0) return;
        commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
        Bind(commands, 0);
        commands.OMSetRenderTargets(Rtv(0));
        DrawSprites(commands, first, count);
        commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
    }
    private void SetFoliaState(ID3D12GraphicsCommandList commands)
    {
        commands.SetDescriptorHeaps(_srv);
        commands.SetGraphicsRootSignature(_root);
        commands.SetGraphicsRootConstantBufferView(0, _constants.GPUVirtualAddress);
        commands.SetGraphicsRootConstantBufferView(2, _constants.GPUVirtualAddress + LightConstantsOffset);
        commands.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        commands.RSSetViewport(0, 0, _size.Width, _size.Height, 0, 1);
        commands.RSSetScissorRect(_size.Width, _size.Height);
    }
    private void DrawRange(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target, int first, int count)
    {
        SetFoliaState(commands);
        Bind(commands, 0);
        commands.OMSetRenderTargets(target);
        DrawSprites(commands, first, count);
    }
}
