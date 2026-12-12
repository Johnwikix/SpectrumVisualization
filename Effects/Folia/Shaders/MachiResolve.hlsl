#include "NRD.hlsli"
#include "MachiDxrCamera.hlsl"

Texture2D<float4> Diffuse : register(t0);
Texture2D<float4> DiffuseSh : register(t1);
Texture2D<float4> Specular : register(t2);
Texture2D<float4> SpecularSh : register(t3);
Texture2D<float4> DiffuseFactor : register(t4);
Texture2D<float4> SpecularFactor : register(t5);
Texture2D<float4> Deterministic : register(t6);
Texture2D<float4> Reflection : register(t7);
Texture2D<float4> Transmission : register(t8);
Texture2D<float> ViewZ : register(t9);
Texture2D<float> ReflectionZ : register(t10);
Texture2D<float> TransmissionZ : register(t11);
Texture2D<float4> NormalRoughness : register(t12);
Texture2D<float4> Unshadowed : register(t13);
Texture2D<float4> ShadowMask : register(t14);
RWTexture2D<float4> Output : register(u0);

[numthreads(8, 8, 1)]
void Resolve(uint3 id : SV_DispatchThreadID)
{
    uint width, height;
    Output.GetDimensions(width, height);
    uint2 p = id.xy;
    if (any(p >= uint2(width, height))) return;
    float4 direct = Deterministic[p];
    float3 color = direct.rgb;
    float z = ViewZ[p];
    if (abs(z) < SunRadianceFar.w)
    {
        float3 diffuseColor, specularColor;
        [branch] if (DirectionalNrd == 0)
        {
            diffuseColor = RELAX_BackEnd_UnpackRadiance(Diffuse[p]).rgb;
            specularColor = RELAX_BackEnd_UnpackRadiance(Specular[p]).rgb;
        }
        else
        {
            NRD_SG diffuse = RELAX_BackEnd_UnpackSh(Diffuse[p], DiffuseSh[p].xyz);
            NRD_SG specular = RELAX_BackEnd_UnpackSh(Specular[p], SpecularSh[p].xyz);
            diffuseColor = NRD_SG_ExtractColor(diffuse);
            specularColor = NRD_SG_ExtractColor(specular);
            if (TraceGuideMode == NrdSuperResolutionGuides)
            {
                float4 guide = NRD_FrontEnd_UnpackNormalAndRoughness(NormalRoughness[p]);
                int2 pos = int2(p), edge = int2(width, height) - 1;
                int2 east = min(pos + int2(1, 0), edge), west = max(pos - int2(1, 0), 0);
                int2 north = min(pos + int2(0, 1), edge), south = max(pos - int2(0, 1), 0);
                float2 scale = NRD_SG_ReJitter(diffuse, specular, -normalize(WorldEyeRay(p)), guide.w,
                    z, ViewZ[east], ViewZ[west], ViewZ[north], ViewZ[south], guide.xyz,
                    NRD_FrontEnd_UnpackNormalAndRoughness(NormalRoughness[east]).xyz,
                    NRD_FrontEnd_UnpackNormalAndRoughness(NormalRoughness[west]).xyz,
                    NRD_FrontEnd_UnpackNormalAndRoughness(NormalRoughness[north]).xyz,
                    NRD_FrontEnd_UnpackNormalAndRoughness(NormalRoughness[south]).xyz);
                diffuseColor *= isfinite(scale.x) && any(diffuse.c1) ? scale.x : 1;
                specularColor *= isfinite(scale.y) && any(specular.c1) ? scale.y : 1;
            }
        }
        color += diffuseColor * DiffuseFactor[p].rgb + specularColor * SpecularFactor[p].rgb;
        if (ShadowLight != 0)
        {
            float4 mask = ShadowMask[p];
            color += Unshadowed[p].rgb * SIGMA_BackEnd_UnpackShadow(mask).yzw;
        }
    }
    bool hasReflection = abs(ReflectionZ[p]) < SunRadianceFar.w;
    bool hasTransmission = abs(TransmissionZ[p]) < SunRadianceFar.w;
    if (hasReflection || hasTransmission)
    {
        float3 optical = 0;
        if (hasReflection) optical += RELAX_BackEnd_UnpackRadiance(Reflection[p]).rgb * DiffuseFactor[p].rgb;
        if (hasTransmission) optical += RELAX_BackEnd_UnpackRadiance(Transmission[p]).rgb * SpecularFactor[p].rgb;
        if (TraceGuideMode == NrdSuperResolutionGuides)
        {
            // Restore bounded subpixel contrast for cabin details before temporal upscaling.
            // Keep the denoised chroma and exclude deterministic emission and sky from the correction.
            float luma = _NRD_Luminance(optical);
            float residual = clamp((direct.a - luma) / max(luma, 1e-4), -1, 1);
            optical *= 1 + .35 * residual;
        }
        color += optical;
    }
    Output[p] = float4(clamp(color, 0, NRD_FP16_MAX), 1);
}

Texture2D<float4> ResolvedInput : register(t15);
Texture2D<float4> Raw : register(t16);

[numthreads(8, 8, 1)]
void ResolveScale(uint3 id : SV_DispatchThreadID)
{
    uint width, height;
    Output.GetDimensions(width, height);
    if (any(id.xy >= uint2(width, height))) return;
    uint inputWidth, inputHeight;
    ResolvedInput.GetDimensions(inputWidth, inputHeight);
    float2 source = (float2(id.xy) + .5) / float2(width, height) * float2(inputWidth, inputHeight) - .5;
    int2 p = int2(floor(source));
    int2 edge = int2(inputWidth, inputHeight) - 1;
    float2 fraction = frac(source);
    float3 a = ResolvedInput.Load(int3(clamp(p, 0, edge), 0)).rgb;
    float3 b = ResolvedInput.Load(int3(clamp(p + int2(1, 0), 0, edge), 0)).rgb;
    float3 c = ResolvedInput.Load(int3(clamp(p + int2(0, 1), 0, edge), 0)).rgb;
    float3 d = ResolvedInput.Load(int3(clamp(p + 1, 0, edge), 0)).rgb;
    Output[id.xy] = float4(lerp(lerp(a, b, fraction.x), lerp(c, d, fraction.x), fraction.y), 1);
}

[numthreads(8, 8, 1)]
void ResolveRaw(uint3 id : SV_DispatchThreadID)
{
    uint width, height;
    Output.GetDimensions(width, height);
    if (any(id.xy >= uint2(width, height))) return;
    Output[id.xy] = float4(max(0, Raw[id.xy].rgb), 1);
}
