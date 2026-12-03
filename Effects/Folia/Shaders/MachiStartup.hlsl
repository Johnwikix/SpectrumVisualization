cbuffer PreviewFrame : register(b0)
{
    row_major float4x4 ViewProjection;
    float4 Sky, Ground, SunDirection, SunRadiance, HorizonHeadlights;
    float4 ClearSkyFar;
};

cbuffer PreviewActor : register(b1)
{
    row_major float4x4 World;
};

struct PreviewVertex
{
    float4 PositionMaterial : POSITION;
    float4 Color : COLOR;
    float4 NormalUv : NORMAL;
    float4 Uv : TEXCOORD;
};

struct PreviewPixel
{
    float4 Position : SV_Position;
    float3 Normal : NORMAL;
    float3 Color : COLOR;
    float3 Emission : TEXCOORD;
    nointerpolation uint Material : TEXCOORD1;
    nointerpolation uint Headlight : TEXCOORD2;
    float3 SeaPositionDepth : TEXCOORD3;
};

PreviewPixel PreviewVS(PreviewVertex vertex)
{
    PreviewPixel pixel;
    float4 worldPosition = mul(float4(vertex.PositionMaterial.xyz, 1.0), World);
    pixel.Position = mul(worldPosition, ViewProjection);
    pixel.Normal = mul(vertex.NormalUv.xyz, (float3x3)World);
    pixel.Color = vertex.Color.rgb;
    pixel.Emission = float3(vertex.NormalUv.w, vertex.Uv.xy);
    pixel.Material = (uint)vertex.PositionMaterial.w;
    pixel.Headlight = pixel.Material == 11 && vertex.Uv.z < -1.5 ? 1 : 0;
    pixel.SeaPositionDepth = float3(worldPosition.xz, pixel.Position.w);
    return pixel;
}

float4 PreviewPS(PreviewPixel pixel) : SV_Target
{
    float3 normal = normalize(pixel.Normal);
    float3 ambient = lerp(Ground.rgb, Sky.rgb, 0.5 + 0.5 * normal.y);
    float3 sun = SunRadiance.rgb * (0.31831 * saturate(dot(normal, SunDirection.xyz)));
    float3 color = pixel.Color * (ambient + sun);
    if (pixel.Material == 11 || pixel.Material == 19)
        color += pixel.Emission * (pixel.Headlight != 0 ? HorizonHeadlights.w : 1.0);
    if (pixel.Material == 17)
    {
        // Give the actual ocean mesh its blue sky reflection before ray tracing becomes available.
        color = float3(0.007, 0.035, 0.072) * (Sky.rgb + 0.16 * SunRadiance.rgb) + HorizonHeadlights.rgb * 0.055;
        color = lerp(color, ClearSkyFar.rgb, OceanHorizonBlend(pixel.SeaPositionDepth.xy,
            pixel.SeaPositionDepth.z / ClearSkyFar.w));
    }
    return float4(color, 1.0);
}
