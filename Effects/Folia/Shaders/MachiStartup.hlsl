cbuffer PreviewFrame : register(b0)
{
    row_major float4x4 ViewProjection;
    float4 Sky, Ground, SunDirection, SunRadiance, Horizon;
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
};

PreviewPixel PreviewVS(PreviewVertex vertex)
{
    PreviewPixel pixel;
    pixel.Position = mul(float4(vertex.PositionMaterial.xyz, 1.0), ViewProjection);
    pixel.Normal = vertex.NormalUv.xyz;
    pixel.Color = vertex.Color.rgb;
    pixel.Emission = float3(vertex.NormalUv.w, vertex.Uv.xy);
    pixel.Material = (uint)vertex.PositionMaterial.w;
    return pixel;
}

float4 PreviewPS(PreviewPixel pixel) : SV_Target
{
    float3 normal = normalize(pixel.Normal);
    float3 ambient = lerp(Ground.rgb, Sky.rgb, 0.5 + 0.5 * normal.y);
    float3 sun = SunRadiance.rgb * (0.31831 * saturate(dot(normal, SunDirection.xyz)));
    float3 color = pixel.Color * (ambient + sun);
    if (pixel.Material == 11 || pixel.Material == 19)
        color += pixel.Emission;
    if (pixel.Material == 17)
    {
        // Give the actual ocean mesh its blue sky reflection before ray tracing becomes available.
        color = float3(0.007, 0.035, 0.072) * (Sky.rgb + 0.16 * SunRadiance.rgb) + Horizon.rgb * 0.055;
    }
    return float4(color, 1.0);
}
