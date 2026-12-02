#include "NRD.hlsli"
#include "Microfacet.hlsli"
#include "NoiseAndSequences.hlsli"

struct Vertex { float4 positionMaterial, color, normalU, v; };
struct Hit { float t; uint primitive; float2 bary; uint instance; };
struct Surface
{
    float3 p, previousP, n, previousNormal, face, base, emission;
    float roughness, metal, waterRoughness, wetCoverage, neonPeak;
    float oceanFoam, oceanCrest, oceanBubbles;
    uint material, entering;
};
struct Plane
{
    float3 position, previousPosition, normal, color, deterministic;
    float3 albedo, specularAlbedo;
    float hitDistance, roughness;
};

cbuffer Camera : register(b0)
{
    row_major float4x4 RayBasis;
    row_major float4x4 ViewProjection;
    row_major float4x4 PreviousViewProjection;
    row_major float4x4 WorldToView;
    float4 SkyWetness, SunDirectionFrame, SunRadianceFar, SizeJitter, Lighting, SkyBottom;
    float2 AnalyticLightControl;
    float NoVacancy, TraceGuideMode;
    float4 HemiSkyRain, HemiGroundTime;
    float3 CityGlow;
    float BoardWhiteRadiance;
    float4 Puddles;
    float4 RainShelters[4];
    uint SamplesPerPixel, MaxBounces;
    float PixelWidthAtUnitDepth;
    uint NeonPeakEnabled;
    float4 NeonColorShift; // Bass, mid, treble and landmark color envelopes.
    float HeadlightIntensity;
    float4 OceanParams; // x: haze, y: mist, z: shipSpeed (0 if non-ocean), w: daylight.
}

RaytracingAccelerationStructure Scene : register(t0);
StructuredBuffer<Vertex> Vertices : register(t1);
StructuredBuffer<uint> Indices : register(t2);
Texture2D<float4> Lyrics : register(t3);
Texture2D<float4> Sign : register(t4);
struct SceneInstance
{
    row_major float4x4 current;
    row_major float4x4 previous;
    uint firstIndex;
    uint visible;
    uint2 padding;
};
struct SceneEmitter { uint instance, primitive, alias; float threshold, areaPdf; };
static const uint AnalyticProfileMask = 3u;
static const uint AnalyticDynamicFlag = 4u;
struct AnalyticEmitter
{
    float4 positionRange, directionOuter, radianceInner, aperture;
    uint alias;
    float threshold, probability;
    uint flags;
};
StructuredBuffer<SceneInstance> Instances : register(t5);
StructuredBuffer<SceneEmitter> Emitters : register(t6);
StructuredBuffer<float> EmitterPdf : register(t7);
StructuredBuffer<AnalyticEmitter> AnalyticLights : register(t8);
SamplerState LinearClamp : register(s0);
RWTexture2D<float4> Diffuse : register(u0);
RWTexture2D<float4> DiffuseSh : register(u1);
RWTexture2D<float4> Specular : register(u2);
RWTexture2D<float4> SpecularSh : register(u3);
RWTexture2D<float4> Normal : register(u4);
RWTexture2D<float> ViewZ : register(u5);
RWTexture2D<float2> Motion : register(u6);
RWTexture2D<float4> DiffuseFactor : register(u7);
RWTexture2D<float4> SpecularFactor : register(u8);
RWTexture2D<float4> Deterministic : register(u9);
RWTexture2D<float4> Reflection : register(u10);
RWTexture2D<float4> ReflectionNormal : register(u11);
RWTexture2D<float> ReflectionZ : register(u12);
RWTexture2D<float2> ReflectionMotion : register(u13);
RWTexture2D<float4> Transmission : register(u14);
RWTexture2D<float4> TransmissionNormal : register(u15);
RWTexture2D<float> TransmissionZ : register(u16);
RWTexture2D<float2> TransmissionMotion : register(u17);
RWTexture2D<float4> Noisy : register(u18);
RWTexture2D<float4> Albedo : register(u19);
RWTexture2D<float4> SpecularAlbedo : register(u20);
RWTexture2D<float4> LinearNormal : register(u21);
RWTexture2D<float> Depth : register(u22);
RWTexture2D<float> SpecularDistance : register(u23);
RWTexture2D<float> ReconstructionDepth : register(u24);
RWTexture2D<float2> ReconstructionMotion : register(u25);
RWTexture2D<float> NeonPeak : register(u26);

static const float WaterEta = 1.0 / 1.333;
static const float WaterF0 = ((1.333 - 1.0) / (1.333 + 1.0)) * ((1.333 - 1.0) / (1.333 + 1.0));
static const float3 OceanFoamColor = float3(0.86, 0.90, 0.94);
static const float Pi = 3.141592653589793;
// The packed source RGB is normal-incidence irradiance integrated over the disk.
static const float CelestialRadius = .526 * Pi / 360;
static const float DiskRadianceScale = 1 / (Pi * sin(CelestialRadius) * sin(CelestialRadius));
static const float Epsilon = .001;
static const uint OpticalLightSamples = 4;

uint PathSeed(uint2 pixel, uint vertex, uint effect)
{
    return Hash32Combine(Hash32Combine(Hash32(pixel.x + 0x035f9f29u), pixel.y), Hash32Combine(vertex, effect));
}
float3 PathSample(uint3 path, uint vertex, uint effect)
{
    return burley_shuffled_scrambled_sobol_3D(path.z, PathSeed(path.xy, vertex, effect));
}
float3 CelestialDisk(float3 direction)
{
    return dot(direction, SunDirectionFrame.xyz) >= cos(CelestialRadius) ? SunRadianceFar.rgb * DiskRadianceScale : 0;
}
float3 EnvironmentRadiance(float3 direction)
{
    // This radiance lights the scene only along unoccluded secondary paths.
    return lerp(HemiGroundTime.rgb, HemiSkyRain.rgb, saturate(.5 + .5 * direction.y)) + CityGlow.rgb;
}
float3 OceanSkyRadiance(float3 direction)
{
    float3 sky = lerp(SkyBottom.rgb, SkyWetness.rgb, pow(saturate(direction.y), 0.52));
    if (direction.y < 0.0)
        sky *= lerp(0.32, 1.0, saturate(1.0 + direction.y * 5.0));
    return sky + CityGlow.rgb * 0.25;
}
float3 FromLocal(float3 position, float3 normal)
{
    float3 tangent = normalize(cross(abs(normal.y) < .95 ? float3(0,1,0) : float3(1,0,0), normal));
    return tangent * position.x + cross(normal, tangent) * position.y + normal * position.z;
}
float3 ToLocal(float3 direction, float3 normal)
{
    float3 tangent = normalize(cross(abs(normal.y) < .95 ? float3(0,1,0) : float3(1,0,0), normal));
    return float3(dot(direction, tangent), dot(direction, cross(normal, tangent)), dot(direction, normal));
}
float3 CosineSample(float3 axis, float2 sample)
{
    float phi = 2 * Pi * sample.x;
    float z = sqrt(max(sample.y, 1e-6));
    float radius = sqrt(max(1 - z*z, 0));
    return FromLocal(float3(cos(phi) * radius, sin(phi) * radius, z), axis);
}

bool IsTransparentLyric(uint instanceId, uint primitive, float2 bary)
{
    uint offset = Instances[instanceId].firstIndex + primitive * 3;
    Vertex a = Vertices[Indices[offset]];
    if ((uint)a.positionMaterial.w != 8) return false;
    Vertex b = Vertices[Indices[offset + 1]], c = Vertices[Indices[offset + 2]];
    float2 uv = lerp(float2(a.normalU.w, a.v.x), float2(b.normalU.w, b.v.x), bary.x)
        + (float2(c.normalU.w, c.v.x) - float2(a.normalU.w, a.v.x)) * bary.y;
    return Lyrics.SampleLevel(LinearClamp, uv, 0).a < .04;
}

Hit Trace(float3 origin, float3 direction, float limit)
{
    RayDesc ray;
    ray.Origin = origin;
    ray.Direction = direction;
    ray.TMin = Epsilon;
    ray.TMax = limit;
    Hit hit = {0, 0xffffffff, float2(0, 0), 0};
#if MACHI_INLINE_TRACE
    // Keep the path state in ray generation while the hardware traverses triangles.
    RayQuery<RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES> query;
    query.TraceRayInline(Scene, RAY_FLAG_NONE, 0xff, ray);
    while (query.Proceed())
    {
        if (!IsTransparentLyric(query.CandidateInstanceID(), query.CandidatePrimitiveIndex(), query.CandidateTriangleBarycentrics()))
            query.CommitNonOpaqueTriangleHit();
    }
    if (query.CommittedStatus() == COMMITTED_TRIANGLE_HIT)
    {
        hit.t = query.CommittedRayT();
        hit.primitive = query.CommittedPrimitiveIndex();
        hit.bary = query.CommittedTriangleBarycentrics();
        hit.instance = query.CommittedInstanceID();
    }
#else
    TraceRay(Scene, RAY_FLAG_NONE, 0xff, 0, 0, 0, ray, hit);
#endif
    return hit;
}
bool Occluded(float3 origin, float3 direction, float limit)
{
    RayDesc ray;
    ray.Origin = origin;
    ray.Direction = direction;
    ray.TMin = Epsilon;
    ray.TMax = limit;
#if MACHI_INLINE_TRACE
    // The first accepted blocker is sufficient. Reject transparent lyrics before committing it.
    RayQuery<RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES | RAY_FLAG_ACCEPT_FIRST_HIT_AND_END_SEARCH> query;
    query.TraceRayInline(Scene, RAY_FLAG_NONE, 0xff, ray);
    while (query.Proceed())
    {
        if (!IsTransparentLyric(query.CandidateInstanceID(), query.CandidatePrimitiveIndex(), query.CandidateTriangleBarycentrics()))
            query.CommitNonOpaqueTriangleHit();
    }
    return query.CommittedStatus() == COMMITTED_TRIANGLE_HIT;
#else
    Hit hit = {0, 0, float2(0, 0), 0};
    // The first accepted blocker is sufficient. Any-hit still rejects transparent hologram texels.
    TraceRay(Scene, RAY_FLAG_ACCEPT_FIRST_HIT_AND_END_SEARCH | RAY_FLAG_SKIP_CLOSEST_HIT_SHADER,
        0xff, 0, 0, 0, ray, hit);
    return hit.primitive != 0xffffffff;
#endif
}
[shader("closesthit")]
void ClosestHit(inout Hit hit, BuiltInTriangleIntersectionAttributes attrs)
{
    hit.t = RayTCurrent();
    hit.primitive = PrimitiveIndex();
    hit.bary = attrs.barycentrics;
    hit.instance = InstanceID();
}
[shader("miss")]
void Miss(inout Hit hit) { hit.primitive = 0xffffffff; }

[shader("anyhit")]
void AnyHit(inout Hit hit, BuiltInTriangleIntersectionAttributes attrs)
{
    if (IsTransparentLyric(InstanceID(), PrimitiveIndex(), attrs.barycentrics)) IgnoreHit();
}

uint TriangleOffset(Hit hit) { return Instances[hit.instance].firstIndex + hit.primitive * 3; }

bool GroundMaterial(uint material) { return material == 4 || material == 9; }

float4 TileMip(float2 uv, uint tile, uint level, float2 dimensions)
{
    uint n = 256u >> level;
    // Layout shared with Build/FoliaMachi/surface-tiles.mjs.
    float2 origin = float2(tile * 390 + (level == 0 ? 0 : 258), dimensions.y - 258);
    if (level > 0) origin.y += 256 - 2 * n + (level - 1) * 2;
    return Sign.SampleLevel(LinearClamp, (origin + 1 + frac(uv) * n) / dimensions, 0);
}

float WorldPixelWidth(float3 position)
{
    return abs(mul(float4(position, 1), WorldToView).z) * PixelWidthAtUnitDepth;
}

void SurfaceTexture(inout Surface s, float3 incident)
{
    uint width, height;
    Sign.GetDimensions(width, height);
    if (width != 2048 || height < 258) return;
    uint tile = s.material == 4 ? 0 : s.material == 9 ? 1 : s.material - 12;
    float3 a = abs(s.face);
    float3 u = a.x > max(a.y, a.z) ? float3(0,0,1) : float3(1,0,0);
    float3 v = a.y >= max(a.x, a.z) ? float3(0,0,1) : float3(0,1,0);
    float period = tile == 0 ? .92 : tile == 1 ? 2 : tile == 2 ? 1.2 : 2.6;
    float2 uv = float2(dot(s.p, u), dot(s.p, v)) / period;
    float pixelWidth = WorldPixelWidth(s.p);
    float footprint = pixelWidth * 256 / (period * max(.18, abs(dot(normalize(incident), s.face))));
    float level = clamp(log2(max(footprint, 1)), 0, 4);
    uint mip = (uint)level;
    float4 texel = TileMip(uv, tile, mip, float2(width,height));
    if (mip < 4)
        texel = lerp(texel, TileMip(uv, tile, mip + 1, float2(width,height)), frac(level));
    s.base *= .38 + texel.r;
    s.roughness = clamp(s.roughness + .36*(texel.a-.5), .04, .98);
    float3 slope = u*(texel.g-.5) + v*(texel.b-.5);
    s.n = normalize(s.n - slope);
    s.previousNormal = normalize(s.previousNormal - slope);
}

float PuddleHash(float2 cell)
{
    precise float phase = cell.x * 127.1 + cell.y * 311.7;
    return frac(sin(phase) * 43758.5453);
}
float PuddleNoise(float2 position)
{
    float2 cell = floor(position);
    float2 f = frac(position);
    float2 smooth = f * f * (3 - 2 * f);
    return lerp(lerp(PuddleHash(cell), PuddleHash(cell + float2(1, 0)), smooth.x),
        lerp(PuddleHash(cell + float2(0, 1)), PuddleHash(cell + 1), smooth.x), smooth.y);
}

static const float SnowThresholdRange = .33;
static const float SnowGrainRamp = 1.0 / 3.0;
static const float SnowGrainsPerMeter = 17;

float2 SnowGrain(int2 cell, float2 position)
{
    uint hash = Hash32(asuint(cell.x) * 0x9e3779b9u + asuint(cell.y) * 0x85ebca6bu + 0x035f9f29u);
    float2 center = .25 + (.50 / 255) * float2(hash & 255u, (hash >> 8) & 255u);
    float shape = .96 + (.08 / 63) * ((hash >> 16) & 63u);
    float threshold = ((hash >> 22) + .5) * (SnowThresholdRange / 1024);
    float2 offset = position - center;
    return float2(dot(offset, offset * float2(shape, 2 - shape)), threshold);
}

float SnowCoverage(Surface s, float3 incident)
{
    float accumulation = saturate(Lighting.y);
    float upward = smoothstep(.6, .9, s.n.y);
    [branch] if (accumulation <= 0 || accumulation >= 1 || upward <= 0)
        return accumulation * upward;

    // Keep the thin layer's original threshold distribution and let the thick layer close gradually.
    float depth = accumulation * (1 - (1 - SnowThresholdRange - SnowGrainRamp)
        * smoothstep(.11, 1, accumulation));
    // Integrate the clamped opacity ramp over the uniform threshold distribution.
    float2 ramp = max(depth - float2(0, SnowThresholdRange), 0);
    float2 clipped = max(ramp - SnowGrainRamp, 0);
    float2 area = ramp * ramp - clipped * clipped;
    float mean = saturate((area.x - area.y) / (2 * SnowThresholdRange * SnowGrainRamp));

    float facing = max(.18, abs(dot(normalize(incident), s.face)));
    float footprint = WorldPixelWidth(s.p) * SnowGrainsPerMeter / facing;
    [branch] if (footprint >= 1.35) return mean * upward;

    // The hash grid places grains. Jittered centers and aspect ratios give them irregular outlines.
    float2 position = s.p.xz * SnowGrainsPerMeter;
    int2 cell = (int2)floor(position);
    float2 local = position - cell;
    float2 grains[9];
    float nearest = 2;
    [unroll] for (int i = 0; i < 9; i++)
    {
        int2 neighbor = int2(i % 3 - 1, i / 3 - 1);
        grains[i] = SnowGrain(cell + neighbor, local - neighbor);
        nearest = min(nearest, grains[i].x);
    }

    // Blend competing grains across their edges. The cap excludes any site outside the 3x3 window.
    float inverseWidth = rcp(min(.30, .035 + .80 * footprint));
    float2 coverage = 0;
    [unroll] for (int i = 0; i < 9; i++)
    {
        float weight = saturate(1 - (grains[i].x - nearest) * inverseWidth);
        weight *= weight;
        float cover = saturate((depth - grains[i].y) / SnowGrainRamp);
        coverage += float2(weight * cover, weight);
    }
    float visibility = 1 - smoothstep(.52, 1.35, footprint);
    return lerp(mean, coverage.x / coverage.y, visibility) * upward;
}

float2 RainRipple(float2 position, float scale, float time, float salt)
{
    float2 gridPosition = position * scale;
    float2 cell = floor(gridPosition);
    float2 center = cell + .22 + .56 * float2(PuddleHash(cell + salt), PuddleHash(cell + salt + 7.13));
    float period = .75 + .9 * PuddleHash(cell + salt + 3.31);
    float progress = time / period + PuddleHash(cell + salt + 11.7);
    float phase = frac(progress);
    if (HemiSkyRain.w < 1 && PuddleHash(cell + salt + floor(progress) * .37) > HemiSkyRain.w) return 0;
    float2 delta = gridPosition - center;
    float distance = length(delta);
    float wave = distance - phase * .46;
    if (abs(wave) >= .07) return 0;
    float ring = 1 - smoothstep(0, .07, abs(wave));
    return (delta / max(distance, 1e-4)) * sin(wave * 48) * ring * (1 - phase);
}
void WetGround(inout Surface s, float exposed)
{
    if (exposed <= 0 || max(SkyWetness.w, Puddles.w) <= 0 || s.face.y <= .5) return;
    float2 p = s.p.xz;
    float shelter = 0;
    [unroll] for (uint i = 0; i < 4; i++)
    {
        float2 inset = min(p - RainShelters[i].xy, RainShelters[i].zw - p);
        shelter = max(shelter, smoothstep(.05, .95, min(inset.x, inset.y)));
    }
    float fill = Puddles.w * (1 - .94 * shelter);
    float film = max(SkyWetness.w, fill) * (1 - .82 * shelter);
    float basin = .61 * PuddleNoise(p * .34 + Puddles.xy) + .29 * PuddleNoise(p * .89 - Puddles.xy)
        + .10 * PuddleNoise(p * 2.7 + Puddles.xy);
    float bank = lerp(.82, .40, fill) + .06 * (.5 - Puddles.z) + (s.material == 9 ? .07 : 0);
    // Gravel crests interrupt the shallow margin. Higher water joins the same fixed depressions.
    float depth = basin - bank - .10 * length(s.n.xz);
    float footprint = WorldPixelWidth(s.p);
    float edgeWidth = clamp(.24 * footprint, .004, .022);
    float pool = smoothstep(-edgeWidth, .045 + edgeWidth, depth) * smoothstep(0, .14, fill);
    float dampBank = smoothstep(-.14, -.015, depth) * film;
    s.base *= 1 - .17 * dampBank;
    s.wetCoverage = lerp(film * (.26 + .23 * basin + .17 * dampBank), 1, pool) * exposed;
    s.waterRoughness = lerp(.30 - .07 * dampBank, .045, pool);
    float2 wobble = float2(PuddleNoise(p * 2.7 + 3.1), PuddleNoise(p * 2.7 - 11.4)) - .5;
    float2 slope = wobble * lerp(.009, .003, pool);
    if (HemiSkyRain.w > 0 && pool > 0 && shelter < 1)
    {
        float time = SkyBottom.w;
        float2 ripple = RainRipple(p, 2.3, time, 0) + .7 * RainRipple(p, 3.9, time * 1.13, 19);
        slope += ripple * (.018 * pool * (1 - shelter));
    }
    float3 up = float3(0, 1, 0);
    float3 rippleNormal = float3(slope.x, 0, slope.y) * (film * exposed);
    float exposedPool = pool * exposed;
    s.n = normalize(lerp(s.n, up, exposedPool) + rippleNormal);
    // Reuse the small local perturbation for the prior rigid normal. The
    // moving ripple itself is stochastic shading, not geometric screen motion.
    s.previousNormal = normalize(lerp(s.previousNormal, up, exposedPool) + rippleNormal);
}

float PanelDots(float2 uv, uint material, Vertex a, Vertex b, Vertex c, SceneInstance instance, float3 position)
{
    float2 cells = a.v.yz * 1024;
    if (any(cells < 1)) return 1;
    float start = material == 6 ? 320 : 0;
    float span = material == 6 ? 79 : 319;
    float2 coordinates = float2(uv.x, (uv.y * 560 - start - .5) / span) * cells;
    float2 abUv = float2(b.normalU.w - a.normalU.w, (b.v.x - a.v.x) * (560 / span)) * cells;
    float2 acUv = float2(c.normalU.w - a.normalU.w, (c.v.x - a.v.x) * (560 / span)) * cells;
    float3 ab = mul(float4(b.positionMaterial.xyz - a.positionMaterial.xyz, 0), instance.current).xyz;
    float3 ac = mul(float4(c.positionMaterial.xyz - a.positionMaterial.xyz, 0), instance.current).xyz;
    // Differentiate clip.xy / clip.w at the hit, including foreshortening across the sign.
    float4 clip = mul(float4(position, 1), ViewProjection);
    if (clip.w < .001) return .73;
    float4 abClip = mul(float4(ab, 0), ViewProjection);
    float4 acClip = mul(float4(ac, 0), ViewProjection);
    float2 ndc = clip.xy / clip.w;
    float2 scale = .5 * SizeJitter.xy / clip.w;
    float2 abScreen = (abClip.xy - ndc * abClip.w) * scale;
    float2 acScreen = (acClip.xy - ndc * acClip.w) * scale;
    float determinant = abScreen.x * acScreen.y - acScreen.x * abScreen.y;
    float2 dX = abUv * acScreen.y - acUv * abScreen.y;
    float2 dY = acUv * abScreen.x - abUv * acScreen.x;
    float footprint = max(1e-3, max(length(dX), length(dY)) / max(abs(determinant), 1e-6));
    float mask = 1 - smoothstep(.30 - .28 * footprint, .30 + .28 * footprint, length(frac(coordinates) - .5));
    return lerp(.73, .45 + .9 * mask, 1 - smoothstep(.22, .9, footprint));
}

static const uint NeonBandMask = 3;
static const uint NeonCoreFlag = 4;

float3 TintNeon(float3 color, float amount)
{
    if (amount <= 0) return color;
    float peak = max(color.r, max(color.g, color.b));
    // Move toward rose or violet within each existing color family. Exchange
    // channels at equal Rec.709 luminance, and keep the highlight shoulder stable
    // by limiting the new channels to the original peak.
    const float blueToGreen = .0722 / .7152;
    const float redToGreen = .2126 / .7152;
    float blue = min(.62 * peak * amount, min(peak - color.b, color.g / blueToGreen));
    float red = min(.38 * peak * amount, min(peak - color.r, color.g / redToGreen));
    float cool = smoothstep(.75, .98, color.b / max(peak, 1e-6));
    return color + lerp(float3(0, -blueToGreen * blue, blue), float3(red, -redToGreen * red, 0), cool);
}

struct OceanWavePatch
{
    float4 amplitude; // Two independent pairs of sine and cosine weights.
    float4 dx, dz;
};

float4 OceanWaveCell(int2 cell, uint seed)
{
    uint hash = Hash32(asuint(cell.x) * 0x9e3779b9u + asuint(cell.y) * 0x85ebca6bu + seed);
    return float4(hash & 255u, (hash >> 8) & 255u, (hash >> 16) & 255u, hash >> 24) * (2.0 / 255.0) - 1.0;
}

OceanWavePatch OceanWavePacket(float2 position, float frequency, uint seed)
{
    float2 gridPosition = position * frequency;
    int2 cell = int2(floor(gridPosition));
    float2 f = frac(gridPosition);
    // Blend sine and cosine weights across wave groups. The crest's phase can change through a full
    // cycle while the height and its gradient stay continuous when a wave group dies away.
    float2 blend = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    float2 edge = f * (1.0 - f);
    float2 derivative = (30.0 * frequency) * edge * edge;
    float4 a = OceanWaveCell(cell, seed);
    float4 b = OceanWaveCell(cell + int2(1, 0), seed);
    float4 c = OceanWaveCell(cell + int2(0, 1), seed);
    float4 d = OceanWaveCell(cell + int2(1, 1), seed);
    float4 lower = lerp(a, b, blend.x);
    float4 upper = lerp(c, d, blend.x);
    // Compensate for the average amplitude lost when neighboring groups interfere.
    const float WaveEnergy = 1.45;
    OceanWavePatch wave;
    wave.amplitude = lerp(lower, upper, blend.y) * WaveEnergy;
    wave.dx = lerp(b - a, d - c, blend.y) * (derivative.x * WaveEnergy);
    wave.dz = (upper - lower) * (derivative.y * WaveEnergy);
    return wave;
}

void OceanWaveOctave(float2 position, float time, float2 dir, float wavelength, float steepness, float amplitude,
    float2 weights, float2 weightDx, float2 weightDz, float pixelWidthSquared, float2 grazingStretch,
    inout float2 slope, inout float crest, inout float rawVariance, inout float filteredVariance)
{
    float k = 6.2831853 / wavelength;
    float omega = sqrt(9.81 * k);
    float2 phaseGradient = dir * k;
    float s, c;
    sincos(dot(dir, position) * k - omega * time, s, c);
    float2 sineGradient = float2(weightDx.x, weightDz.x) - weights.y * phaseGradient;
    float2 cosineGradient = float2(weightDx.y, weightDz.y) + weights.x * phaseGradient;
    // The phase follows atan2(weights.y, weights.x). Use its derivative directly; near cancellation
    // the crest is weak and the denominator floor keeps the footprint estimate finite.
    float2 phaseChange = float2(weights.x * weightDx.y - weights.y * weightDx.x,
                                weights.x * weightDz.y - weights.y * weightDz.x);
    float2 localGradient = phaseGradient + phaseChange / max(dot(weights, weights), 0.16);
    // The projected pixel stretches only along the surface projection of the ray.
    float stretch = dot(localGradient, grazingStretch);
    const float FilterScale = 1.0 / (6.2831853 * 0.36);
    float widthSquared = pixelWidthSquared * (dot(localGradient, localGradient) + stretch * stretch);
    float filter = rcp(1.0 + widthSquared * (FilterScale * FilterScale));
    float variance = 0.5 * amplitude * amplitude * (dot(sineGradient, sineGradient) + dot(cosineGradient, cosineGradient));
    rawVariance += variance;
    filteredVariance += variance * filter * filter;
    // Skew slope slightly toward crests via steepness compression.
    float sharpness = clamp(weights.x * c - weights.y * s, -1.0, 1.0);
    float sharp = rcp(1.0 - steepness * 0.45 * sharpness);
    slope += (sineGradient * s + cosineGradient * c) * (amplitude * filter * sharp);
    crest += max(0.0, dot(weights, float2(s, c))) * amplitude * filter;
}

float CruiseHullSdf(float2 xz)
{
    float x = clamp(xz.x, -12.70, 12.47);
    float halfBeam;
    if (x < -8.0)
    {
        float u = (x + 8.0) / 5.55;
        halfBeam = 2.85 * sqrt(max(0.07, 1.0 - u * u));
    }
    else if (x < 5.0)
    {
        halfBeam = 2.85;
    }
    else
    {
        float t = min(1.0, (x - 5.0) / 8.2);
        halfBeam = 0.018 + 2.832 * (1.0 - t * t * (2.48 - 1.48 * t));
    }
    halfBeam *= 0.966;
    float dx = max(max(-12.70 - xz.x, xz.x - 12.47), 0.0);
    float dz = max(abs(xz.y) - halfBeam, 0.0);
    return length(float2(dx, dz));
}

float3 OceanWaveNormal(float2 slope, float3 face, float3 view)
{
    float3 tangent = float3(-slope.x, 0.0, -slope.y);
    tangent -= face * dot(face, tangent);
    float facing = max(0.0, dot(face, view));
    float lean = dot(tangent, view);
    float slopeSquared = dot(tangent, tangent);
    const float HorizonMargin = 0.15;
    // Shorten the slope only when the mean reflection would cross the actual water surface.
    // For n = normalize(face + k * tangent), solve dot(face, reflect(-view, n)) = facing * HorizonMargin.
    if (2.0 * (facing + lean) < (1.0 + HorizonMargin) * facing * (1.0 + slopeSquared))
    {
        float limit = sqrt(lean * lean + (1.0 - HorizonMargin * HorizonMargin) * facing * facing * slopeSquared) - lean;
        tangent *= saturate((1.0 - HorizonMargin) * facing / max(limit, 1e-6));
    }
    return normalize(face + tangent);
}

float3 OceanBodyColor(float bubbles)
{
    return lerp(float3(0.007, 0.035, 0.072), float3(0.038, 0.16, 0.21), bubbles);
}

float CruiseReflectionWeight(float3 position, float3 direction)
{
    // Widen the reflection of the geometric plane to include the ship across plausible wave slopes.
    float3 toShip = float3(0.0, 4.0, 0.0) - position;
    float along = max(0.0, dot(toShip, direction));
    float3 lateral = toShip - direction * along;
    float reach = 15.0 + 0.48 * along;
    float edge = reach + 6.0;
    return 1.0 - smoothstep(reach * reach, edge * edge, dot(lateral, lateral));
}

void EvaluateOceanWater(inout Surface s, float3 incident)
{
    float time = HemiGroundTime.w;
    float speed = max(OceanParams.z, 0.0);
    float2 advected = s.p.xz + float2(speed * time, 0.0);
    float radialDist = length(s.p.xz);
    float horizonFade = 1.0 - smoothstep(105.0, 178.0, radialDist);

    float seaState = lerp(0.88, 0.50, saturate(OceanParams.x))
        + 0.45 * saturate(HemiSkyRain.w)
        + 0.24 * saturate(Lighting.y);

    float3 incDir = normalize(incident);
    float pixelWidth = WorldPixelWidth(s.p);
    float pixelWidthSquared = pixelWidth * pixelWidth;
    float2 grazingStretch = incDir.xz / max(0.16, abs(incDir.y));
    float dHull = CruiseHullSdf(s.p.xz);
    float hullDamp = lerp(0.42, 1.0, smoothstep(0.0, 0.45, dHull));

    float2 slope = 0;
    float crest = 0;
    float rawVar = 0;
    float filteredVar = 0;

    float ampScale = seaState * horizonFade * hullDamp;
    OceanWavePatch swell = OceanWavePacket(advected + time * float2(-0.48, 0.22), 0.092, 0x6b8b4567u);
    OceanWaveOctave(advected, time, float2(0.880, 0.475), 13.5, 0.55, 0.165 * ampScale,
        swell.amplitude.xy, swell.dx.xy, swell.dz.xy, pixelWidthSquared, grazingStretch, slope, crest, rawVar, filteredVar);
    OceanWaveOctave(advected, time, float2(0.625, -0.781), 7.4, 0.52, 0.105 * ampScale,
        swell.amplitude.zw, swell.dx.zw, swell.dz.zw, pixelWidthSquared, grazingStretch, slope, crest, rawVar, filteredVar);
    OceanWavePatch wind = OceanWavePacket(advected + time * float2(0.34, -0.32), 0.285, 0x327b23c6u);
    OceanWaveOctave(advected, time, float2(0.951, -0.309), 4.1, 0.50, 0.062 * ampScale,
        wind.amplitude.xy, wind.dx.xy, wind.dz.xy, pixelWidthSquared, grazingStretch, slope, crest, rawVar, filteredVar);
    OceanWaveOctave(advected, time, float2(0.342, 0.940), 2.15, 0.46, 0.035 * ampScale,
        wind.amplitude.zw, wind.dx.zw, wind.dz.zw, pixelWidthSquared, grazingStretch, slope, crest, rawVar, filteredVar);
    OceanWaveOctave(advected, time, float2(-0.415, 0.910), 1.08, 0.40, 0.018 * ampScale,
        wind.amplitude.xy, wind.dx.xy, wind.dz.xy, pixelWidthSquared, grazingStretch, slope, crest, rawVar, filteredVar);
    OceanWaveOctave(advected, time, float2(0.760, 0.650), 0.50, 0.34, 0.0085 * ampScale,
        wind.amplitude.zw, wind.dx.zw, wind.dz.zw, pixelWidthSquared, grazingStretch, slope, crest, rawVar, filteredVar);
    // Fine wind-driven capillary ripples.
    OceanWaveOctave(advected, time * 1.15, float2(-0.680, 0.733), 0.24, 0.25, 0.0040 * ampScale,
        wind.amplitude.xy, wind.dx.xy, wind.dz.xy, pixelWidthSquared, grazingStretch, slope, crest, rawVar, filteredVar);
    OceanWaveOctave(advected, time * 1.25, float2(0.510, -0.860), 0.11, 0.18, 0.0018 * ampScale,
        wind.amplitude.zw, wind.dx.zw, wind.dz.zw, pixelWidthSquared, grazingStretch, slope, crest, rawVar, filteredVar);

    if (HemiSkyRain.w > 0 && radialDist < 55.0)
    {
        float2 ripple = RainRipple(s.p.xz, 2.2, time, 11.0) + 0.7 * RainRipple(s.p.xz, 3.8, time * 1.13, 37.0);
        slope += ripple * (0.048 * HemiSkyRain.w * (1.0 - smoothstep(25.0, 55.0, radialDist)));
    }

    // Hydrodynamic ship wake: bow shock, Kelvin V-arms, and twin-screw wash.
    float foam = 0;
    float bubbles = 0;
    if (radialDist < 72.0)
    {
        float2 p = s.p.xz;
        float absZ = abs(p.y);
        float zSign = p.y >= 0.0 ? 1.0 : -1.0;

        // Waterline collar foam wrapping the hull.
        float collarNoise = PuddleNoise(advected * 2.3 + float2(3.1, 7.4));
        float collar = (1.0 - smoothstep(0.02, 0.30, dHull)) * smoothstep(0.38, 0.75, collarNoise);
        foam = max(foam, collar * 0.65);

        // Bow wave crest & diverging bow spray.
        if (p.x > 6.5 && p.x < 15.2)
        {
            float bowArmZ = max(0.0, (13.35 - p.x) * 0.40);
            float bowArmDist = abs(absZ - bowArmZ);
            float bowMask = smoothstep(6.5, 11.5, p.x) * (1.0 - smoothstep(13.1, 15.0, p.x));
            float bowWave = exp(-bowArmDist * bowArmDist / 0.22) * bowMask;
            float2 bowGrad = normalize(float2(0.40, zSign));
            slope += bowGrad * (sin(bowArmDist * 7.5) * 0.24 * bowWave);
            float bowFoamNoise = PuddleNoise(advected * 3.4 - float2(time * 0.7, 0.0));
            foam = max(foam, bowWave * smoothstep(0.32, 0.76, bowFoamNoise) * 0.92);
        }

        // Kelvin V-wake arms trailing aft at +/- 19.47 deg (tan = 0.354).
        if (p.x < 10.5)
        {
            float aft = max(0.0, -12.4 - p.x);
            float armZ = 0.92 + 0.354 * max(0.0, -11.5 - p.x);
            float armDist = absZ - armZ;
            float kelvinEnv = exp(-armDist * armDist / (0.36 + 0.045 * aft)) * smoothstep(-1.0, 2.5, aft) * exp(-0.028 * aft);
            float kPhase = armDist * 5.2 - time * 1.4;
            slope += normalize(float2(0.354, zSign)) * (cos(kPhase) * 0.18 * kelvinEnv);
            // Transverse stern waves inside the Kelvin wedge.
            if (absZ < armZ && aft > 0.0)
            {
                float transEnv = exp(-0.036 * aft) * smoothstep(0.0, 1.5, aft);
                slope.x += cos(p.x * 2.1 + time * 1.6) * 0.075 * transEnv;
            }
            float wakeNoise = 0.65 * PuddleNoise(advected * 2.4 + float2(1.7, 5.2)) + 0.35 * PuddleNoise(advected * 6.1 - 3.3);
            foam = max(foam, kelvinEnv * smoothstep(0.38, 0.80, wakeNoise) * 0.84);
        }

        // Twin-screw turbulent stern propeller wash (z = +/-1.05).
        if (p.x < -12.1)
        {
            float aft = -12.1 - p.x;
            float taper = exp(-0.048 * aft);
            float halfWash = 1.28 + 0.078 * aft;
            float washEnv = (1.0 - smoothstep(halfWash * 0.45, halfWash, absZ)) * taper;
            float propCores = exp(-(absZ - 1.02) * (absZ - 1.02) / (0.28 + 0.025 * aft)) * taper;
            float2 washUv = float2(p.x * 1.85 + time * 5.4, p.y * 3.1);
            float washNoise = 0.58 * PuddleNoise(washUv) + 0.42 * PuddleNoise(washUv * 2.35 + float2(7.1, 2.3));
            float froth = (0.55 * washEnv + 0.75 * propCores) * smoothstep(0.30, 0.76, washNoise);
            foam = max(foam, saturate(froth * 0.94));
            bubbles = max(bubbles, saturate(washEnv * 0.85 + propCores * 0.50));
            slope += (float2(PuddleNoise(washUv + 1.1), PuddleNoise(washUv - 4.7)) - 0.5) * (0.16 * washEnv);
        }

        // Wind-driven whitecaps on steep open-sea crests.
        float capNoise = PuddleNoise(advected * 1.65 + float2(9.2, -3.4));
        float whitecap = smoothstep(0.145, 0.275, crest) * smoothstep(0.45, 0.82, capNoise) * saturate(0.25 + 0.75 * HemiSkyRain.w + 0.45 * Lighting.y);
        foam = max(foam, whitecap * 0.72);
    }

    foam = saturate(foam) * horizonFade;
    s.oceanFoam = foam;
    s.oceanCrest = saturate(crest / 0.22) * horizonFade;
    s.oceanBubbles = saturate(bubbles) * horizonFade;

    s.n = s.previousNormal = OceanWaveNormal(slope, s.face, -incDir);

    float subpixelVar = max(0.0, rawVar - filteredVar);
    float baseWaterRough = 0.015 + 0.014 * saturate(HemiSkyRain.w);
    s.waterRoughness = clamp(sqrt(baseWaterRough * baseWaterRough + subpixelVar * 0.42), 0.015, 0.38);
    s.wetCoverage = 1.0 - foam;

    s.base = lerp(OceanBodyColor(s.oceanBubbles), OceanFoamColor, foam);
    s.roughness = lerp(0.35, 0.78, foam);
    s.metal = 0.0;
}

void EvaluatePoolWater(inout Surface s)
{
    float time = HemiGroundTime.w;
    float2 p = s.p.xz * 3.4;
    float2 slope = float2(
        cos(p.x * 1.7 + p.y * 0.9 - time * 2.1) * 0.022 + sin(p.x * 2.9 - p.y * 2.3 + time * 2.7) * 0.015,
        sin(p.x * 1.3 - p.y * 2.1 + time * 1.9) * 0.022 + cos(p.x * 2.5 + p.y * 2.8 - time * 2.5) * 0.015);
    if (HemiSkyRain.w > 0)
        slope += RainRipple(s.p.xz, 3.6, time, 53.0) * (0.045 * HemiSkyRain.w);
    s.n = normalize(s.n + float3(-slope.x, 0.0, -slope.y));
    s.previousNormal = s.n;
    s.roughness = 0.025;
}

Surface Evaluate(Hit hit, float3 rayOrigin)
{
    uint offset = TriangleOffset(hit);
    Vertex a = Vertices[Indices[offset]], b = Vertices[Indices[offset + 1]], c = Vertices[Indices[offset + 2]];
    float3 weights = float3(1 - hit.bary.x - hit.bary.y, hit.bary);
    float3 localPosition = a.positionMaterial.xyz * weights.x + b.positionMaterial.xyz * weights.y + c.positionMaterial.xyz * weights.z;
    SceneInstance instance = Instances[hit.instance];
    Surface s;
    s.p = mul(float4(localPosition, 1), instance.current).xyz;
    float3 direction = s.p - rayOrigin;
    s.previousP = mul(float4(localPosition, 1), instance.previous).xyz;
    float3 crossNormal = cross(b.positionMaterial.xyz - a.positionMaterial.xyz, c.positionMaterial.xyz - a.positionMaterial.xyz);
    s.face = normalize(mul(float4(crossNormal, 0), instance.current).xyz);
    bool frontFace = dot(s.face, direction) < 0;
    if (!frontFace) s.face = -s.face;
    float3 localNormal = a.normalU.xyz * weights.x + b.normalU.xyz * weights.y + c.normalU.xyz * weights.z;
    s.n = normalize(mul(float4(localNormal, 0), instance.current).xyz);
    float orientation = dot(s.n, direction) > 0 ? -1 : 1;
    s.entering = orientation > 0;
    s.n *= orientation;
    s.previousNormal = normalize(mul(float4(localNormal * orientation, 0), instance.previous).xyz);
    s.material = (uint)a.positionMaterial.w;
    float4 color = a.color * weights.x + b.color * weights.y + c.color * weights.z;
    float2 uv = float2(a.normalU.w, a.v.x) * weights.x + float2(b.normalU.w, b.v.x) * weights.y
        + float2(c.normalU.w, c.v.x) * weights.z;
    s.base = saturate(color.rgb);
    s.emission = 0;
    s.neonPeak = 0;
    s.waterRoughness = 0;
    s.wetCoverage = 0;
    s.oceanFoam = 0;
    s.oceanCrest = 0;
    s.oceanBubbles = 0;
    uint materialParameters = (uint)a.v.w;
    s.roughness = materialParameters == 0 ? .72 : max(.03, (materialParameters >> 4) / 15.0);
    s.metal = (materialParameters & 15) / 15.0;
    if (s.material == 1)
        s.roughness = .035;
    if (s.material == 17)
        EvaluateOceanWater(s, direction);
    if (s.material == 18)
        EvaluatePoolWater(s);
    if (s.material == 2)
    {
        if (frontFace)
        {
            float3 pixels = Lyrics.SampleLevel(LinearClamp, uv, 0).rgb;
            float diffuser = PanelDots(uv, s.material, a, b, c, instance, s.p);
            s.emission = BoardWhiteRadiance * pixels * diffuser;
        }
        s.base *= .14;
        s.roughness = .45;
    }
    if (s.material == 6)
    {
        float3 letters = max(Lyrics.SampleLevel(LinearClamp, uv, 0).rgb, 0) * 1.55;
        float peak = max(letters.r, max(letters.g, letters.b));
        letters *= min(1, 1.25 / max(peak, 1e-6));
        s.emission = s.base * .06 + letters * PanelDots(uv, s.material, a, b, c, instance, s.p);
        s.base *= .14;
        s.roughness = .45;
    }
    if (s.material == 3)
    {
        s.emission = s.base * color.w * Lighting.z;
        if (a.v.z >= 0)
            s.emission = TintNeon(s.emission, NeonColorShift[(uint)a.v.z]);
    }
    if (s.material == 11 && frontFace)
    {
        bool isHeadlight = a.v.z < -1.5;
        s.emission = float3(a.normalU.w, a.v.xy) * (isHeadlight ? HeadlightIntensity : Lighting.z);
        if (a.v.z >= 0)
        {
            uint band = (uint)a.v.z;
            s.emission = TintNeon(s.emission, NeonColorShift[band & NeonBandMask]);
            if (NeonPeakEnabled != 0 && (band & NeonCoreFlag) != 0)
            {
                // The station column's short center segment is a steady diffuser core.
                // Cruise funnel wings expose their full crest length as HDR highlight cores.
                float core = OceanParams.z > 0 ? 1.0 : 1 - smoothstep(.10, .16, abs(s.p.y - 2.57));
                s.neonPeak = core * smoothstep(.35, .85, Lighting.z);
            }
        }
    }
    if (s.material == 12)
    {
        float phase = frac((a.normalU.w - 6 * HemiGroundTime.w) / 4);
        if (frontFace) s.emission = s.base * lerp(.18, 1.9, step(.5, phase)) * Lighting.z;
        s.base = 0;
    }
    if (s.material == 8)
    {
        float4 hologram = Lyrics.SampleLevel(LinearClamp, uv, 0);
        s.emission = hologram.rgb * float3(.28, 1.05, 1.27) * 2.8;
        s.base = 0;
    }
    bool ground = GroundMaterial(s.material);
    bool textured = ground || (s.material >= 14 && s.material <= 16);
    float snow = (s.material == 0 || textured) && s.material != 17 && s.material != 18 ? SnowCoverage(s, direction) : 0;
    if (textured)
    {
        float3 smoothNormal = s.n;
        float3 previousSmoothNormal = s.previousNormal;
        SurfaceTexture(s, direction);
        if (ground) WetGround(s, 1 - snow);
        if (snow > 0)
        {
            s.n = normalize(lerp(s.n, smoothNormal, .65 * snow));
            s.previousNormal = normalize(lerp(s.previousNormal, previousSmoothNormal, .65 * snow));
        }
    }
    if (s.material == 5 || s.material == 7 || s.material == 10)
    {
        float2 alternateUv = a.v.yz * weights.x + b.v.yz * weights.y + c.v.yz * weights.z;
        if (s.material == 10 && NoVacancy > .5)
            uv = alternateUv;
        float4 sign = Sign.SampleLevel(LinearClamp, uv, 0);
        sign.rgb *= sign.a;
        if (s.material == 7)
        {
            float2 overlayUv = alternateUv;
            if (all(overlayUv >= 0) && all(overlayUv <= 1))
            {
                float4 overlay = Lyrics.SampleLevel(LinearClamp, overlayUv, 0);
                sign.rgb = sign.rgb * (1 - overlay.a) + overlay.rgb;
                sign.a = sign.a * (1 - overlay.a) + overlay.a;
            }
        }
        s.base = s.base * (1 - sign.a) + sign.rgb;
        s.emission = sign.rgb * color.w * Lighting.z;
        if (s.material == 5 && a.v.z >= 0 && frontFace)
        {
            uint band = (uint)a.v.z;
            s.emission = TintNeon(s.emission, NeonColorShift[band & NeonBandMask]);
            if (NeonPeakEnabled != 0 && (band & NeonBandMask) == NeonBandMask)
            {
                // The convenience store uses the nearly white ink. In Kowloon only
                // a short cyan corner of the original border carries the extra headroom.
                float whiteInk = min(sign.r, min(sign.g, sign.b));
                float core = smoothstep(.88, .98, whiteInk);
                if ((band & NeonCoreFlag) != 0)
                    core = smoothstep(.18, .42, min(sign.g, sign.b) - sign.r) * (1 - smoothstep(.35, .50, s.p.x));
                s.neonPeak = core * smoothstep(.35, .85, Lighting.z);
            }
        }
    }
    if (snow > 0)
    {
        s.base = lerp(s.base, float3(.77, .84, .91), snow);
        s.roughness = lerp(s.roughness, .82, snow);
    }
    return s;
}

float3 Offset(Surface s, float3 direction)
{
    return s.p + s.face * (dot(direction, s.face) >= 0 ? Epsilon * 3 : -Epsilon * 3);
}
float3 DryF0(Surface s)
{
    // The pigment binder sits under varnish with a similar refractive index.
    // Its interface is weaker than an exposed dielectric/air boundary.
    return lerp(s.material == 13 ? .004 : .04, s.base, s.metal);
}
static const float CoatRoughness = .09;
float3 F0(Surface s) { return s.material == 13 ? .04 + (.96 * .96) * DryF0(s) : lerp(DryF0(s), WaterF0, s.wetCoverage); }
float GuideRoughness(Surface s) { return s.material == 13 ? CoatRoughness : lerp(s.roughness, s.waterRoughness, s.wetCoverage); }
float3 Fresnel(float3 f0, float cosine) { return f0 + (1 - f0) * pow(1 - saturate(cosine), 5); }
float3 GlassTint(float3 baseColor) { return lerp(.93, 1, sqrt(max(baseColor, 0))); }
float GlassFresnel(float cosine, float eta)
{
    float sin2 = eta * eta * max(0, 1 - cosine * cosine);
    if (sin2 >= 1) return 1;
    float transmittedCosine = sqrt(1 - sin2);
    float rs = (eta * cosine - transmittedCosine) / max(eta * cosine + transmittedCosine, 1e-7);
    float rp = (cosine - eta * transmittedCosine) / max(cosine + eta * transmittedCosine, 1e-7);
    return .5 * (rs * rs + rp * rp);
}

// Keep the virtual surface used by the denoisers on the transmitted side of
// each interface. Sampling Fresnel here makes identical pixels randomly report
// an interior shelf, an exterior reflector, or no surface at all.
void ContinueOpticalPath(Surface s, inout float3 direction, inout float3 throughput)
{
    float n1n2 = s.material == 18 ? WaterEta : 1.0 / 1.5;
    float eta = s.entering ? n1n2 : 1.0 / n1n2;
    float fresnel = GlassFresnel(saturate(dot(s.n, -direction)), eta);
    if (fresnel >= 1)
        direction = reflect(direction, s.n);
    else
    {
        direction = refract(direction, s.n, eta);
        throughput *= (1 - fresnel) * (s.material == 18 ? 1.0 : GlassTint(s.base));
    }
}
float GgxAlpha(Surface s) { return max(.0025, s.roughness * s.roughness); }
float StableGgxNdf(float alpha, float nh)
{
    precise float nh2 = nh * nh;
    precise float d = (1 - nh2) + alpha * alpha * nh2;
    float ratio = alpha / max(d, 1e-8);
    return ratio * ratio / Pi;
}
float PowerHeuristic(float a, float b)
{
    float scale = max(a, b);
    if (scale <= 0) return 0;
    a /= scale;
    b /= scale;
    return a * a / (a * a + b * b);
}
float WaterAlpha(Surface s) { return max(.0025, s.waterRoughness * s.waterRoughness); }

float SpecularProbability(Surface s, float3 view)
{
    float nv = saturate(dot(s.n, view));
    const float3 luminance = float3(.2126, .7152, .0722);
    float dry = saturate(dot(approxSpecularIntegralGGX(DryF0(s), GgxAlpha(s), nv), luminance));
    float reflectance = s.wetCoverage > 0 ? lerp(dry, GlassFresnel(nv, WaterEta), s.wetCoverage) : dry;
    if (s.material == 13)
    {
        float coat = Fresnel(.04, nv).x;
        reflectance = coat + (1-coat)*(1-coat)*dry;
    }
    float diffuse = dot(s.base, luminance) * (1 - s.metal) * (1 - reflectance);
    return clamp(reflectance / max(reflectance + diffuse, 1e-6), .06, .94);
}

// Conditional probability of choosing the water or dry microfacet distribution.
// The BRDF and MIS PDF still evaluate both distributions at the resulting ray.
float WaterSpecularProbability(Surface s, float nv)
{
    if (s.wetCoverage <= 0) return 0;
    if (s.wetCoverage >= 1) return 1;
    const float3 luminance = float3(.2126, .7152, .0722);
    float wet = s.wetCoverage * GlassFresnel(nv, WaterEta);
    float dry = (1 - s.wetCoverage) * dot(approxSpecularIntegralGGX(DryF0(s), GgxAlpha(s), nv), luminance);
    return wet / max(wet + dry, 1e-6);
}

float2 EvaluateGgx(float alpha, float nh, float nv, float nl)
{
    float ndf = StableGgxNdf(alpha, nh);
    return float2(ndf * evalMaskingSmithGGXCorrelated(alpha, nv, nl) / max(4 * nv * nl, 1e-6),
        ndf * evalG1GGX(alpha * alpha, nv) / max(4 * nv, 1e-6));
}

// A clear dielectric varnish overlays the pigmented, partially metallic base.
// Sample the same mixture of normal distributions used for the MIS density.
float CoatProbability(Surface s, float nv)
{
    float coat = Fresnel(.04, nv).x;
    float base = dot(approxSpecularIntegralGGX(DryF0(s), GgxAlpha(s), nv), float3(.2126,.7152,.0722));
    return coat / max(coat + (1-coat)*(1-coat)*base, 1e-6);
}

float2 EvaluateBsdf(Surface s, float3 view, float3 l, out float3 diffuse, out float3 specular)
{
    diffuse = specular = 0;
    float nv = dot(s.n, view);
    float nl = dot(s.n, l);
    if (nv <= 0 || nl <= 0 || dot(s.face, l) <= 0) return 0;
    float3 h = normalize(view + l);
    float nh = saturate(dot(s.n, h));
    float vh = saturate(dot(view, h));
    bool oceanWater = s.material == 17;
    float3 substrate = oceanWater ? OceanFoamColor : s.base * (1 - s.metal);
    float dryPdf = 0;
    if (s.wetCoverage < 1)
    {
        float2 dry = EvaluateGgx(GgxAlpha(s), nh, nv, nl);
        float3 fresnel = Fresnel(DryF0(s), vh);
        specular = dry.x * fresnel * (1 - s.wetCoverage);
        diffuse = substrate * (1 - fresnel) * ((1 - s.wetCoverage) / Pi);
        dryPdf = dry.y;
    }
    float specularPdf = dryPdf;
    if (s.material == 13)
    {
        float2 coat = EvaluateGgx(CoatRoughness * CoatRoughness, nh, nv, nl);
        float transmission = (1 - Fresnel(.04, nv).x) * (1 - Fresnel(.04, nl).x);
        diffuse *= transmission;
        specular = specular * transmission + Fresnel(.04, vh).x * coat.x;
        specularPdf = lerp(dryPdf, coat.y, CoatProbability(s, nv));
    }
    if (s.wetCoverage > 0)
    {
        float2 wet = EvaluateGgx(WaterAlpha(s), nh, nv, nl);
        specular += wet.x * GlassFresnel(vh, WaterEta) * s.wetCoverage;
        if (!oceanWater)
        {
            // A wet solid still has a diffuse substrate beneath the air/water boundary.
            float transmission = (1 - GlassFresnel(nv, WaterEta)) * (1 - GlassFresnel(nl, WaterEta));
            diffuse += substrate * (WaterEta * WaterEta * transmission * s.wetCoverage / Pi);
        }
        specularPdf = lerp(dryPdf, wet.y, WaterSpecularProbability(s, nv));
    }
    return float2(nl / Pi, specularPdf);
}

float3 SampleSpecular(Surface s, float3 view, float2 sample, float layerSample)
{
    float alpha = layerSample < WaterSpecularProbability(s, saturate(dot(s.n, view))) ? WaterAlpha(s) : GgxAlpha(s);
    if (s.material == 13 && layerSample < CoatProbability(s, saturate(dot(s.n, view))))
        alpha = CoatRoughness * CoatRoughness;
    float3 micro = FromLocal(sampleGGX_VNDF(alpha, ToLocal(view, s.n), sample), s.n);
    return reflect(-view, micro);
}

float3 AnalyticVisibility(Surface s, float3 direction, float limit)
{
    float3 origin = Offset(s, direction);
    float3 transmission = 1;
    [loop]
    for (uint i = 0; i < 5 && limit > Epsilon; i++)
    {
        // A glass hit must be the nearest intersection. Accepting arbitrary
        // candidates can jump across an opaque occluder in front of a pane.
        Hit h = Trace(origin, direction, limit);
        if (h.primitive == 0xffffffff) return transmission;
        Vertex blocker = Vertices[Indices[TriangleOffset(h)]];
        uint mat = (uint)blocker.positionMaterial.w;
        if (mat != 1 && mat != 18) return 0;
        limit -= h.t + Epsilon * 3;
        origin += direction * (h.t + Epsilon * 3);
        transmission *= mat == 18 ? float3(0.95, 0.99, 1.0) : .96 * GlassTint(saturate(blocker.color.rgb));
    }
    return limit <= Epsilon ? transmission : 0;
}

float3 OceanVolumeRadiance(Surface s, float3 view)
{
    // Broad in-scattering averages over the ripples. Use the surface angle for transmission,
    // so the sky-lit water stays visible when a single wave facet turns away from the eye.
    float transmitted = s.wetCoverage * (1.0 - GlassFresnel(saturate(dot(s.face, view)), WaterEta));
    float3 sunDirection = SunDirectionFrame.xyz;
    float sunHeight = saturate(sunDirection.y);
    float3 sunlight = SunRadianceFar.rgb;
    // Only surfaces within reach of the ship's shadow need to trace its sunlight visibility.
    float shadowReach = 14.0 + 9.0 / max(0.05, sunHeight);
    if (any(sunlight > 0.0) && dot(s.face, sunDirection) > 0.0 && dot(s.p.xz, s.p.xz) < shadowReach * shadowReach)
        sunlight *= AnalyticVisibility(s, sunDirection, SunRadianceFar.w);
    float3 illumination = HemiSkyRain.rgb * 0.75 + sunlight * (0.16 * sunHeight);
    float backlit = saturate(-dot(view.xz, sunDirection.xz));
    float3 crestLight = float3(0.004, 0.018, 0.021) * sunlight * (s.oceanCrest * backlit);
    return transmitted * (OceanBodyColor(s.oceanBubbles) * illumination + crestLight);
}

SceneEmitter SelectEmitter(float sample)
{
    float column = sample * Lighting.x;
    SceneEmitter candidate = Emitters[min((uint)column, (uint)Lighting.x - 1)];
    if (frac(column) >= candidate.threshold) return Emitters[candidate.alias];
    return candidate;
}

AnalyticEmitter SelectAnalytic(float sample)
{
    float column = sample * AnalyticLightControl.x;
    AnalyticEmitter candidate = AnalyticLights[min((uint)column, (uint)AnalyticLightControl.x - 1)];
    if (frac(column) >= candidate.threshold) return AnalyticLights[candidate.alias];
    return candidate;
}

float HeadlightAttenuation(float3 beamDir, float3 toSurface, uint profile)
{
    float fwd = dot(toSurface, beamDir);
    if (fwd <= .15) return 0;
    float3 right = normalize(cross(float3(0, 1, 0), beamDir));
    float3 up = cross(beamDir, right);
    float invFwd = rcp(fwd);
    float tanH = dot(toSurface, right) * invFwd;
    float tanV = dot(toSurface, up) * invFwd;

    bool scooter = profile == 2;
    float floodH = scooter ? .60 : .78;
    float floodVDown = scooter ? .62 : .68;
    float coreH = scooter ? .24 : .28;
    float coreV = scooter ? .15 : .15;

    float cutoff = 1 - smoothstep(.11, .22, tanV);
    float upper = lerp(.06 * (1 - smoothstep(.22, .55, tanV)), 1, cutoff);
    float vNorm = tanV < 0 ? (-tanV / floodVDown) : (tanV / .28);
    float floodR2 = (tanH / floodH) * (tanH / floodH) + vNorm * vNorm;
    float flood = 1 - smoothstep(.15, 1.0, floodR2);
    flood *= flood;
    float coreVOff = (tanV - .04) / coreV;
    float coreR2 = (tanH / coreH) * (tanH / coreH) + coreVOff * coreVOff;
    float core = exp(-2.4 * coreR2) * cutoff;
    float spill = .045 * smoothstep(.20, .70, fwd) * (1 - smoothstep(.35, .75, tanV)) * (1 - smoothstep(.55, 1.30, abs(tanH)));
    return (.42 * flood * upper + .58 * core + spill) * smoothstep(.15, .35, fwd);
}

float3 SampleHeadlightPosition(AnalyticEmitter light, float2 sampleUv, out float3 lampNormal)
{
    float3 beamDir = light.directionOuter.xyz;
    float3 horiz = float3(beamDir.x, 0, beamDir.z);
    float horizLenSq = dot(horiz, horiz);
    float3 right, up;
    if (horizLenSq > 1e-6)
    {
        lampNormal = horiz * rsqrt(horizLenSq);
        right = normalize(cross(float3(0, 1, 0), lampNormal));
        up = float3(0, 1, 0);
    }
    else
    {
        lampNormal = beamDir;
        right = float3(1, 0, 0);
        up = float3(0, 0, 1);
    }
    float2 offset = (sampleUv * 2 - 1) * light.aperture.xy;
    return light.positionRange.xyz + right * offset.x + up * offset.y;
}

void AnalyticLighting(Surface s, float3 view, AnalyticEmitter light, float2 apertureSample,
    out float3 diffuse, out float3 specular, out float3 lightDirection)
{
    diffuse = specular = lightDirection = 0;
    uint profile = light.flags & AnalyticProfileMask;
    bool isHeadlight = profile != 0;
    float lightScale = isHeadlight ? HeadlightIntensity : Lighting.z;
    if (lightScale <= 0) return;

    bool hasAperture = isHeadlight && any(light.aperture.xy > 0);
    float maxRadius = hasAperture ? length(light.aperture.xy) : 0;
    float3 toCenter = light.positionRange.xyz - s.p;
    if (light.positionRange.w > 0 && dot(toCenter, toCenter) >= (light.positionRange.w + maxRadius) * (light.positionRange.w + maxRadius))
        return;

    float3 lampNormal = light.directionOuter.xyz;
    float3 lightPos = hasAperture ? SampleHeadlightPosition(light, apertureSample, lampNormal) : light.positionRange.xyz;
    float3 delta = lightPos - s.p;
    float distanceSquared = dot(delta, delta);
    float distance = sqrt(distanceSquared);
    if (distance < Epsilon * 8 || (light.positionRange.w > 0 && distance >= light.positionRange.w)) return;
    float3 direction = delta / distance;
    if (hasAperture && dot(-direction, lampNormal) <= 0) return;
    float cosine = dot(s.n, direction);
    if (cosine <= 0 || dot(s.face, direction) <= 0) return;

    float minDistSq = hasAperture ? max(.04, dot(light.aperture.xy, light.aperture.xy) + .04) : (isHeadlight ? .12 : .015);
    float attenuation = rcp(max(distanceSquared, minDistSq));
    if (light.positionRange.w > 0)
    {
        float ratio = distance / light.positionRange.w;
        float fade = saturate(1 - ratio * ratio * ratio * ratio);
        attenuation *= fade * fade;
    }
    if (isHeadlight)
        attenuation *= HeadlightAttenuation(light.directionOuter.xyz, -direction, profile);
    else if (light.directionOuter.w >= 0)
    {
        float cone = dot(-direction, light.directionOuter.xyz);
        attenuation *= smoothstep(light.directionOuter.w, max(light.directionOuter.w + .0001, light.radianceInner.w), cone);
    }
    if (attenuation <= 1e-4) return;
    if (isHeadlight)
    {
        Surface shaded = s;
        float apertureRadius = hasAperture ? max(length(light.aperture.xy), .06) : .08;
        float lampRough = sqrt(clamp(apertureRadius / (2 * max(distance, .35)), .0025, .45));
        shaded.waterRoughness = max(shaded.waterRoughness, lampRough);
        shaded.roughness = max(shaded.roughness, lampRough);
        EvaluateBsdf(shaded, view, direction, diffuse, specular);
    }
    else
        EvaluateBsdf(s, view, direction, diffuse, specular);
    if (!any(diffuse + specular > 0)) return;
    float3 energy = light.radianceInner.rgb * lightScale * attenuation * cosine * AnalyticVisibility(s, direction, distance - Epsilon * 7);
    diffuse *= energy;
    specular *= energy;
    if (isHeadlight)
        specular = min(specular, 18);
    lightDirection = direction;
}

float3 TotalAnalyticLighting(Surface surface, float3 view)
{
    float3 total = 0;
    [loop]
    for (uint i = 0; i < (uint)AnalyticLightControl.x; i++)
    {
        AnalyticEmitter light = AnalyticLights[i];
        if ((light.flags & AnalyticProfileMask) != 0) continue;
        float3 d, r, dir;
        AnalyticLighting(surface, view, light, .5, d, r, dir);
        total += d + r;
    }
    return total;
}

void DirectHeadlights(Surface s, float3 view, uint3 path, uint vertex, bool accumulateMoments,
    float3 dFactor, float3 sFactor, out float3 diffuse, out float3 specular, out float3 momentD, out float3 momentS)
{
    diffuse = specular = momentD = momentS = 0;
    if (HeadlightIntensity <= 0) return;
    [loop]
    for (uint i = 0; i < (uint)AnalyticLightControl.x; i++)
    {
        AnalyticEmitter light = AnalyticLights[i];
        if ((light.flags & AnalyticProfileMask) == 0) continue;
        float3 toCenter = light.positionRange.xyz - s.p;
        float maxRange = light.positionRange.w + length(light.aperture.xy);
        if (light.positionRange.w > 0 && dot(toCenter, toCenter) >= maxRange * maxRange) continue;
        float2 sampleUv = PathSample(path, vertex, 160 + i).xy;
        float3 ld, lr, dir;
        AnalyticLighting(s, view, light, sampleUv, ld, lr, dir);
        diffuse += ld;
        specular += lr;
        if (accumulateMoments)
        {
            momentD += dir * _NRD_Luminance(ld / dFactor);
            momentS += dir * _NRD_Luminance(lr / sFactor);
        }
    }
}

void DirectSun(Surface s, float3 view, float2 sample, out float3 d, out float3 r)
{
    d = r = 0;
    if (!any(SunRadianceFar.rgb > 0)) return;
    // Uniform solid angle on the cap. The half-angle form avoids subtracting near-equal cosines.
    float height = 2 * sin(.5 * CelestialRadius) * sin(.5 * CelestialRadius) * sample.x;
    float radial = sqrt(height * (2 - height));
    float phi = 2 * Pi * sample.y;
    float3 l = FromLocal(float3(radial * cos(phi), radial * sin(phi), 1 - height), SunDirectionFrame.xyz);
    float cosine = dot(s.n, l);
    if (cosine > 0)
    {
        float3 ds, rs;
        EvaluateBsdf(s, view, l, ds, rs);
        if (any(ds + rs > 0))
        {
            float3 energy = SunRadianceFar.rgb * (cosine / (cos(.5 * CelestialRadius) * cos(.5 * CelestialRadius)))
                * AnalyticVisibility(s, l, SunRadianceFar.w);
            d += ds * energy;
            r += rs * energy;
        }
    }
}

void DirectEmitters(Surface s, float3 view, float3 lightSample, bool separated, float primarySpecularRate,
    bool allAnalytic, out float3 d, out float3 r, uint emitterSamples = 1)
{
    d = r = 0;
    float3 l;
    float cosine;
    float analyticChance = allAnalytic ? 0 : AnalyticLightControl.y;
    if (lightSample.x < analyticChance)
    {
        AnalyticEmitter light = SelectAnalytic(lightSample.x / analyticChance);
        float3 da, ra, unusedDir;
        AnalyticLighting(s, view, light, lightSample.yz, da, ra, unusedDir);
        float sampling = rcp(max(light.probability * analyticChance, 1e-6));
        d += da * sampling;
        r += ra * sampling;
        return;
    }
    if (Lighting.x == 0) return;

    SceneEmitter emitter = SelectEmitter((lightSample.x - analyticChance) / max(1 - analyticChance, 1e-6));
    if (!Instances[emitter.instance].visible) return;
    float radial = sqrt(lightSample.y);
    Hit lightHit = {0, emitter.primitive, radial * float2(1 - lightSample.z, lightSample.z), emitter.instance};
    Surface light = Evaluate(lightHit, s.p);
    float3 delta = light.p - s.p;
    float distance = length(delta);
    l = delta / max(distance, 1e-6);
    cosine = dot(s.n, l);
    float lightCosine = abs(dot(light.face, -l));
    if (cosine <= 0 || lightCosine <= 0 || distance < Epsilon * 8 || !any(light.emission > 0)) return;

    float3 ds, rs;
    float2 conditionalPdf = EvaluateBsdf(s, view, l, ds, rs);
    if (!any(ds + rs > 0)) return;
    // A direct connection to an area light has no intervening dielectric.
    // The BSDF path samples refraction and receives full weight after a delta event.
    if (Occluded(Offset(s, l), l, distance - Epsilon * 7)) return;
    float lightPdf = (1 - analyticChance) * emitter.areaPdf * distance * distance / lightCosine;
    float3 contribution = light.emission * (cosine / max(lightPdf, 1e-6));
    if (separated)
    {
        float diffuseRate = primarySpecularRate < 0 ? 1 : 1 - primarySpecularRate;
        float specularRate = primarySpecularRate < 0 ? 1 : primarySpecularRate;
        d += ds * contribution * PowerHeuristic(lightPdf * emitterSamples, conditionalPdf.x * diffuseRate);
        r += rs * contribution * PowerHeuristic(lightPdf * emitterSamples, conditionalPdf.y * specularRate);
    }
    else
    {
        float combined = lerp(conditionalPdf.x, conditionalPdf.y, SpecularProbability(s, view));
        float weight = PowerHeuristic(lightPdf * emitterSamples, combined);
        d += ds * contribution * weight;
        r += rs * contribution * weight;
    }
}

bool Scatter(Surface s, float3 samples, inout float3 direction, inout float3 throughput, out float bsdfPdf)
{
    float3 view = -direction;
    bsdfPdf = 0;
    if (s.material == 1 || s.material == 18)
    {
        float n1n2 = s.material == 18 ? WaterEta : 1.0 / 1.5;
        float eta = s.entering ? n1n2 : 1.0 / n1n2;
        float fresnel = GlassFresnel(saturate(dot(s.n, view)), eta);
        if (samples.z < fresnel)
            direction = reflect(direction, s.n);
        else
        {
            direction = refract(direction, s.n, eta);
            if (s.material == 1) throughput *= GlassTint(s.base);
        }
        return true;
    }

    float probability = SpecularProbability(s, view);
    bool specular = samples.z < probability;
    float layerSample = (samples.z / probability);
    direction = specular ? SampleSpecular(s, view, samples.xy, layerSample) : CosineSample(s.n, samples.xy);
    float3 d, r;
    float2 pdf = EvaluateBsdf(s, view, direction, d, r);
    bsdfPdf = lerp(pdf.x, pdf.y, probability);
    if (bsdfPdf <= 0) return false;
    throughput *= (d + r) * (saturate(dot(s.n, direction)) / bsdfPdf);
    return true;
}

Plane Follow(float3 origin, float3 direction, float3 throughput, float bsdfPdf,
    uint3 path, uint stream, uint remaining, uint firstLightSamples, bool oceanReflect = false)
{
    Plane result = (Plane)0;
    result.roughness = 1;
    result.normal = -direction;
    result.hitDistance = SunRadianceFar.w;
    bool priorAnalytic = true;
    [loop]
    for (uint step = 0; step <= remaining; step++)
    {
        Hit hit = Trace(origin, direction, SunRadianceFar.w);
        if (hit.primitive == 0xffffffff)
        {
            float3 env = (oceanReflect && step == 0) ? OceanSkyRadiance(direction) : EnvironmentRadiance(direction);
            result.color += throughput * env;
            // Non-delta vertices already integrate the disk by direct light sampling.
            if (bsdfPdf == 0) result.color += throughput * CelestialDisk(direction);
            break;
        }
        Surface s = Evaluate(hit, origin);
        bool firstSurface = result.hitDistance == SunRadianceFar.w;
        uint vertex = stream * 64 + step;
        if (firstSurface)
        {
            result.hitDistance = hit.t;
            result.position = s.p;
            result.previousPosition = s.previousP;
            result.normal = s.n;
            result.roughness = GuideRoughness(s);
        }
        if (any(s.emission > 0))
        {
            float analyticChance = priorAnalytic ? 0 : AnalyticLightControl.y;
            float emitterPdf = (1 - analyticChance) * EmitterPdf[TriangleOffset(hit) / 3]
                * hit.t * hit.t / max(abs(dot(s.face, direction)), 1e-6);
            uint lightSamples = step == 0 ? firstLightSamples : 1;
            float weight = bsdfPdf > 0 ? PowerHeuristic(bsdfPdf, emitterPdf * lightSamples) : 1;
            result.color += throughput * s.emission * weight;
        }
        if (s.material == 17 && s.entering)
            result.color += throughput * OceanVolumeRadiance(s, -direction);
        // At the budget boundary the last ray may still see a light or the sky.
        if (step == remaining) break;
        bool isOptical = s.material == 1 || s.material == 18;
        if (!isOptical)
        {
            float3 d, r, sunD, sunR;
            DirectEmitters(s, -direction, PathSample(path, vertex, 3), false, 0, false, d, r);
            DirectSun(s, -direction, PathSample(path, vertex, 4).xy, sunD, sunR);
            result.color += throughput * (d + r + sunD + sunR);
        }
        priorAnalytic = false;
        if (!Scatter(s, PathSample(path, vertex, 1), direction, throughput, bsdfPdf)) break;
        // Apply roulette after non-delta scattering. Applying it at each layer
        // of a pane increases variance without sampling any new optical lobe.
        if (!isOptical)
        {
            float survive = clamp(max(throughput.r, max(throughput.g, throughput.b)), .18, .92);
            if (PathSample(path, vertex, 6).x >= survive) break;
            throughput /= survive;
        }
        origin = Offset(s, direction);
    }
    result.color = min(max(result.color, 0), 320);
    return result;
}
Plane FollowOptical(float3 origin, float3 direction, float3 throughput, uint3 path, uint stream, bool inWater = false)
{
    Plane result = (Plane)0;
    result.hitDistance = SunRadianceFar.w;
    result.roughness = 1;
    result.normal = -direction;
    [loop]
    for (uint depth = 1; depth <= MaxBounces; depth++)
    {
        Hit hit = Trace(origin, direction, SunRadianceFar.w);
        if (hit.primitive == 0xffffffff)
        {
            result.deterministic = throughput * (EnvironmentRadiance(direction) + CelestialDisk(direction));
            return result;
        }
        if (inWater)
        {
            throughput *= exp(-hit.t * float3(0.42, 0.075, 0.04));
            inWater = false;
        }
        Surface s = Evaluate(hit, origin);
        uint vertex = stream * 64 + depth;
        if (s.material == 1 || s.material == 18)
        {
            if (depth == MaxBounces) return result;
            // Keep the transmitted guide stable while sampling the secondary interface's reflected energy.
            float n1n2 = s.material == 18 ? WaterEta : 1.0 / 1.5;
            float eta = s.entering ? n1n2 : 1.0 / n1n2;
            float fresnel = GlassFresnel(saturate(dot(s.n, -direction)), eta);
            if (fresnel < 1 && PathSample(path, vertex, 7).x < fresnel)
            {
                float3 reflected = reflect(direction, s.n);
                Plane side = Follow(Offset(s, reflected), reflected, throughput, 0, path, stream * 64 + depth,
                    MaxBounces - depth - 1, 1);
                result.color += side.color;
            }
            ContinueOpticalPath(s, direction, throughput);
            inWater = s.material == 18 && s.entering;
            origin = Offset(s, direction);
            continue;
        }

        result.hitDistance = hit.t;
        result.position = s.p;
        result.previousPosition = s.previousP;
        result.normal = s.n;
        result.roughness = GuideRoughness(s);
        if (Lighting.w > 0)
        {
            result.albedo = s.base * (1 - s.metal);
            result.specularAlbedo = F0(s);
        }
        // Preserve camera-visible emission along the ideal glass path.
        result.deterministic = throughput * s.emission;
        if (s.material == 17 && s.entering)
            result.deterministic += throughput * OceanVolumeRadiance(s, -direction);
        if (depth == MaxBounces) return result;
        result.deterministic += throughput * TotalAnalyticLighting(s, -direction);
        float3 sunDiffuse, sunSpecular, hlDiffuse, hlSpecular, unusedMomentD, unusedMomentS;
        DirectSun(s, -direction, PathSample(path, vertex, 4).xy, sunDiffuse, sunSpecular);
        DirectHeadlights(s, -direction, path, vertex, false, 1, 1, hlDiffuse, hlSpecular, unusedMomentD, unusedMomentS);
        result.color += throughput * (sunDiffuse + sunSpecular + hlDiffuse + hlSpecular);
        // Stratify the triangle alias-table sample. Use the same number of
        // light samples in the matching BSDF-path MIS weight.
        [loop]
        for (uint stratum = 0; stratum < OpticalLightSamples; stratum++)
        {
            float3 sample = PathSample(path, vertex, 3 + 32 * stratum);
            sample.x = (sample.x + stratum) / OpticalLightSamples;
            float3 d, r;
            DirectEmitters(s, -direction, sample, true, -1, true, d, r, OpticalLightSamples);
            result.color += throughput * (d + r) / OpticalLightSamples;
        }
        // Sample each lobe once and use its conditional PDF for MIS.
        [loop]
        for (uint lobe = 0; lobe < 2; lobe++)
        {
            float3 sample = PathSample(path, vertex, 1 + lobe);
            float3 outgoing = lobe == 0 ? CosineSample(s.n, sample.xy) : SampleSpecular(s, -direction, sample.xy, sample.z);
            float3 diffuse, specular;
            float2 pdf = EvaluateBsdf(s, -direction, outgoing, diffuse, specular);
            float probability = lobe == 0 ? pdf.x : pdf.y;
            if (probability <= 0) continue;
            float3 bsdf = lobe == 0 ? diffuse : specular;
            float3 weight = throughput * bsdf * (saturate(dot(s.n, outgoing)) / probability);
            Plane samplePath = Follow(Offset(s, outgoing), outgoing, weight, probability, path,
                stream * 2 + lobe + 9, MaxBounces - depth - 1, OpticalLightSamples);
            result.color += samplePath.color;
        }
        result.color = min(max(result.color, 0), 320);
        return result;
    }
    return result;
}

float2 MotionFromClip(float4 current, float4 previous)
{
    // A virtual reflection can cross the eye plane. Send its history lookup
    // off screen and keep even a grazing projection representable in RG16F.
    if (min(current.w, previous.w) <= .0001) return -SizeJitter.xy;
    float2 delta = previous.xy / previous.w - current.xy / current.w;
    return clamp(delta, -2, 2) * float2(.5, -.5) * SizeJitter.xy;
}
float2 Reproject(float3 p, float3 previous)
{
    return MotionFromClip(mul(float4(p, 1), ViewProjection), mul(float4(previous, 1), PreviousViewProjection));
}
float SignedViewZ(float3 p) { return mul(float4(p, 1), WorldToView).z; }
void ReflectPlane(Surface s, inout Plane plane)
{
    plane.position -= 2 * dot(plane.position - s.p, s.n) * s.n;
    plane.previousPosition -= 2 * dot(plane.previousPosition - s.previousP, s.previousNormal) * s.previousNormal;
    plane.normal = reflect(plane.normal, s.n);
}

float DeviceDepth(float3 position)
{
    float4 clip = mul(float4(position, 1), ViewProjection);
    return saturate(clip.z / clip.w);
}

[shader("raygeneration")]
void RayGen()
{
    uint2 pixel = DispatchRaysIndex().xy;
    float2 ndc = (float2(pixel) + .5 + SizeJitter.zw) / SizeJitter.xy * float2(2, -2) + float2(-1, 1);
    // Generating the ray directly avoids cancellation from unprojecting device Z=1.
    float3 eyeRay = mul(float3(ndc, 1), (float3x3)RayBasis);
    float nearDistance = RayBasis[2].w;
    float rayLength = length(eyeRay);
    float3 origin = RayBasis[3].xyz + eyeRay * nearDistance;
    float3 primary = eyeRay / rayLength;
    // 0: NRD guides. 1: raw only. 2: raw with temporal AA. 3: DLSS Ray Reconstruction guides.
    bool writeDenoiser = TraceGuideMode == 0;
    bool writeRayReconstruction = TraceGuideMode == 3;
    bool needsGeometryGuides = writeDenoiser || writeRayReconstruction;
    bool writeMotion = writeDenoiser || TraceGuideMode == 2;

    uint firstSample = (uint)SunDirectionFrame.w * SamplesPerPixel;
    float inverseSpp = rcp((float)SamplesPerPixel);
    float skyY = (pixel.y + .5) / SizeJitter.y;
    float3 d = 0, r = 0, dFactor = 1, sFactor = 1;
    float3 skyColor = lerp(SkyWetness.rgb, SkyBottom.rgb, skyY * skyY) + CelestialDisk(primary);
    float3 deterministic = skyColor;
    float3 dDirection = -primary, sDirection = -primary;
    float dDistance = 0, sDistance = 0;
    float3 worldNormal = -primary;
    float roughness = 1, z = -1e6, depth = 1;
    float2 motion = 0;
    float3 rawAlbedo = 0, rawSpecular = 0;
    float reflectionDominance = 0, neonPeak = 0;
    Plane reflection = (Plane)0, transmission = (Plane)0;
    reflection.hitDistance = transmission.hitDistance = SunRadianceFar.w;
    reflection.normal = transmission.normal = -primary;
    reflection.roughness = transmission.roughness = 1;
    Hit hit = Trace(origin, primary, (SunRadianceFar.w - nearDistance) * rayLength);
    if (hit.primitive != 0xffffffff)
    {
        Surface s = Evaluate(hit, origin);
        deterministic = s.emission;
        neonPeak = s.neonPeak;
        if (needsGeometryGuides)
        {
            worldNormal = s.n;
            roughness = GuideRoughness(s);
            rawAlbedo = (s.material == 1 || s.material == 18) ? 0 : s.base * (1 - s.metal);
            rawSpecular = F0(s);
            z = SignedViewZ(s.p);
        }
        depth = DeviceDepth(s.p);
        if (writeMotion || writeRayReconstruction) motion = Reproject(s.p, s.previousP);
        if (s.material == 1 || s.material == 18)
        {
            float3 reflected = reflect(primary, s.n);
            float n1n2 = s.material == 18 ? WaterEta : 1.0 / 1.5;
            float eta = s.entering ? n1n2 : 1.0 / n1n2;
            float fresnel = GlassFresnel(saturate(dot(s.n, -primary)), eta);
            float3 transmissionDirection = fresnel < 1 ? refract(primary, s.n, eta) : primary;
            float3 transmissionOrigin = Offset(s, transmissionDirection);
            float3 transmissionWeight = (1 - fresnel) * (s.material == 18 ? 1.0 : GlassTint(s.base));
            float3 reflectionWeight = fresnel;
            const float3 luma = float3(.2126, .7152, .0722);
            reflectionDominance = dot(reflectionWeight - transmissionWeight, luma);
            [loop]
            for (uint optical = 0; optical < (fresnel < 1 ? 2 : 1); optical++)
            {
                float3 direction = optical == 0 ? reflected : transmissionDirection;
                float3 originOnPane = optical == 0 ? Offset(s, direction) : transmissionOrigin;
                float3 throughput = optical == 0 ? reflectionWeight : transmissionWeight;
                bool inWater = s.material == 18 && optical == 1 && s.entering;
                Plane branch = (Plane)0;
                float3 radiance = 0;
                [loop]
                for (uint i = 0; i < SamplesPerPixel; i++)
                {
                    Plane sample = FollowOptical(originOnPane, direction, throughput, uint3(pixel, firstSample + i), optical + 1, inWater);
                    // Ideal transmission/reflection geometry is shared by all samples.
                    if (i == 0) branch = sample;
                    radiance += sample.color;
                }
                branch.color = radiance * inverseSpp;
                if (optical == 0) reflection = branch;
                else transmission = branch;
            }
            // Reflect the first non-glass world point and normal into the incident camera space.
            ReflectPlane(s, reflection);
            sDistance = reflection.hitDistance;
        }
        else if (s.material == 17)
        {
            float3 view = -primary;
            float horizonMix = smoothstep(82.0, 178.0, hit.t);
            if (writeDenoiser)
                NRD_MaterialFactors(s.n, view, OceanFoamColor * s.oceanFoam, rawSpecular, roughness, dFactor, sFactor);
            float nv = saturate(dot(s.n, view));
            float waterF = GlassFresnel(nv, WaterEta);
            float clearWater = (1.0 - waterF) * s.wetCoverage;
            float3 reflected = reflect(primary, s.n);
            // Resolve open sky at the mean direction. Where the ship can reflect, keep both sky
            // misses and ship hits in the same denoiser signal to avoid switching history per sample.
            float3 seaSky = OceanSkyRadiance(reflected) * waterF;
            float3 foamSky = HemiSkyRain.rgb * approxSpecularIntegralGGX(.04, GgxAlpha(s), nv);
            float3 skyReflection = lerp(seaSky, foamSky, s.oceanFoam);
            float reflectionWeight = horizonMix < 0.995 ? CruiseReflectionWeight(s.p, reflect(primary, s.face)) : 0.0;
            float nearShipSq = dot(s.p.xz, s.p.xz);
            float3 momentS = 0;
            uint specularRays = 0;
            [loop]
            for (uint i = 0; i < SamplesPerPixel; i++)
            {
                uint3 path = uint3(pixel, firstSample + i);
                float3 sampleD, sampleS;
                DirectSun(s, view, PathSample(path, 0, 4).xy, sampleD, sampleS);
                if (nearShipSq < 40.0 * 40.0)
                {
                    float3 emitD, emitS;
                    DirectEmitters(s, view, PathSample(path, 0, 3), true, -1, true, emitD, emitS);
                    sampleD += emitD;
                    sampleS += emitS;
                }
                float3 outgoingS = reflected;
                if (reflectionWeight > 0.0)
                {
                    float3 samples = PathSample(path, 0, 2);
                    float3 direction = SampleSpecular(s, view, samples.xy, samples.z);
                    float3 sampledDiffuse, sampledSpecular;
                    float2 conditionalPdf = EvaluateBsdf(s, view, direction, sampledDiffuse, sampledSpecular);
                    float3 tracedReflection = skyReflection;
                    if (conditionalPdf.y > 0)
                    {
                        float3 weight = sampledSpecular * saturate(dot(s.n, direction)) / conditionalPdf.y;
                        Plane sample = Follow(Offset(s, direction), direction, weight, conditionalPdf.y, path, 4,
                            min(MaxBounces - 1, 3u), 1, true);
                        tracedReflection = sample.color;
                        sDistance += sample.hitDistance;
                        specularRays++;
                        outgoingS = direction;
                    }
                    sampleS += tracedReflection * reflectionWeight;
                }
                d += sampleD;
                r += sampleS;
                if (writeDenoiser) momentS += outgoingS * _NRD_Luminance(sampleS / sFactor);
            }
            if (writeDenoiser)
            {
                dDirection = s.n;
                dDistance = 4.0;
                sDirection = momentS / max(1e-8, _NRD_Luminance(r / sFactor));
            }
            d *= inverseSpp;
            r *= inverseSpp;
            float3 foamDiffuse = OceanFoamColor * HemiSkyRain.rgb * (0.55 * s.oceanFoam);
            deterministic += skyReflection * (1.0 - reflectionWeight) + foamDiffuse;
            if (needsGeometryGuides) sDistance = specularRays > 0 ? sDistance / specularRays : SunRadianceFar.w;
            if (writeDenoiser && Lighting.w == 0 && reflectionWeight > 0.0 && s.wetCoverage > .45 && nearShipSq < 42.0 * 42.0)
            {
                Hit guideHit = Trace(Offset(s, reflected), reflected, SunRadianceFar.w);
                if (guideHit.primitive != 0xffffffff) sDistance = guideHit.t;
            }
            float3 volume = OceanVolumeRadiance(s, view);
            // Refracted underwater hull, bulbous bow & bronze propellers.
            if (nearShipSq < 22.0 * 22.0 && clearWater > 0.01)
            {
                float3 subDir = refract(primary, s.n, WaterEta);
                if (subDir.y < -0.02 && dot(subDir, s.face) < 0.0)
                {
                    Hit subHit = Trace(Offset(s, subDir), subDir, 6.0);
                    if (subHit.primitive != 0xffffffff)
                    {
                        Surface sub = Evaluate(subHit, s.p);
                        if (sub.material != 17 && sub.p.y < 0.06)
                        {
                            float3 atten = exp(-subHit.t * float3(0.55, 0.16, 0.085));
                            float3 subLight = HemiSkyRain.rgb * 0.56
                                + SunRadianceFar.rgb * saturate(dot(sub.n, SunDirectionFrame.xyz)) * 0.45;
                            // A submerged hit replaces light from beyond that depth with its own radiance.
                            volume = lerp(volume, clearWater * sub.base * subLight, atten);
                        }
                    }
                }
            }
            deterministic += volume;
            if (horizonMix > 0.0)
            {
                d *= (1.0 - horizonMix);
                r *= (1.0 - horizonMix);
                deterministic = lerp(deterministic, skyColor, horizonMix);
            }
        }
        else
        {
            float3 view = -primary;
            bool wetRoad = s.wetCoverage > .02;
            float specularRate = clamp(SpecularProbability(s, view), .25, .75);
            deterministic += TotalAnalyticLighting(s, view);
            if (writeDenoiser) NRD_MaterialFactors(s.n, view, rawAlbedo, rawSpecular, roughness, dFactor, sFactor);
            float3 momentD = 0, momentS = 0;
            uint diffuseRays = 0, specularRays = 0;
            [loop]
            for (uint i = 0; i < SamplesPerPixel; i++)
            {
                uint3 path = uint3(pixel, firstSample + i);
                float3 sampleD, sampleS, sunD, sunS, hlD, hlS, hlMomentD, hlMomentS;
                DirectEmitters(s, view, PathSample(path, 0, 3), true, wetRoad ? -1 : specularRate, true, sampleD, sampleS);
                DirectSun(s, view, PathSample(path, 0, 4).xy, sunD, sunS);
                DirectHeadlights(s, view, path, 0, writeDenoiser, dFactor, sFactor, hlD, hlS, hlMomentD, hlMomentS);
                sampleD += sunD;
                sampleS += sunS;
                float3 outgoingD = -primary, outgoingS = -primary;
                bool selectSpecular = PathSample(path, 0, 5).x < specularRate;
                // Wet surfaces sample both lobes. Other surfaces importance-sample one.
                [loop]
                for (uint lobe = 0; lobe < (wetRoad ? 2 : 1); lobe++)
                {
                    bool specular = wetRoad ? lobe == 1 : selectSpecular;
                    float3 samples = PathSample(path, 0, specular ? 2 : 1);
                    float3 direction = specular ? SampleSpecular(s, view, samples.xy, samples.z) : CosineSample(s.n, samples.xy);
                    float probability = wetRoad ? 1 : specular ? specularRate : 1 - specularRate;
                    float3 sampledDiffuse, sampledSpecular;
                    float2 conditionalPdf = EvaluateBsdf(s, view, direction, sampledDiffuse, sampledSpecular);
                    float pdf = (specular ? conditionalPdf.y : conditionalPdf.x) * probability;
                    if (pdf <= 0) continue;
                    float3 value = specular ? sampledSpecular : sampledDiffuse;
                    float3 weight = value * saturate(dot(s.n, direction)) / pdf;
                    Plane sample = Follow(Offset(s, direction), direction, weight, pdf, path, specular ? 4 : 3, MaxBounces - 1, 1);
                    if (specular)
                    {
                        sampleS += sample.color;
                        outgoingS = direction;
                        sDistance += sample.hitDistance;
                        specularRays++;
                    }
                    else
                    {
                        sampleD += sample.color;
                        outgoingD = direction;
                        dDistance += sample.hitDistance;
                        diffuseRays++;
                    }
                }
                d += sampleD + hlD;
                r += sampleS + hlS;
                if (writeDenoiser)
                {
                    momentD += outgoingD * _NRD_Luminance(sampleD / dFactor) + hlMomentD;
                    momentS += outgoingS * _NRD_Luminance(sampleS / sFactor) + hlMomentS;
                }
            }
            if (writeDenoiser)
            {
                // RELAX stores the luminance-weighted first moment in SH1.
                dDirection = momentD / max(1e-8, _NRD_Luminance(d / dFactor));
                sDirection = momentS / max(1e-8, _NRD_Luminance(r / sFactor));
                dDistance /= max(1u, diffuseRays);
            }
            if (needsGeometryGuides) sDistance /= max(1u, specularRays);
            d *= inverseSpp;
            r *= inverseSpp;
            // Keep the NRD hit distance stable when wet microfacets sample
            // different geometry. This ray supplies a guide, never radiance.
            if (writeDenoiser && Lighting.w == 0 && s.wetCoverage > .45)
            {
                float3 direction = reflect(primary, s.n);
                if (dot(direction, s.face) > 0)
                {
                    Hit guideHit = Trace(Offset(s, direction), direction, SunRadianceFar.w);
                    if (guideHit.primitive != 0xffffffff) sDistance = guideHit.t;
                }
            }
        }
    }
    else if (writeMotion || writeRayReconstruction)
    {
        // A sky direction reprojects under camera rotation, independently of translation.
        motion = MotionFromClip(mul(float4(primary, 0), ViewProjection), mul(float4(primary, 0), PreviousViewProjection));
    }

    bool validR = false, validT = false;
    float reflectedZ = 0, transmittedZ = 0;
    float2 reflectionMotion = 0, transmissionMotion = 0;
    if (needsGeometryGuides)
    {
        reflectedZ = SignedViewZ(reflection.position);
        transmittedZ = SignedViewZ(transmission.position);
        validR = reflection.hitDistance < SunRadianceFar.w && reflectedZ < -.1 && reflectedZ > -SunRadianceFar.w;
        validT = transmission.hitDistance < SunRadianceFar.w && transmittedZ < -.1 && transmittedZ > -SunRadianceFar.w;
        reflectionMotion = validR ? Reproject(reflection.position, reflection.previousPosition) : motion;
        transmissionMotion = validT ? Reproject(transmission.position, transmission.previousPosition) : 0;
        ReflectionMotion[pixel] = reflectionMotion;
    }
    if (writeDenoiser)
    {
        float4 dSh, sSh;
        Diffuse[pixel] = RELAX_FrontEnd_PackSh(d / dFactor, dDistance, dDirection, dSh, true);
        Specular[pixel] = RELAX_FrontEnd_PackSh(r / sFactor, sDistance, sDirection, sSh, true);
        DiffuseSh[pixel] = dSh;
        SpecularSh[pixel] = sSh;
        Normal[pixel] = NRD_FrontEnd_PackNormalAndRoughness(worldNormal, roughness, 0);
        ViewZ[pixel] = z;
        DiffuseFactor[pixel] = float4(dFactor, 1);
        SpecularFactor[pixel] = float4(sFactor, 1);

        Reflection[pixel] = RELAX_FrontEnd_PackRadianceAndHitDist(validR ? reflection.color : 0, reflection.hitDistance, true);
        ReflectionNormal[pixel] = NRD_FrontEnd_PackNormalAndRoughness(reflection.normal, reflection.roughness, 0);
        ReflectionZ[pixel] = validR ? reflectedZ : -1e6;
        Transmission[pixel] = RELAX_FrontEnd_PackRadianceAndHitDist(validT ? transmission.color : 0, transmission.hitDistance, true);
        TransmissionNormal[pixel] = NRD_FrontEnd_PackNormalAndRoughness(transmission.normal, transmission.roughness, 0);
        TransmissionZ[pixel] = validT ? transmittedZ : -1e6;
        TransmissionMotion[pixel] = transmissionMotion;
        Deterministic[pixel] = float4(min(NRD_FP16_MAX, deterministic + reflection.deterministic + transmission.deterministic
            + (validR ? 0 : reflection.color) + (validT ? 0 : transmission.color)), 1);
    }
    if (writeMotion) Motion[pixel] = motion;
    Noisy[pixel] = float4(min(NRD_FP16_MAX, deterministic + reflection.deterministic + transmission.deterministic
        + d + r + reflection.color + transmission.color), 1);
    Depth[pixel] = depth;
    if (NeonPeakEnabled != 0) NeonPeak[pixel] = neonPeak;
    if (writeRayReconstruction)
    {
        // RR has one G-buffer. Choose its optical lobe from the Fresnel
        // weights, independently of the stochastic sample's brightness.
        // The primary device depth above still supplies weather and DOF.
        bool useReflection = validR && (!validT || reflectionDominance > 0);
        if (useReflection || validT)
        {
            Plane guide = transmission;
            if (useReflection) guide = reflection;
            depth = DeviceDepth(guide.position);
            motion = useReflection ? reflectionMotion : transmissionMotion;
            worldNormal = guide.normal;
            roughness = guide.roughness;
            rawAlbedo = guide.albedo;
            rawSpecular = guide.specularAlbedo;
        }
        ReconstructionDepth[pixel] = depth;
        ReconstructionMotion[pixel] = motion;
        Albedo[pixel] = float4(rawAlbedo, 1);
        SpecularAlbedo[pixel] = float4(rawSpecular, 1);
        LinearNormal[pixel] = float4(worldNormal, roughness);
        SpecularDistance[pixel] = sDistance;
    }
}
