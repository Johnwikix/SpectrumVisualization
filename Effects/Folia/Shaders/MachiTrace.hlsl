#include "NRD.hlsli"
#include "MachiDxrCamera.hlsl"
#include "Microfacet.hlsli"
#include "NoiseAndSequences.hlsli"

struct Vertex { float4 positionMaterial, color, normalU, v; };
struct Hit { float t; uint primitive; float2 bary; uint instance; };
struct Surface
{
    float3 p, previousP, n, previousNormal, face, base, emission;
    float roughness, metal, waterRoughness, wetCoverage, neonPeak;
    uint material, entering;
};
struct Plane
{
    float3 position, previousPosition, normal, color, deterministic;
    float3 albedo, specularAlbedo, materialFactor;
    float hitDistance, roughness;
};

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
RWTexture2D<float2> NeonPeak : register(u26); // fixture weight, steady board diffuser
RWTexture2D<float4> Unshadowed : register(u27);
RWTexture2D<float> Penumbra : register(u28);
RWTexture2D<float4> ShadowTranslucency : register(u29);

static const float WaterEta = 1.0 / 1.333;
static const float WaterF0 = ((1.333 - 1.0) / (1.333 + 1.0)) * ((1.333 - 1.0) / (1.333 + 1.0));
static const float3 OceanBodyColor = float3(0.008, 0.051, 0.083);
static const float Pi = 3.141592653589793;
static const float Epsilon = .001;
static const uint OpticalLightSamples = 4;
static const uint SolidGroup = 0, OpticalGroup = 1, OceanGroup = 2, AllGroups = 3, EmitterGroup = 4;
static const uint GlassMaterial = 1, OceanMaterial = 17, PoolMaterial = 18;

bool IsOpticalMaterial(uint material)
{
    return material == GlassMaterial || material == PoolMaterial;
}

uint PathSeed(uint2 pixel, uint vertex, uint effect)
{
    return Hash32Combine(Hash32Combine(Hash32(pixel.x + 0x035f9f29u), pixel.y), Hash32Combine(vertex, effect));
}
float3 PathSample(uint3 path, uint vertex, uint effect)
{
    uint seed = PathSeed(path.xy, vertex, effect);
    uint shuffled = bhos_owen_scramble(path.z, Hash32Combine(seed, 0));
    uint x = bhos_reverse_bits(shuffled);
    // Dimension 2 of the Sobol sequence is the binary Pascal matrix.
    // Apply its five butterfly steps to reproduce the vendor direction numbers.
    uint y = x;
    y ^= (y & 0x55555555u) << 1;
    y ^= (y & 0x33333333u) << 2;
    y ^= (y & 0x0f0f0f0fu) << 4;
    y ^= (y & 0x00ff00ffu) << 8;
    y ^= y << 16;
    uint z = bhos_sobol(shuffled, 2);
    return Hash32ToFloat(uint3(bhos_owen_scramble(x, Hash32Combine(seed, 1)),
        bhos_owen_scramble(y, Hash32Combine(seed, 2)), bhos_owen_scramble(z, Hash32Combine(seed, 3))));
}

// The 3x3 NRD hit-distance reconstruction needs both lobes nearby at 1 spp.
// Every 2x2 footprint covers all four strata, and each pixel visits them all in four samples.
float NrdLobeSample(uint3 path)
{
    uint bayer = (((path.x ^ path.y) & 1u) << 1) | (path.y & 1u);
    // Rotate the order between quartets so lobe choice cannot lock to low bits of BSDF Sobol indices.
    uint stratum = bayer ^ ((path.z ^ Hash32(path.z >> 2)) & 3u);
    float offset = burley_shuffled_scrambled_sobol_1D(path.z >> 2, PathSeed(path.xy, 0, 5));
    return (stratum + offset) * .25;
}

void AddSpecularHitDistance(inout float distance, float hitDistance, bool nrd)
{
    if (nrd)
        NRD_FrontEnd_SpecHitDistAveraging_Add(distance, hitDistance);
    else
        distance += hitDistance;
}
float3 CelestialDisk(float3 direction)
{
    // Each packed source RGB is normal-incidence irradiance integrated over its disk.
    float3 sun = dot(direction, SunDirectionFrame.xyz) >= cos(MachiCelestialRadius) ? SunRadianceFar.rgb : 0;
    float3 moon = dot(direction, MoonDirection.xyz) >= cos(MachiCelestialRadius) ? MoonRadiance.rgb : 0;
    return (sun + moon) * MachiDiskRadianceScale;
}

float3 VisibleCelestialDisk(float3 direction)
{
    float2 angle = float2(dot(direction, SunDirectionFrame.xyz), dot(direction, MoonDirection.xyz));
    return MachiVisibleCelestialDisks(SunRadianceFar.rgb, MoonRadiance.rgb, step(cos(MachiCelestialRadius), angle));
}

float3 EnvironmentRadiance(float3 direction)
{
    // This radiance lights the scene only along unoccluded secondary paths.
    return lerp(HemiGroundTime.rgb, HemiSkyRain.rgb, saturate(.5 + .5 * direction.y)) + CityGlow.rgb;
}
float3 OceanSkyRadiance(float3 direction)
{
    float3 sky = MachiSkyGradient(direction, SkyBottom.rgb, SkyWetness.rgb);
    if (direction.y < 0.0)
        sky *= lerp(OceanSkyFloor, 1.0, saturate(1.0 + direction.y / OceanSkyFalloff));
    return sky + CityGlow.rgb * 0.25;
}

float3 FilteredOceanSkyRadiance(float elevation, float radius)
{
    return MachiOceanSkyLobe(elevation, radius, SkyBottom.rgb, SkyWetness.rgb) + CityGlow.rgb * .25;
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

Hit Trace(float3 origin, float3 direction, float limit, uint instanceMask = 0xff)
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
    query.TraceRayInline(Scene, RAY_FLAG_NONE, instanceMask, ray);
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
    TraceRay(Scene, RAY_FLAG_NONE, instanceMask, 0, 0, 0, ray, hit);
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
#if !MACHI_INLINE_TRACE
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
#endif

uint TriangleOffset(Hit hit) { return Instances[hit.instance].firstIndex + hit.primitive * 3; }

bool GroundMaterial(uint material) { return material == 4 || material == 9; }

float4 TileMip(float2 uv, uint tile, uint level, float2 dimensions)
{
    uint n = 256u >> level;
    // Layout shared with Build/FoliaMachi/SurfaceAtlas.cs.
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
    float2 scale = .5 * ShadingSize / clip.w;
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
static const float CruiseBuoyLampFixture = -1.25;
static const uint CruiseWindowMaterial = 19;
static const uint SpectrumDisplayMaterial = 20;
static const uint KowloonWindowMaterial = 21;
static const uint CruiseWindowIdBits = 9;
static const uint SpectrumColumns = 19;
// Linear colors normalized to unit Rec.709 luminance.
static const float3 CruiseAmber = float3(1.495457, .919903, .334510);
static const float3 CruiseCoral = float3(1.832292, .728867, 1.235025);
static const float3 CruiseIce = float3(.438620, 1.060848, 2.050292);

float3 TintCruiseNeon(float3 color, float amount)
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

float3 CruiseWindowEmission(float3 color, uint cell)
{
    // Artificial lighting only exceeds 1 after dusk and reaches 1.45 on a clear night.
    float3 nightReduction = color * (.10 * smoothstep(1, 1.45, Lighting.z));
    float activity = Spectrum[4].w;
    if (activity <= 0 || cell == 0) return color - nightReduction;

    const uint decks = 5;
    const uint sideCells = decks * SpectrumColumns;
    cell--;
    bool end = cell >= sideCells;
    uint columns = end ? 4 : SpectrumColumns;
    uint index = end ? cell - sideCells : cell;
    uint column = index % columns;
    uint deck = index / columns;
    float height = end ? CruiseEndSpectrum[min(column, 3u)] : Spectrum[column / 4][column % 4];
    float fill = smoothstep(0, .70, height - deck);
    float hue = column / float(columns - 1);
    float3 palette = hue <= .5 ? lerp(CruiseAmber, CruiseCoral, hue * 2)
        : lerp(CruiseCoral, CruiseIce, hue * 2 - 1);

    // Cabin lights stay on underneath the spectrum. Reserve highlight headroom
    // for the colored boost through the glass and use a gentler boost in SDR.
    float peak = max(color.r, max(color.g, color.b));
    float boost = NeonPeakEnabled != 0 ? 4.2 : max(.28, .94 - .62 * peak);
    float level = activity * fill;
    return color + level * boost * palette / max(palette.r, max(palette.g, palette.b))
        - nightReduction * (1 - level);
}

float3 SpectrumDisplayEmission(float2 uv, float2 size, uint palette, float3 position, float3 normal)
{
    float activity = Spectrum[4].w;
    if (activity <= 0) return 0;

    const float2 fieldSize = float2(.91, .78);
    float2 field = (uv - (1 - fieldSize) * .5) / fieldSize;
    if (any(field < 0) || any(field >= 1)) return 0;

    // Estimate the projected display footprint even when the primary pass is
    // running at the lower render resolution of a temporal upscaler.
    float3 toCamera = RayBasis[3].xyz - position;
    float cosine = max(.30, abs(dot(normal, normalize(toCamera))));
    float2 footprint = WorldPixelWidth(position) / (cosine * size * fieldSize);
    float columnPosition = field.x * SpectrumColumns;
    uint column = min((uint)columnPosition, SpectrumColumns - 1);
    float height = Spectrum[column / 4][column % 4] * .2;
    float columnWidth = clamp(footprint.x * SpectrumColumns * .5, .02, .27);
    float columnMask = 1 - smoothstep(.37 - columnWidth, .37 + columnWidth, abs(frac(columnPosition) - .5));
    float verticalWidth = clamp(footprint.y * .5, .004, .07);
    float fill = height > 0 ? 1 - smoothstep(height - verticalWidth, height + verticalWidth, field.y) : 0;

    // Horizontal seams suggest separate LED modules. Let them fade when their
    // spacing becomes too fine at a wider field of view.
    const float rows = 7;
    float seamWidth = clamp(footprint.y * rows * .35, .025, .15);
    float seam = smoothstep(.39 - seamWidth, .39 + seamWidth, abs(frac(field.y * rows) - .5));
    float modules = 1 - .72 * seam * (1 - smoothstep(.30, .70, footprint.y * rows));
    float hue = column / float(SpectrumColumns - 1);
    float3 low = float3(1, .44, .18), high = float3(.24, 1, .74);
    if (palette == 1) { low = float3(1, .71, .20); high = float3(.24, .68, 1); }
    if (palette == 2) { low = float3(1, .28, .58); high = float3(.23, .87, 1); }
    // The unlit modules keep the SDR baseline. Only filled LED segments emit extra HDR light.
    float radiance = lerp(1.55, .74, saturate((Lighting.z - .55) / .90));
    float emission = radiance * lerp(.025, 1, fill);
    if (NeonPeakEnabled != 0) emission += 2.25 * fill;
    return activity * columnMask * modules * emission * lerp(low, high, hue);
}

float3 KowloonWindowEmission(float segment, float level)
{
    // Only the leading segment fades across its threshold. Hold both linear
    // luminance and the peak channel constant through SDR/HDR highlight mapping.
    float fill = smoothstep(.15, .55, level * 7 - segment);
    float3 hue = lerp(float3(1.48, .7515, 2.05), float3(.22, 1.126, 2.05), segment / 6);
    float radiance = lerp(.82, .36, saturate((Lighting.z - .55) / .90));
    return hue * (fill * Lighting.z * (radiance + (NeonPeakEnabled != 0 ? .16 : 0)));
}

float CruiseReflectionWeight(float3 position, float3 direction)
{
    // Allow for the spread of glossy rays around the wave facet's reflection.
    float3 toShip = float3(0.0, 4.0, 0.0) - position;
    float along = max(0.0, dot(toShip, direction));
    float3 lateral = toShip - direction * along;
    float reach = 15.0 + 0.48 * along;
    float edge = reach + 6.0;
    return 1.0 - smoothstep(reach * reach, edge * edge, dot(lateral, lateral));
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

Surface Evaluate(Hit hit, float3 rayOrigin, uint group = AllGroups)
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
    // Presampled lights have no receiver yet. Keep the winding normal and
    // front-side radiance until the actual connection is evaluated.
    bool frontFace = group == EmitterGroup || dot(s.face, direction) < 0;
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
    uint materialParameters = (uint)a.v.w;
    s.roughness = materialParameters == 0 ? .72 : max(.03, (materialParameters >> 4) / 15.0);
    s.metal = (materialParameters & 15) / 15.0;
    // Inline primary rays already classified the hit, so their shading pass
    // can compile out material code for the other groups.
    if (group == OpticalGroup || (group == AllGroups && IsOpticalMaterial(s.material)))
    {
        if (s.material == PoolMaterial)
            EvaluatePoolWater(s);
        else
            s.roughness = .035;
        return s;
    }
    if (group == OceanGroup || (group == AllGroups && s.material == OceanMaterial))
    {
        // The water instance is in world space. Its vertex history follows
        // the same barycentrics as the deformed triangle intersected by DXR.
        float3 history = a.v.xyz * weights.x + b.v.xyz * weights.y + c.v.xyz * weights.z;
        s.previousP.y = history.x;
        s.previousNormal = normalize(float3(history.y, sqrt(saturate(1 - dot(history.yz, history.yz))), history.z)) * orientation;
        // Aerated water scatters more of the incident light and breaks up
        // glossy reflections. Keep its guide albedo consistent with the volume.
        float foam = color.w;
        s.base = lerp(OceanBodyColor, float3(.63, .78, .80), foam);
        float slopeVariance = dot(float3(a.v.w,b.v.w,c.v.w),weights);
        s.waterRoughness = lerp(OceanRoughness(slopeVariance, HemiSkyRain.w), .54, foam);
        s.roughness = s.waterRoughness;
        s.wetCoverage = 1;
        s.metal = 0;
        return s;
    }
    if (s.material == 2)
    {
        if (frontFace)
        {
            float4 pixels = Lyrics.SampleLevel(LinearClamp, uv, 0);
            float diffuser = PanelDots(uv, s.material, a, b, c, instance, s.p);
            s.emission = BoardWhiteRadiance * pixels.rgb * diffuser;
            if (SteadyBoardDiffuseLimit > 0)
            {
                float high = max(s.emission.r, max(s.emission.g, s.emission.b));
                s.emission *= min(1, SteadyBoardDiffuseLimit * diffuser / max(high, 1e-6));
                // The lens resolves the excess from the glyph atlas at output resolution.
                // Paths that feed scene lighting and bloom receive the bounded emission.
                s.neonPeak = -diffuser;
            }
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
        s.emission = s.base * color.w * Lighting.z;
    if (s.material == KowloonWindowMaterial)
    {
        if (frontFace)
            s.emission = KowloonWindowEmission(a.color.w, KowloonWindowLoudness);
        return s;
    }
    if (s.material == SpectrumDisplayMaterial)
    {
        if (frontFace)
            s.emission = SpectrumDisplayEmission(uv, a.v.yz, (uint)a.color.w, s.p, s.face);
        // Dark, matte glass inside the painted casing.
        if (all(uv > float2(.024, .055)) && all(uv < float2(.976, .945)))
            s.base *= .14;
        return s;
    }
    if ((s.material == 11 || s.material == CruiseWindowMaterial) && frontFace)
    {
        bool isHeadlight = s.material == 11 && a.v.z < -1.5;
        s.emission = float3(a.normalU.w, a.v.xy) * (isHeadlight ? HeadlightIntensity : Lighting.z);
        if (s.material == CruiseWindowMaterial)
        {
            uint fixture = (uint)a.v.z;
            s.emission = CruiseWindowEmission(s.emission, fixture >> CruiseWindowIdBits);
        }
        else if (NeonPeakEnabled != 0 && a.v.z == CruiseBuoyLampFixture)
        {
            // Give the lamp a small share of the configured HDR headroom after dusk.
            s.neonPeak = .22 * smoothstep(.55, 1.45, Lighting.z);
        }
        else if (a.v.z >= 0)
        {
            uint band = (uint)a.v.z;
            if (OceanParams.z > 0)
                s.emission = TintCruiseNeon(s.emission, CruiseNeonColorShift[band & NeonBandMask]);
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
        if (s.material == 5 && a.v.z >= 0 && frontFace && NeonPeakEnabled != 0)
        {
            // The convenience store uses the nearly white ink. In Kowloon only
            // a short cyan corner of the original border carries the extra headroom.
            float whiteInk = min(sign.r, min(sign.g, sign.b));
            float core = smoothstep(.88, .98, whiteInk);
            if (((uint)a.v.z & NeonCoreFlag) != 0)
                core = smoothstep(.18, .42, min(sign.g, sign.b) - sign.r) * (1 - smoothstep(.35, .50, s.p.x));
            s.neonPeak = core * smoothstep(.35, .85, Lighting.z);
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

float OceanSkyReflectance(Surface s, float nv)
{
    // Integrate sky energy over the same rough lobe used for sun and ship
    // reflections. A single perfect-mirror Fresnel term exaggerates long
    // grazing highlights after individual short waves become unresolved.
    float alpha = WaterAlpha(s);
    float smoothWater = GlassFresnel(nv, WaterEta);
    float roughWater = saturate(approxSpecularIntegralGGX(WaterF0.xxx,alpha,nv).x);
    return lerp(smoothWater,roughWater,smoothstep(.012,.08,alpha));
}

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
    if (nv <= 0 || nl <= 0 || (s.material != 17 && dot(s.face, l) <= 0)) return 0;
    float3 h = normalize(view + l);
    float nh = saturate(dot(s.n, h));
    float vh = saturate(dot(view, h));
    bool oceanWater = s.material == 17;
    float3 substrate = s.base * (1 - s.metal);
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

float3 AnalyticVisibility(Surface s, float3 direction, float limit, uint instanceMask, out float blockerDistance)
{
    blockerDistance = NRD_FP16_MAX;
    float traveled = 0;
    float3 origin = Offset(s, direction);
    float3 transmission = 1;
    [loop]
    for (uint i = 0; i < 5 && limit > Epsilon; i++)
    {
        // A glass hit must be the nearest intersection. Accepting arbitrary
        // candidates can jump across an opaque occluder in front of a pane.
        Hit h = Trace(origin, direction, limit, instanceMask);
        if (h.primitive == 0xffffffff) return transmission;
        Vertex blocker = Vertices[Indices[TriangleOffset(h)]];
        uint mat = (uint)blocker.positionMaterial.w;
        // Use the first pane for tinted shadows, or the opaque blocker behind it.
        if (mat != 1 && mat != 18)
        {
            blockerDistance = traveled + h.t;
            return 0;
        }
        blockerDistance = min(blockerDistance, traveled + h.t);
        traveled += h.t + Epsilon * 3;
        limit -= h.t + Epsilon * 3;
        origin += direction * (h.t + Epsilon * 3);
        transmission *= mat == 18 ? float3(0.95, 0.99, 1.0) : .96 * GlassTint(saturate(blocker.color.rgb));
    }
    return limit <= Epsilon ? transmission : 0;
}

float3 AnalyticVisibility(Surface s, float3 direction, float limit, uint instanceMask = 0xff)
{
    float unused;
    return AnalyticVisibility(s, direction, limit, instanceMask, unused);
}

float3 OceanVolumeLight(Surface s, float3 view, float3 lightDirection, float3 irradiance)
{
    [branch] if (!any(irradiance > 0)) return 0;
    float height = saturate(lightDirection.y);
    // The ship can only shadow surfaces within reach of the light's elevation.
    float shadowReach = 14.0 + 9.0 / max(0.05, height);
    if (height > 0.0 && dot(s.p.xz, s.p.xz) < shadowReach * shadowReach)
        irradiance *= AnalyticVisibility(s, lightDirection, SunRadianceFar.w, 1);
    float incidence = saturate(dot(s.n, lightDirection));
    // Sloping wave shoulders transmit more light into the shallow side of the crest.
    float forwardScatter = .35 + .65 * saturate(-dot(view, lightDirection));
    float shoulder = smoothstep(-.24, .52, s.p.y) * saturate(.35 + 2.2 * (incidence - height));
    return irradiance * (s.base * (.18 * incidence) + float3(.008, .051, .054) * (shoulder * forwardScatter));
}

float3 OceanVolumeRadiance(Surface s, float3 view)
{
    // Broad in-scattering averages over the ripples. Use the surface angle for transmission,
    // so the sky-lit water stays visible when a single wave facet turns away from the eye.
    float transmitted = s.wetCoverage * (1.0 - OceanSkyReflectance(s, saturate(dot(s.n, view))));
    return transmitted * (s.base * (HemiSkyRain.rgb * .78)
        + OceanVolumeLight(s, view, SunDirectionFrame.xyz, SunRadianceFar.rgb)
        + OceanVolumeLight(s, view, MoonDirection.xyz, MoonRadiance.rgb));
}

float DistantOceanRoughness()
{
    return OceanRoughness(OceanWindSlopeVariance(OceanParams.y), HemiSkyRain.w);
}

float3 DistantOceanLight(Surface water, float3 view, float3 lightDirection, float3 irradiance, inout float3 illumination)
{
    [branch] if (!any(irradiance > 0)) return 0;
    float incidence = saturate(dot(water.n, lightDirection));
    float3 diffuse, specular;
    EvaluateBsdf(water, view, lightDirection, diffuse, specular);
    illumination += irradiance * (.18 * incidence);
    return specular * irradiance * incidence;
}

float3 DistantOceanRadiance(float3 normal, float3 direction)
{
    Surface water = (Surface)0;
    water.n = normal;
    water.wetCoverage = 1;
    water.material = OceanMaterial;
    water.waterRoughness = water.roughness = DistantOceanRoughness();
    float3 view = -direction;
    float3 reflected = reflect(direction, water.n);
    float fresnel = OceanSkyReflectance(water, saturate(dot(water.n, view)));
    float3 sky = FilteredOceanSkyRadiance(reflected.y, 2 * WaterAlpha(water));
    float3 illumination = HemiSkyRain.rgb * .78;
    float3 highlights = DistantOceanLight(water, view, SunDirectionFrame.xyz, SunRadianceFar.rgb, illumination);
    highlights += DistantOceanLight(water, view, MoonDirection.xyz, MoonRadiance.rgb, illumination);
    return lerp(OceanBodyColor * illumination, sky, fresnel) + highlights;
}

float3 DistantOceanNormal(float2 position, float3 direction, float distance)
{
    return OceanDistanceNormal(position, direction, distance, PixelWidthAtUnitDepth, OceanParams.w, OceanParams.y);
}

bool DistantOceanEnvironment(float3 origin, float3 direction, out float3 color)
{
    color = 0;
    float distance;
    if (OceanParams.z <= 0 || !IntersectDistantOcean(origin, direction, distance)) return false;
    float3 position = origin + direction * distance;
    // Only extend the open water. Local interactions still trace the displaced mesh.
    if (dot(position.xz, position.xz) < OceanDetailEnd * OceanDetailEnd) return false;
    float3 normal = DistantOceanNormal(position.xz, direction, distance);
    color = lerp(SkyBottom.rgb, DistantOceanRadiance(normal, direction), OceanAirTransmittance(distance, OceanParams.x));
    return true;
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

struct CelestialShadow
{
    float3 unshadowed, visible;
    float blocker;
};

void DirectCelestialLighting(Surface s, float3 view, float2 sample, bool accumulateMoments, float3 dFactor, float3 sFactor,
    out float3 d, out float3 r, out float3 momentD, out float3 momentS, uint shadowLight, inout CelestialShadow shadow)
{
    d = r = momentD = momentS = 0;
    bool hasSun = any(SunRadianceFar.rgb > 0);
    bool hasMoon = any(MoonRadiance.rgb > 0);
    [branch] if (!hasSun && !hasMoon) return;
    // Uniform solid angle on each cap. Reuse the 2D sample since the disks are integrated separately.
    float height = 2 * sin(.5 * MachiCelestialRadius) * sin(.5 * MachiCelestialRadius) * sample.x;
    float radial = sqrt(height * (2 - height));
    float phi = 2 * Pi * sample.y;
    float3 cap = float3(radial * cos(phi), radial * sin(phi), 1 - height);
    [loop]
    for (uint source = hasSun ? 0 : 1; source < (hasMoon ? 2 : 1); source++)
    {
        float3 irradiance = source == 0 ? SunRadianceFar.rgb : MoonRadiance.rgb;
        float3 center = source == 0 ? SunDirectionFrame.xyz : MoonDirection.xyz;
        float3 lightDirection = FromLocal(cap, center);
        float cosine = dot(s.n, lightDirection);
        if (cosine <= 0) continue;

        float3 ds, rs;
        EvaluateBsdf(s, view, lightDirection, ds, rs);
        if (!any(ds + rs > 0)) continue;

        float blocker;
        float3 visibility = AnalyticVisibility(s, lightDirection, SunRadianceFar.w, 0xff, blocker);
        float3 energy = irradiance * (cosine / (cos(.5 * MachiCelestialRadius) * cos(.5 * MachiCelestialRadius)));
        if (source + 1 == shadowLight)
        {
            float3 unshadowed = (ds + rs) * energy;
            shadow.unshadowed += unshadowed;
            shadow.visible += unshadowed * visibility;
            shadow.blocker = min(shadow.blocker, blocker);
            continue;
        }
        energy *= visibility;
        ds *= energy;
        rs *= energy;
        d += ds;
        r += rs;
        if (accumulateMoments)
        {
            momentD += lightDirection * _NRD_Luminance(ds / dFactor);
            momentS += lightDirection * _NRD_Luminance(rs / sFactor);
        }
    }
}

// Secondary paths and ocean lighting have no corresponding primary shadow guide.
void DirectCelestialLighting(Surface s, float3 view, float2 sample, bool accumulateMoments, float3 dFactor, float3 sFactor,
    out float3 d, out float3 r, out float3 momentD, out float3 momentS)
{
    CelestialShadow unused = (CelestialShadow)0;
    DirectCelestialLighting(s, view, sample, accumulateMoments, dFactor, sFactor, d, r, momentD, momentS, 0, unused);
}

#if MACHI_INLINE_TRACE
RWStructuredBuffer<uint4> PrimaryHits : register(u30);

uint LightAddress(uint index)
{
    uint2 size = (uint2)SizeJitter.xy;
    return size.x * size.y + 3 * index;
}

// ReSTIR DI only persists fresh candidates. Regenerate their sample coordinates
// from the previous seed using current geometry, sign textures and lighting.
void PresampleEmitter(uint index)
{
    bool previous = index >= LightSampleCount;
    if (previous && RestirMode != 2) return;
    uint slot = previous ? index - LightSampleCount : index;
    uint frame = ((uint)SunDirectionFrame.w - (uint)previous) & 65535;
    float3 random = PathSample(uint3(slot, 0, frame), 0, 24);
    float column = min((slot + random.x) / LightSampleCount, asfloat(0x3f7fffffu));
    SceneEmitter emitter = SelectEmitter(column);
    float radial = sqrt(random.y);
    Hit hit = {0, emitter.primitive, radial * float2(1 - random.z, random.z), emitter.instance};
    Surface light = Evaluate(hit, 0, EmitterGroup);
    // Match the frontFace tests on emission in Evaluate. A receiver behind
    // a two-sided emitter can still sample it with the absolute cosine.
    uint m = light.material;
    bool oneSided = m == 2 || m == 11 || m == 12 || m == CruiseWindowMaterial
        || m == KowloonWindowMaterial || m == SpectrumDisplayMaterial;
    uint address = LightAddress(index);
    PrimaryHits[address] = asuint(float4(light.p, emitter.areaPdf));
    PrimaryHits[address + 1] = asuint(float4(light.face, (float)oneSided));
    PrimaryHits[address + 2] = asuint(float4(Instances[emitter.instance].visible ? light.emission : 0, 0));
}
#endif

void EvaluateEmitter(Surface s, float3 view, float3 lightSample, bool separated, float primarySpecularRate,
    bool allAnalytic, out float3 d, out float3 r, out float3 l, uint emitterSamples, bool testVisibility, out float lightDistance,
    bool presampled, bool previous = false)
{
    d = r = l = 0;
    lightDistance = 0;
    float cosine;
    float analyticChance = allAnalytic ? 0 : AnalyticLightControl.y;
    if (lightSample.x < analyticChance)
    {
        AnalyticEmitter light = SelectAnalytic(lightSample.x / analyticChance);
        float3 da, ra;
        AnalyticLighting(s, view, light, lightSample.yz, da, ra, l);
        float sampling = rcp(max(light.probability * analyticChance, 1e-6));
        d += da * sampling;
        r += ra * sampling;
        return;
    }
    if (Lighting.x == 0) return;

    float column = (lightSample.x - analyticChance) / max(1 - analyticChance, 1e-6);
    float areaPdf;
    float3 position, face, emission;
#if MACHI_INLINE_TRACE
    if (presampled)
    {
        uint slot = min((uint)(column * LightSampleCount), LightSampleCount - 1);
        uint address = LightAddress(slot + (previous ? LightSampleCount : 0));
        float4 pointPdf = asfloat(PrimaryHits[address]);
        float4 normal = asfloat(PrimaryHits[address + 1]);
        position = pointPdf.xyz;
        areaPdf = pointPdf.w;
        face = normal.xyz;
        if (normal.w != 0 && dot(face, position - s.p) >= 0) return;
        emission = asfloat(PrimaryHits[address + 2].xyz);
    }
    else
#endif
    {
        SceneEmitter emitter = SelectEmitter(column);
        if (!Instances[emitter.instance].visible) return;
        float radial = sqrt(lightSample.y);
        Hit lightHit = {0, emitter.primitive, radial * float2(1 - lightSample.z, lightSample.z), emitter.instance};
        Surface light = Evaluate(lightHit, s.p);
        position = light.p;
        areaPdf = emitter.areaPdf;
        face = light.face;
        emission = light.emission;
    }
    float3 delta = position - s.p;
    float distance = length(delta);
    l = delta / max(distance, 1e-6);
    cosine = dot(s.n, l);
    float lightCosine = abs(dot(face, -l));
    if (cosine <= 0 || lightCosine <= 0 || distance < Epsilon * 8 || !any(emission > 0)) return;

    float3 ds, rs;
    float2 conditionalPdf = EvaluateBsdf(s, view, l, ds, rs);
    if (!any(ds + rs > 0)) return;
    // A direct connection to an area light has no intervening dielectric.
    // The BSDF path samples refraction and receives full weight after a delta event.
    lightDistance = distance;
    if (testVisibility && Occluded(Offset(s, l), l, distance - Epsilon * 7)) return;
    float lightPdf = (1 - analyticChance) * areaPdf * distance * distance / lightCosine;
    float3 contribution = emission * (cosine / max(lightPdf, 1e-6));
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

void DirectEmitters(Surface s, float3 view, float3 lightSample, bool separated, float primarySpecularRate,
    bool allAnalytic, out float3 d, out float3 r, out float3 l, uint emitterSamples = 1, bool presampled = false)
{
    float unusedDistance;
    EvaluateEmitter(s, view, lightSample, separated, primarySpecularRate, allAnalytic,
        d, r, l, emitterSamples, true, unusedDistance, presampled);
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

Plane FollowPath(float3 origin, float3 direction, float3 throughput, float bsdfPdf,
    uint3 path, uint stream, uint remaining, uint firstLightSamples, bool oceanReflect,
    bool splitIndirect, out float3 firstEmission, out float3 connectionNormal, bool presampled = false)
{
    firstEmission = connectionNormal = 0;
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
            float3 env;
            if (DistantOceanEnvironment(origin, direction, env))
            {
                result.color += throughput * env;
                break;
            }
            env = (oceanReflect && step == 0) ? OceanSkyRadiance(direction) : EnvironmentRadiance(direction);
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
        // The light hit at this vertex belongs to direct MIS. Only the remaining
        // incoming radiance can be reconnected to another diffuse receiver.
        if (splitIndirect && step == 0 && hit.instance == 0 && !IsOpticalMaterial(s.material)
            && s.material != OceanMaterial && s.roughness >= .45 && s.metal < .5 && s.wetCoverage < .1)
        {
            firstEmission = result.color;
            connectionNormal = s.face;
            result.color = 0;
            throughput = 1;
        }
        bool isOptical = s.material == 1 || s.material == 18;
        if (!isOptical)
        {
            float3 d, r, celestialD, celestialR, unusedDirection, unusedMomentD, unusedMomentS;
            DirectEmitters(s, -direction, PathSample(path, vertex, 3), false, 0, false, d, r, unusedDirection, 1, presampled);
            DirectCelestialLighting(s, -direction, PathSample(path, vertex, 4).xy, false, 1, 1,
                celestialD, celestialR, unusedMomentD, unusedMomentS);
            result.color += throughput * (d + r + celestialD + celestialR);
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
Plane Follow(float3 origin, float3 direction, float3 throughput, float bsdfPdf,
    uint3 path, uint stream, uint remaining, uint firstLightSamples, bool oceanReflect = false)
{
    float3 unusedEmission, unusedNormal;
    return FollowPath(origin, direction, throughput, bsdfPdf, path, stream, remaining, firstLightSamples,
        oceanReflect, false, unusedEmission, unusedNormal);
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
            float3 env;
            if (DistantOceanEnvironment(origin, direction, env))
                result.deterministic = throughput * env;
            else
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
        else if (TraceGuideMode == NrdGuides || TraceGuideMode == NrdSuperResolutionGuides)
        {
            float3 diffuseFactor, specularFactor;
            NRD_MaterialFactors(s.n, -direction, s.base * (1 - s.metal), F0(s), result.roughness, diffuseFactor, specularFactor);
            // Avoid amplifying noise through near-black absorption and grazing Fresnel weights.
            result.materialFactor = max(.04, throughput * (diffuseFactor + specularFactor));
        }
        // Preserve camera-visible emission along the ideal glass path.
        result.deterministic = throughput * s.emission;
        if (s.material == 17 && s.entering)
            result.deterministic += throughput * OceanVolumeRadiance(s, -direction);
        if (depth == MaxBounces) return result;
        result.deterministic += throughput * TotalAnalyticLighting(s, -direction);
        float3 celestialD, celestialS, hlDiffuse, hlSpecular, unusedMomentD, unusedMomentS, unusedDirection;
        DirectCelestialLighting(s, -direction, PathSample(path, vertex, 4).xy, false, 1, 1,
            celestialD, celestialS, unusedMomentD, unusedMomentS);
        DirectHeadlights(s, -direction, path, vertex, false, 1, 1, hlDiffuse, hlSpecular, unusedMomentD, unusedMomentS);
        result.color += throughput * (celestialD + celestialS + hlDiffuse + hlSpecular);
        // Stratify the triangle alias-table sample. Use the same number of
        // light samples in the matching BSDF-path MIS weight.
        [loop]
        for (uint stratum = 0; stratum < OpticalLightSamples; stratum++)
        {
            float3 sample = PathSample(path, vertex, 3 + 32 * stratum);
            sample.x = (sample.x + stratum) / OpticalLightSamples;
            float3 d, r;
            DirectEmitters(s, -direction, sample, true, -1, true, d, r, unusedDirection, OpticalLightSamples);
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

float OceanViewDepthLimit() { return SunRadianceFar.w * .995; }

float OceanDeviceDepth(float3 position)
{
    // Both forms of water must stay below depth 1, even where a mesh hit
    // rounds to the far plane. Depth 1 identifies sky in the post passes.
    float depthLimit = -RayBasis[0].w + RayBasis[1].w / OceanViewDepthLimit();
    return min(DeviceDepth(position), depthLimit);
}

void CameraRay(uint2 pixel, out float3 origin, out float3 primary, out float limit)
{
    // Generating the ray directly avoids cancellation from unprojecting device Z=1.
    float3 eyeRay = WorldEyeRay(pixel);
    float nearDistance = RayBasis[2].w;
    float rayLength = length(eyeRay);
    origin = RayBasis[3].xyz + eyeRay * nearDistance;
    primary = eyeRay / rayLength;
    limit = (SunRadianceFar.w - nearDistance) * rayLength;
}

Hit TracePrimarySurface(float3 origin, float3 direction, float limit)
{
    Hit hit = Trace(origin, direction, limit);
    if (hit.primitive != 0xffffffff || OceanParams.z <= 0) return hit;

    float meanDistance;
    if (!IntersectDistantOcean(origin, direction, meanDistance)) return hit;
    float2 meanPosition = origin.xz + direction.xz * meanDistance;
    if (dot(meanPosition, meanPosition) >= OceanDetailEnd * OceanDetailEnd) return hit;

    // The camera's far plane can cross the moving waves when the camera is
    // outside the detailed patch. Include this part of the ocean in the ray
    // before switching to the analytic surface at the end of the wave detail.
    const uint oceanInstanceMask = 2;
    return Trace(origin, direction, max(limit, meanDistance) + OceanDetailEnd, oceanInstanceMask);
}

#if MACHI_INLINE_TRACE
[numthreads(8, 8, 1)]
void TracePrimary(uint2 pixel : SV_DispatchThreadID)
{
    if (any(pixel >= (uint2)SizeJitter.xy)) return;
    float3 origin, primary;
    float limit;
    CameraRay(pixel, origin, primary, limit);
    Hit hit = TracePrimarySurface(origin, primary, limit);
    uint group = SolidGroup;
    if (hit.primitive != 0xffffffff)
    {
        uint material = (uint)Vertices[Indices[TriangleOffset(hit)]].positionMaterial.w;
        group = material == OceanMaterial ? OceanGroup : IsOpticalMaterial(material) ? OpticalGroup : SolidGroup;
    }
    // DXR instance IDs occupy the lower 24 bits. Each pixel belongs to exactly one shading dispatch.
    uint index = pixel.y * (uint)SizeJitter.x + pixel.x;
    PrimaryHits[index] = uint4(hit.primitive, hit.instance | (group << 24), asuint(hit.bary));
    if (index < 2 * LightSampleCount && Lighting.x > 0) PresampleEmitter(index);
}
#endif

#include "MachiRestir.hlsl"

void ShadeScene(uint2 pixel, uint group, uint sampleLane = 0, uint sampleStride = 1, bool resample = false)
{
#if MACHI_INLINE_TRACE
    if (any(pixel >= (uint2)SizeJitter.xy)) return;
    uint4 packed = PrimaryHits[pixel.y * (uint)SizeJitter.x + pixel.x];
    if ((packed.y >> 24) != group)
    {
        if (resample) StoreReservoirs(pixel, (RestirRecord)0);
        return;
    }
    Hit hit = { 0, packed.x, asfloat(packed.zw), packed.y & 0xffffff };
#endif
    float3 origin, primary;
    float limit;
    CameraRay(pixel, origin, primary, limit);
    bool writeDenoiser = TraceGuideMode == NrdGuides || TraceGuideMode == NrdSuperResolutionGuides;
    bool writeMoments = writeDenoiser && DirectionalNrd != 0;
    bool writeRayReconstruction = TraceGuideMode == RayReconstructionGuides;
    bool needsGeometryGuides = writeDenoiser || writeRayReconstruction;
    bool writeMotion = writeDenoiser || TraceGuideMode == RawMotionGuides;

    RestirRecord reservoirs = (RestirRecord)0;
    uint firstSample = (uint)SunDirectionFrame.w * SamplesPerPixel;
    float inverseSpp = rcp((float)SamplesPerPixel);
    float skyY = (pixel.y + .5) / SizeJitter.y;
    float3 d = 0, r = 0, dFactor = 1, sFactor = 1;
    CelestialShadow shadow = (CelestialShadow)0;
    shadow.blocker = NRD_FP16_MAX;
    float3 skyColor = (OceanParams.z > 0
        ? MachiSkyGradient(primary, SkyBottom.rgb, SkyWetness.rgb)
        : lerp(SkyWetness.rgb, SkyBottom.rgb, skyY * skyY)) + VisibleCelestialDisk(primary);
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
#if !MACHI_INLINE_TRACE
    Hit hit = TracePrimarySurface(origin, primary, limit);
#endif
    if (hit.primitive != 0xffffffff)
    {
        Surface s = Evaluate(hit, origin, group);
        deterministic = s.emission;
        neonPeak = s.neonPeak;
        bool opticalSurface = group == OpticalGroup || (group == AllGroups && IsOpticalMaterial(s.material));
        bool oceanSurface = group == OceanGroup || (group == AllGroups && s.material == OceanMaterial);
        float oceanBlend = oceanSurface ? OceanDistanceBlend(length(s.p.xz)) : 0;
        float oceanDistance = 0;
        float3 distantNormal = s.n;
        if (oceanSurface)
        {
            oceanDistance = length(s.p - RayBasis[3].xyz);
            if (oceanBlend > 0) distantNormal = DistantOceanNormal(s.p.xz, primary, oceanDistance);
        }
        if (needsGeometryGuides)
        {
            worldNormal = oceanBlend > 0 ? normalize(lerp(s.n, distantNormal, oceanBlend)) : s.n;
            roughness = lerp(GuideRoughness(s), DistantOceanRoughness(), oceanBlend);
            rawAlbedo = opticalSurface ? 0 : s.base * (1 - s.metal);
            rawSpecular = F0(s);
            // Glass has no primary diffuse or specular lighting. Its reflection and transmission use their
            // own view depths, so exclude the empty lobes from neighboring surface histories.
            if (!opticalSurface)
            {
                z = SignedViewZ(s.p);
                if (oceanSurface) z = max(z, -OceanViewDepthLimit());
            }
        }
        depth = oceanSurface ? OceanDeviceDepth(s.p) : DeviceDepth(s.p);
        if (writeMotion || writeRayReconstruction) motion = Reproject(s.p, s.previousP);
        if (opticalSurface)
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
                for (uint i = sampleLane; i < SamplesPerPixel; i += sampleStride)
                {
                    Plane sample = FollowOptical(originOnPane, direction, throughput, uint3(pixel, firstSample + i), optical + 1, inWater);
                    // Ideal transmission/reflection geometry is shared by all samples.
                    if (i == 0) branch = sample;
                    radiance += sample.color;
                }
#if MACHI_INLINE_TRACE
                if (sampleStride == 4)
                {
                    radiance += QuadReadAcrossX(radiance);
                    radiance += QuadReadAcrossY(radiance);
                }
#endif
                branch.color = radiance * inverseSpp;
                if (optical == 0) reflection = branch;
                else transmission = branch;
            }
            if (sampleLane != 0) return;
            // Reflect the first non-glass world point and normal into the incident camera space.
            ReflectPlane(s, reflection);
            sDistance = reflection.hitDistance;
        }
        else if (oceanBlend >= 1)
        {
            deterministic = DistantOceanRadiance(distantNormal, primary);
            sDistance = SunRadianceFar.w;
        }
        else if (oceanSurface)
        {
            float3 view = -primary;
            if (writeDenoiser)
                NRD_MaterialFactors(s.n, view, 0, rawSpecular, roughness, dFactor, sFactor);
            float nv = saturate(dot(s.n, view));
            float waterF = OceanSkyReflectance(s, nv);
            float clearWater = (1.0 - waterF) * s.wetCoverage;
            float3 reflected = reflect(primary, s.n);
            // A change in microfacet slope moves the reflection by twice that angle.
            float reflectionRadius = min(.5, 2 * WaterAlpha(s));
            float3 skyReflection = FilteredOceanSkyRadiance(reflected.y, reflectionRadius) * waterF;
            // Keep traced sky misses and ship hits in the same denoiser signal.
            float reflectionWeight = CruiseReflectionWeight(s.p, reflected) * (1 - oceanBlend);
            float nearShipSq = dot(s.p.xz, s.p.xz);
            float3 momentS = 0;
            uint specularRays = 0;
            if (writeDenoiser) sDistance = NRD_FrontEnd_SpecHitDistAveraging_Begin();
            [loop]
            for (uint i = 0; i < SamplesPerPixel; i++)
            {
                uint3 path = uint3(pixel, firstSample + i);
                float3 sampleD, sampleS, unusedMomentD, celestialMomentS;
                DirectCelestialLighting(s, view, PathSample(path, 0, 4).xy, writeMoments, 1, sFactor,
                    sampleD, sampleS, unusedMomentD, celestialMomentS);
                if (writeMoments) momentS += celestialMomentS;
                if (nearShipSq < 40.0 * 40.0)
                {
                    float3 emitD, emitS, lightDirection;
                    DirectEmitters(s, view, PathSample(path, 0, 3), true, -1, true, emitD, emitS, lightDirection);
                    sampleD += emitD;
                    sampleS += emitS;
                    if (writeMoments) momentS += lightDirection * _NRD_Luminance(emitS / sFactor);
                }
                d += sampleD;
                r += sampleS;
            }
            if (reflectionWeight > 0)
            {
                // Balance a strong nearby hull reflection with the opposite azimuth of
                // the same visible-normal sample.
                float pairWeight = SamplesPerPixel == 1 && !writeRayReconstruction
                    ? .5 * smoothstep(.15, .55, reflectionWeight) * (1 - smoothstep(18 * 18, 25 * 25, nearShipSq)) : 0;
                uint reflectionSamples = SamplesPerPixel + (pairWeight > 0 ? 1u : 0u);
                [loop] for (uint i = 0; i < reflectionSamples; ++i)
                {
                    bool paired = i == SamplesPerPixel;
                    uint3 path = uint3(pixel, firstSample + (paired ? 0u : i));
                    float3 outgoingS = reflected;
                    float3 samples = PathSample(path, 0, 2);
                    if (paired) samples.y = frac(samples.y + .5);
                    float3 direction = SampleSpecular(s, view, samples.xy, samples.z);
                    float3 sampledDiffuse, sampledSpecular;
                    float2 conditionalPdf = EvaluateBsdf(s, view, direction, sampledDiffuse, sampledSpecular);
                    float3 tracedReflection = skyReflection;
                    if (conditionalPdf.y > 0)
                    {
                        float3 weight = sampledSpecular * saturate(dot(s.n, direction)) / conditionalPdf.y;
                        Plane sample = Follow(Offset(s, direction), direction, weight, conditionalPdf.y, path, paired ? 5u : 4u,
                            min(MaxBounces - 1, 3u), 1, true);
                        tracedReflection = sample.color;
                        AddSpecularHitDistance(sDistance, sample.hitDistance, writeDenoiser);
                        specularRays++;
                        outgoingS = direction;
                    }
                    float3 reflectionSample = tracedReflection * (reflectionWeight * (paired ? pairWeight : 1 - pairWeight));
                    r += reflectionSample;
                    if (writeMoments) momentS += outgoingS * _NRD_Luminance(reflectionSample / sFactor);
                }
            }
            if (writeDenoiser)
            {
                dDirection = s.n;
                dDistance = 4.0;
                if (writeMoments) sDirection = momentS / max(1e-8, _NRD_Luminance(r / sFactor));
            }
            d *= inverseSpp;
            r *= inverseSpp;
            deterministic += skyReflection * (1.0 - reflectionWeight);
            if (writeDenoiser)
            {
                NRD_FrontEnd_SpecHitDistAveraging_End(sDistance);
                if (reflectionWeight == 0) sDistance = SunRadianceFar.w; // Only distant sky and direct lighting.
            }
            else if (writeRayReconstruction)
                sDistance = specularRays > 0 ? sDistance / specularRays : SunRadianceFar.w;
            if (writeDenoiser && Lighting.w == 0 && reflectionWeight > 0.0 && s.wetCoverage > .45 && nearShipSq < 42.0 * 42.0)
            {
                Hit guideHit = Trace(Offset(s, reflected), reflected, SunRadianceFar.w);
                if (guideHit.primitive != 0xffffffff) sDistance = sDistance > 0 ? min(sDistance, guideHit.t) : guideHit.t;
            }
            float3 volume = OceanVolumeRadiance(s, view);
            // Refracted underwater hull, bulbous bow & bronze propellers.
            if (nearShipSq < 22.0 * 22.0 && clearWater > 0.01)
            {
                float3 subDir = refract(primary, s.n, WaterEta);
                if (subDir.y < -0.02)
                {
                    Hit subHit = Trace(Offset(s, subDir), subDir, 6.0);
                    if (subHit.primitive != 0xffffffff)
                    {
                        Surface sub = Evaluate(subHit, s.p);
                        if (sub.material != 17)
                        {
                            // Light crosses the surface twice on its way to and from the hull.
                            float depth = max(0, s.p.y - sub.p.y);
                            bool hasSun = any(SunRadianceFar.rgb > 0);
                            float3 keyDirection = hasSun ? SunDirectionFrame.xyz : MoonDirection.xyz;
                            float3 keyRadiance = hasSun ? SunRadianceFar.rgb : MoonRadiance.rgb;
                            float keyDepth = depth / max(.45, keyDirection.y);
                            const float3 extinction = float3(1.45, .36, .18);
                            float3 atten = exp(-(subHit.t + keyDepth) * extinction);
                            float3 subLight = HemiSkyRain.rgb * 0.56
                                + keyRadiance * saturate(dot(sub.n, keyDirection)) * 0.45;
                            // A submerged hit replaces light from beyond that depth with its own radiance.
                            volume = lerp(volume, clearWater * sub.base * subLight, atten);
                            [branch] if (hasSun && any(MoonRadiance.rgb > 0))
                            {
                                float moonDepth = depth / max(.45, MoonDirection.y);
                                float3 moonAtten = exp(-(subHit.t + moonDepth) * extinction);
                                float moonIncidence = saturate(dot(sub.n, MoonDirection.xyz));
                                volume += clearWater * sub.base * MoonRadiance.rgb * (.45 * moonIncidence) * moonAtten;
                            }
                        }
                    }
                }
            }
            deterministic += volume;
            if (oceanBlend > 0)
            {
                d *= 1 - oceanBlend;
                r *= 1 - oceanBlend;
                deterministic = lerp(deterministic, DistantOceanRadiance(distantNormal, primary), oceanBlend);
            }
        }
        else
        {
            float3 view = -primary;
            bool wetRoad = s.wetCoverage > .02;
            float specularRate = clamp(SpecularProbability(s, view), .25, .75);
            deterministic += TotalAnalyticLighting(s, view);
            bool reuse = resample && hit.instance == 0;
            if (reuse) InitializeReceiver(s, reservoirs);
            if (writeDenoiser) NRD_MaterialFactors(s.n, view, rawAlbedo, rawSpecular, roughness, dFactor, sFactor);
            float3 momentD = 0, momentS = 0;
            uint diffuseRays = 0, specularRays = 0;
            if (writeDenoiser) sDistance = NRD_FrontEnd_SpecHitDistAveraging_Begin();
            [loop]
            for (uint i = 0; i < SamplesPerPixel; i++)
            {
                uint3 path = uint3(pixel, firstSample + i);
                float3 sampleD, sampleS, celestialD, celestialS, celestialMomentD, celestialMomentS;
                float3 lightDirection, hlD, hlS, hlMomentD, hlMomentS;
                bool reuseSample = reuse && i == 0;
                // Additional samples can cheaply compare two fresh points in the
                // inline table. Only the first sample reads and writes history.
#if MACHI_INLINE_TRACE
                bool resampleLight = reuse;
#else
                bool resampleLight = reuseSample;
#endif
                if (resampleLight && Lighting.x > 0)
                    ResampleDirect(s, view, path, reuseSample, wetRoad ? -1 : specularRate,
                        reservoirs, sampleD, sampleS, lightDirection);
                else
                    DirectEmitters(s, view, PathSample(path, 0, 3), true, wetRoad ? -1 : specularRate, true, sampleD, sampleS, lightDirection, 1, resample);
                DirectCelestialLighting(s, view, PathSample(path, 0, 4).xy, writeMoments, dFactor, sFactor,
                    celestialD, celestialS, celestialMomentD, celestialMomentS, ShadowLight, shadow);
                DirectHeadlights(s, view, path, 0, writeMoments, dFactor, sFactor, hlD, hlS, hlMomentD, hlMomentS);
                if (writeMoments)
                {
                    momentD += lightDirection * _NRD_Luminance(sampleD / dFactor) + celestialMomentD + hlMomentD;
                    momentS += lightDirection * _NRD_Luminance(sampleS / sFactor) + celestialMomentS + hlMomentS;
                }
                sampleD += celestialD;
                sampleS += celestialS;
                bool selectSpecular = (writeDenoiser ? NrdLobeSample(path) : PathSample(path, 0, 5).x) < specularRate;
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
                    bool reuseDiffuse = reuseSample && !specular && MaxBounces > 1;
                    float3 firstEmission, connectionNormal;
                    Plane sample = FollowPath(Offset(s, direction), direction, weight, pdf, path, specular ? 4 : 3,
                        MaxBounces - 1, 1, false, reuseDiffuse, firstEmission, connectionNormal, resample);
                    if (reuseDiffuse)
                        ResampleIndirect(s, view, path, probability, weight, firstEmission, connectionNormal,
                            reservoirs, sample, direction);
                    if (specular)
                    {
                        sampleS += sample.color;
                        if (writeMoments) momentS += direction * _NRD_Luminance(sample.color / sFactor);
                        AddSpecularHitDistance(sDistance, sample.hitDistance, writeDenoiser);
                        specularRays++;
                    }
                    else
                    {
                        sampleD += sample.color;
                        if (writeMoments) momentD += direction * _NRD_Luminance(sample.color / dFactor);
                        dDistance += sample.hitDistance;
                        diffuseRays++;
                    }
                }
                d += sampleD + hlD;
                r += sampleS + hlS;
            }
            if (writeMoments)
            {
                // RELAX stores the luminance-weighted first moment in SH1.
                dDirection = momentD / max(1e-8, _NRD_Luminance(d / dFactor));
                sDirection = momentS / max(1e-8, _NRD_Luminance(r / sFactor));
            }
            if (writeDenoiser)
            {
                dDistance /= max(1u, diffuseRays);
                NRD_FrontEnd_SpecHitDistAveraging_End(sDistance);
            }
            else if (writeRayReconstruction) sDistance /= max(1u, specularRays);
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
                    if (guideHit.primitive != 0xffffffff) sDistance = sDistance > 0 ? min(sDistance, guideHit.t) : guideHit.t;
                }
            }
        }
        if (oceanSurface)
        {
            float air = OceanAirTransmittance(oceanDistance, OceanParams.x);
            d *= air;
            r *= air;
            deterministic = lerp(SkyBottom.rgb, deterministic, air);
        }
    }
    else
    {
        float3 eye = RayBasis[3].xyz;
        float oceanDistance;
        if (OceanParams.z > 0 && IntersectDistantOcean(eye, primary, oceanDistance))
        {
            float3 position = eye + primary * oceanDistance;
            worldNormal = DistantOceanNormal(position.xz, primary, oceanDistance);
            deterministic = lerp(SkyBottom.rgb, DistantOceanRadiance(worldNormal, primary), OceanAirTransmittance(oceanDistance, OceanParams.x));
            roughness = DistantOceanRoughness();
            rawAlbedo = OceanBodyColor;
            rawSpecular = WaterF0;
            sDistance = SunRadianceFar.w;
            // Separate the distant surface from sky in depth while reprojecting
            // its actual world position, which lies beyond the finite camera range.
            z = max(SignedViewZ(position), -OceanViewDepthLimit());
            depth = OceanDeviceDepth(position);
            if (writeMotion || writeRayReconstruction) motion = Reproject(position, position);
        }
        else if (writeMotion || writeRayReconstruction)
        {
            // A sky direction reprojects under camera rotation, independently of translation.
            motion = MotionFromClip(mul(float4(primary, 0), ViewProjection), mul(float4(primary, 0), PreviousViewProjection));
        }
    }

    if (resample) StoreReservoirs(pixel, reservoirs);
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
        if (writeMoments)
        {
            float4 dSh, sSh;
            Diffuse[pixel] = RELAX_FrontEnd_PackSh(d / dFactor, dDistance, dDirection, dSh, true);
            Specular[pixel] = RELAX_FrontEnd_PackSh(r / sFactor, sDistance, sDirection, sSh, true);
            DiffuseSh[pixel] = dSh;
            SpecularSh[pixel] = sSh;
        }
        else
        {
            Diffuse[pixel] = RELAX_FrontEnd_PackRadianceAndHitDist(d / dFactor, dDistance, true);
            Specular[pixel] = RELAX_FrontEnd_PackRadianceAndHitDist(r / sFactor, sDistance, true);
        }
        Normal[pixel] = NRD_FrontEnd_PackNormalAndRoughness(worldNormal, roughness, 0);
        ViewZ[pixel] = z;
        if (ShadowLight != 0)
        {
            // Energy-weighted visibility retains partial coverage at higher spp and colored transmission.
            float blocker = any(shadow.unshadowed > 0) ? shadow.blocker : 0;
            float3 visibility = shadow.visible / max(1e-8, shadow.unshadowed);
            Unshadowed[pixel] = float4(min(NRD_FP16_MAX, shadow.unshadowed * inverseSpp), 1);
            Penumbra[pixel] = SIGMA_FrontEnd_PackPenumbra(blocker, tan(MachiCelestialRadius));
            ShadowTranslucency[pixel] = SIGMA_FrontEnd_PackTranslucency(blocker, visibility);
        }

        // Glass excludes the primary SH lobes, so their factor textures can hold both virtual materials.
        if (validR) dFactor = reflection.materialFactor;
        if (validT) sFactor = transmission.materialFactor;
        DiffuseFactor[pixel] = float4(dFactor, 1);
        SpecularFactor[pixel] = float4(sFactor, 1);

        Reflection[pixel] = RELAX_FrontEnd_PackRadianceAndHitDist(validR ? reflection.color / dFactor : 0, reflection.hitDistance, true);
        ReflectionNormal[pixel] = NRD_FrontEnd_PackNormalAndRoughness(reflection.normal, reflection.roughness, 0);
        ReflectionZ[pixel] = validR ? reflectedZ : -1e6;
        Transmission[pixel] = RELAX_FrontEnd_PackRadianceAndHitDist(validT ? transmission.color / sFactor : 0, transmission.hitDistance, true);
        TransmissionNormal[pixel] = NRD_FrontEnd_PackNormalAndRoughness(transmission.normal, transmission.roughness, 0);
        TransmissionZ[pixel] = validT ? transmittedZ : -1e6;
        TransmissionMotion[pixel] = transmissionMotion;
        float3 direct = deterministic + reflection.deterministic + transmission.deterministic
            + (validR ? 0 : reflection.color) + (validT ? 0 : transmission.color);
        // Keep the current glass sample's luminance separate from emission for the SR resolve.
        float opticalLuma = _NRD_Luminance((validR ? reflection.color : 0) + (validT ? transmission.color : 0));
        Deterministic[pixel] = min(NRD_FP16_MAX, float4(direct, opticalLuma));
    }
    if (writeMotion) Motion[pixel] = motion;
    Noisy[pixel] = float4(min(NRD_FP16_MAX, deterministic + reflection.deterministic + transmission.deterministic
        + d + r + shadow.visible * inverseSpp + reflection.color + transmission.color), 1);
    Depth[pixel] = depth;
    if (NeonPeakEnabled != 0 || SteadyBoardDiffuseLimit > 0)
        NeonPeak[pixel] = float2(max(neonPeak, 0), max(-neonPeak, 0));
    if (writeRayReconstruction || TraceGuideMode == NrdSuperResolutionGuides)
    {
        // SR reprojects the composed glass color. Select one optical path by its
        // Fresnel weight, keeping the actual pane depth for weather and DOF.
        bool useReflection = validR && (!validT || reflectionDominance > 0);
        if (useReflection || validT)
        {
            Plane guide = transmission;
            if (useReflection) guide = reflection;
            depth = DeviceDepth(guide.position);
            motion = useReflection ? reflectionMotion : transmissionMotion;
            if (writeRayReconstruction)
            {
                worldNormal = guide.normal;
                roughness = guide.roughness;
                rawAlbedo = guide.albedo;
                rawSpecular = guide.specularAlbedo;
            }
        }
        ReconstructionDepth[pixel] = depth;
        ReconstructionMotion[pixel] = motion;
    }
    if (writeRayReconstruction)
    {
        Albedo[pixel] = float4(rawAlbedo, 1);
        SpecularAlbedo[pixel] = float4(rawSpecular, 1);
        LinearNormal[pixel] = float4(worldNormal, roughness);
        SpecularDistance[pixel] = sDistance;
    }
}

#if MACHI_INLINE_TRACE
[numthreads(8, 8, 1)]
void ShadeSolid(uint2 pixel : SV_DispatchThreadID) { ShadeScene(pixel, SolidGroup); }
[numthreads(8, 8, 1)]
void ShadeResampled(uint2 pixel : SV_DispatchThreadID) { ShadeScene(pixel, SolidGroup, 0, 1, true); }
// Use linear quads. Four contiguous lanes read the same primary hit and
// bounds, so even at image edges all four participate in the reduction.
[numthreads(64, 1, 1)]
void ShadeOptical(uint2 tile : SV_GroupID, uint index : SV_GroupIndex)
{
    bool parallel = SamplesPerPixel >= 4;
    uint2 pixel = parallel ? tile * 4 + uint2((index >> 2) & 3, index >> 4)
                           : tile * 8 + uint2(index & 7, index >> 3);
    ShadeScene(pixel, OpticalGroup, parallel ? index & 3 : 0, parallel ? 4 : 1);
}
[numthreads(8, 8, 1)]
void ShadeOcean(uint2 pixel : SV_DispatchThreadID) { ShadeScene(pixel, OceanGroup); }
#else
[shader("raygeneration")]
void RayGen() { ShadeScene(DispatchRaysIndex().xy, AllGroups, 0, 1, RestirMode != 0); }
#endif
