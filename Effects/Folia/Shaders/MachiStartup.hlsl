cbuffer PreviewFrame : register(b0)
{
    row_major float4x4 ViewProjection;
    row_major float4x4 RayBasis;
    float4 Sky, Ground, SunDirection, SunRadiance, HorizonHeadlights;
    float4 SkyTopHaze;
    float4 Ocean; // Pixel angle, sea strength, rain and daylight.
    float4 MoonDirection, MoonRadiance;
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
    float3 WorldPosition : TEXCOORD3;
};

PreviewPixel PreviewVS(PreviewVertex vertex)
{
    PreviewPixel pixel;
    float4 worldPosition = mul(float4(vertex.PositionMaterial.xyz, 1.0), World);
    if (vertex.PositionMaterial.w == 17) worldPosition.y = OceanCurvedHeight(worldPosition.xz);
    pixel.Position = mul(worldPosition, ViewProjection);
    pixel.Normal = mul(vertex.NormalUv.xyz, (float3x3)World);
    pixel.Color = vertex.Color.rgb;
    pixel.Emission = float3(vertex.NormalUv.w, vertex.Uv.xy);
    pixel.Material = (uint)vertex.PositionMaterial.w;
    pixel.Headlight = pixel.Material == 11 && vertex.Uv.z < -1.5 ? 1 : 0;
    pixel.WorldPosition = worldPosition.xyz;
    return pixel;
}

float3 PreviewOceanColor(float3 position, float3 direction, float distance)
{
    float blend = OceanDistanceBlend(length(position.xz));
    float3 normal = normalize(lerp(float3(0, 1, 0),
        OceanDistanceNormal(position.xz, direction, distance, Ocean.x, SunDirection.w, Ocean.y), blend));
    float3 reflected = reflect(direction, normal);
    float roughness = OceanRoughness(OceanWindSlopeVariance(Ocean.y), Ocean.z);
    float alpha = roughness * roughness;
    float3 reflectedSky = MachiOceanSkyLobe(reflected.y, 2 * alpha, HorizonHeadlights.rgb, SkyTopHaze.rgb);
    float fresnel = .02 + .55 * pow(1 - saturate(dot(normal, -direction) + .5 * alpha), 5);
    float3 direct = SunRadiance.rgb * saturate(dot(normal, SunDirection.xyz))
        + MoonRadiance.rgb * saturate(dot(normal, MoonDirection.xyz));
    float3 body = float3(.008, .051, .083) * (.78 * Sky.rgb + .18 * direct);
    float3 horizon = OceanAirRadiance(HorizonHeadlights.rgb, SkyTopHaze.w, Ocean.w);
    return lerp(horizon, lerp(body, reflectedSky, fresnel), OceanAirTransmittance(distance, SkyTopHaze.w));
}

float4 PreviewPS(PreviewPixel pixel) : SV_Target
{
    float3 normal = normalize(pixel.Normal);
    float3 ambient = lerp(Ground.rgb, Sky.rgb, 0.5 + 0.5 * normal.y);
    float3 direct = SunRadiance.rgb * saturate(dot(normal, SunDirection.xyz))
        + MoonRadiance.rgb * saturate(dot(normal, MoonDirection.xyz));
    float3 color = pixel.Color * (ambient + 0.31831 * direct);
    if (pixel.Material == 11 || pixel.Material == 19)
        color += pixel.Emission * (pixel.Headlight != 0 ? HorizonHeadlights.w : 1.0);
    if (pixel.Material == 17)
    {
        float3 toWater = pixel.WorldPosition - RayBasis[3].xyz;
        float distance = length(toWater);
        color = PreviewOceanColor(pixel.WorldPosition, toWater/distance, distance);
    }
    return float4(color, 1.0);
}

struct PreviewHorizonPixel
{
    float4 Position : SV_Position;
    float2 Ndc : TEXCOORD0;
};

PreviewHorizonPixel PreviewHorizonVS(uint vertex : SV_VertexID)
{
    PreviewHorizonPixel pixel;
    pixel.Ndc = float2((vertex << 1) & 2, vertex & 2) * float2(2, -2) + float2(-1, 1);
    pixel.Position = float4(pixel.Ndc, 0, 1);
    return pixel;
}

float4 PreviewHorizonPS(PreviewHorizonPixel pixel) : SV_Target
{
    float3 eye = RayBasis[3].xyz;
    float3 ray = normalize(mul(float3(pixel.Ndc, 1), (float3x3)RayBasis));
    float margin = OceanHorizonMargin(eye, ray);
    float pixelWidth = max(1e-6, fwidth(margin));
    float coverage = saturate(.5 + margin / pixelWidth);
    float distance;
    float3 horizon = OceanAirRadiance(HorizonHeadlights.rgb, SkyTopHaze.w, Ocean.w);
    float3 sky = MachiSkyGradient(ray, horizon, SkyTopHaze.rgb);
    if (coverage <= 0) return float4(sky, 1);
    // A partial edge samples the covered portion of the pixel before compositing.
    ray = normalize(ray - float3(0, max(0, .5 * pixelWidth - margin) * .5, 0));
    if (IntersectDistantOcean(eye, ray, distance))
        sky = lerp(sky, PreviewOceanColor(eye + ray * distance, ray, distance), coverage);
    return float4(sky, 1);
}
