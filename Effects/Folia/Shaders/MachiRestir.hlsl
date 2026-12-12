// ReSTIR DI + diffuse GI. Each pixel samples the reprojected tile or a
// random neighbor in the previous frame. The two frames never alias on write.
// The 48-byte layout is shared with MachiDxrBackend.Resize.
struct RestirRecord
{
    float3 receiver;
    uint normalMaterial; // octahedral normal (16 bits), material + 1 (8), GI age (8)
    uint lightColumn, lightUv;
    float lightWeight;
    float3 bounce;
    uint2 indirect; // RGB16F weighted incident radiance + 16-bit geometric normal
};
RWStructuredBuffer<RestirRecord> RestirHistory : register(u31);

uint PackRestirNormal(float3 n)
{
    n /= dot(abs(n), 1.0.xxx);
    float2 p = n.xy;
    if (n.z < 0) p = (1 - abs(p.yx)) * float2(p.x < 0 ? -1 : 1, p.y < 0 ? -1 : 1);
    uint2 u = (uint2)round(saturate(p * .5 + .5) * 255);
    return u.x | (u.y << 8);
}
float3 UnpackRestirNormal(uint bits)
{
    float2 p = float2(bits & 255, (bits >> 8) & 255) * (2.0 / 255) - 1;
    float3 n = float3(p, 1 - abs(p.x) - abs(p.y));
    float t = saturate(-n.z);
    n.xy += float2(n.x < 0 ? t : -t, n.y < 0 ? t : -t);
    return normalize(n);
}
void InitializeReceiver(Surface s, inout RestirRecord record)
{
    record.receiver = s.p;
    record.normalMaterial = PackRestirNormal(s.n) | ((s.material + 1) << 16);
}

uint ReservoirIndex(uint2 tile, uint frame)
{
    uint2 size = ((uint2)SizeJitter.xy + 1) / 2;
    return tile.x + size.x * (tile.y + (frame & 1) * size.y);
}
void StoreReservoirs(uint2 pixel, RestirRecord record)
{
    // Rotate the writer independently for each tile. Partial boundary tiles
    // still have exactly one writer, even for a one-pixel-wide input.
    uint frame = (uint)SunDirectionFrame.w;
    uint2 tile = pixel / 2;
    uint phase = frame + Hash32Combine(tile.x, tile.y);
    uint2 writer = min(2 * tile + uint2(phase & 1, (phase >> 1) & 1), (uint2)SizeJitter.xy - 1);
    if (all(pixel == writer)) RestirHistory[ReservoirIndex(tile, frame)] = record;
}

bool PreviousReservoir(Surface s, uint3 path, bool spatial, out RestirRecord record)
{
    record = (RestirRecord)0;
    if (RestirMode != 2) return false;
    float4 clip = mul(float4(s.previousP, 1), PreviousViewProjection);
    if (clip.w <= .0001) return false;
    float2 uv = clip.xy / clip.w * float2(.5, -.5) + .5;
    float2 previousPixel = uv * SizeJitter.xy - PreviousRayJitter;
    if (any(previousPixel < 0) || any(previousPixel >= SizeJitter.xy)) return false;
    int2 tile = (int2)previousPixel / 2;
    if (spatial)
    {
        uint r = Hash32Combine(PathSeed(path.xy, 0, 17), path.z);
        int2 step = int2((r & 1) ? 1 : -1, (r & 2) ? 1 : -1);
        if (r & 4) step[(r >> 3) & 1] = 0;
        tile += step;
        if (any(tile < 0) || any(tile * 2 >= (int2)SizeJitter.xy)) return false;
    }
    record = RestirHistory[ReservoirIndex(tile, (uint)SunDirectionFrame.w ^ 1)];
    if (((record.normalMaterial >> 16) & 255) != s.material + 1) return false;
    float3 delta = record.receiver - s.previousP;
    float footprint = max(.001, -SignedViewZ(s.p) * PixelWidthAtUnitDepth * ShadingSize.x / SizeJitter.x);
    return dot(UnpackRestirNormal(record.normalMaterial), s.n) > .96
        && abs(dot(delta, s.face)) < .003 + footprint * .5
        && length(delta) < footprint * (spatial ? 10 : 6);
}

// The target is evaluated in the proposal's unit sample domain, including
// the inverse PDF. Zero-weight trials still count in the reservoir population.
struct Reservoir
{
    float sum, target, count;
};
bool StreamCandidate(inout Reservoir reservoir, float target, float weight, float count, float random)
{
    reservoir.count += count;
    float mass = target * weight * count;
    if (!(mass > 0) || !isfinite(mass)) return false;
    reservoir.sum += mass;
    if (random * reservoir.sum >= mass) return false;
    reservoir.target = target;
    return true;
}
float ReservoirWeight(Reservoir reservoir)
{
    return reservoir.sum / max(reservoir.target * reservoir.count, 1e-20);
}

void ResampleDirect(Surface s, float3 view, uint3 path, bool temporal, float specularRate, inout RestirRecord output,
    out float3 d, out float3 r, out float3 direction)
{
    d = r = direction = 0;
    float distance = 0;
    Reservoir di = (Reservoir)0;
    float3 selected = 0;
    float4 random = float4(0, PathSample(path, 0, 18));
#if MACHI_INLINE_TRACE
    // Each stratum already contains a point on the emitter, so three Sobol
    // dimensions suffice to select the three fresh light candidates.
    float3 columns = PathSample(path, 0, 3);
#endif
    // Retain the original light/BSDF MIS partition. Each proposal already
    // includes its area PDF. Only the selected light needs a shadow ray.
    [loop]
    for (uint i = 0; i < (temporal ? 4 : 2); ++i)
    {
        float3 candidate;
        float weight = 1;
        if (i < 3)
        {
#if MACHI_INLINE_TRACE
            candidate = float3(columns[i], 0, 0);
#else
            candidate = PathSample(path, 0, i == 0 ? 3 : 20 + i);
#endif
        }
        else
        {
            // Store the local RIS estimate before merging the previous frame.
            // This avoids feeding a shared bright emitter back indefinitely.
            output.lightColumn = asuint(selected.x);
            uint2 uv = (uint2)round(saturate(selected.yz) * 65535);
            output.lightUv = uv.x | (uv.y << 16);
            output.lightWeight = ReservoirWeight(di);
            RestirRecord source;
            if (!PreviousReservoir(s, path, PathSample(path, 0, 23).x < .5, source)) break;
            weight = source.lightWeight;
            candidate = float3(asfloat(source.lightColumn),
                float2(source.lightUv & 65535, source.lightUv >> 16) / 65535.0);
        }
        if (weight > 0)
        {
            float3 cd, cr, l;
            float t;
            EvaluateEmitter(s, view, candidate, true, specularRate, true, cd, cr, l, 1, false, t, true, i == 3);
            if (StreamCandidate(di, _NRD_Luminance(cd + cr), weight, 1, random[i]))
            {
                selected = candidate;
                d = cd;
                r = cr;
                direction = l;
                distance = t;
            }
        }
        else di.count += 1;
    }
    float normalization = ReservoirWeight(di);
    if (normalization > 0)
    {
        if (Occluded(Offset(s, direction), direction, distance - Epsilon * 7)) normalization = 0;
    }
    d *= normalization;
    r *= normalization;
}

struct IndirectSample
{
    float3 position, normal, radiance;
    float3 direction, value;
    float distance;
};

// Densities in cosine-sampled direction space change at both ends of
// a reconnection. Convert through area at the cached secondary vertex.
bool Reconnect(Surface s, float3 view, float probability, RestirRecord source, out IndirectSample candidate)
{
    candidate = (IndirectSample)0;
    candidate.position = source.bounce;
    candidate.normal = UnpackRestirNormal(source.indirect.y >> 16);
    float3 oldRay = source.bounce - source.receiver;
    float3 newRay = source.bounce - s.p;
    float oldLength = length(oldRay);
    float newLength = length(newRay);
    if (min(oldLength, newLength) < Epsilon * 8) return false;
    oldRay /= oldLength;
    newRay /= newLength;
    if (dot(oldRay, newRay) < .98) return false;
    float oldCos = dot(UnpackRestirNormal(source.normalMaterial), oldRay);
    float newCos = dot(s.n, newRay);
    float oldExit = dot(candidate.normal, -oldRay);
    float newExit = dot(candidate.normal, -newRay);
    if (min(min(oldCos, newCos), min(oldExit, newExit)) < .02) return false;
    float jacobian = (newCos * newExit * oldLength * oldLength) / (oldCos * oldExit * newLength * newLength);
    if (jacobian < .25 || jacobian > 4) return false;
    float3 diffuse, specular;
    EvaluateBsdf(s, view, newRay, diffuse, specular);
    candidate.radiance = f16tof32(uint3(source.indirect.x, source.indirect.x >> 16, source.indirect.y)) * jacobian;
    candidate.direction = newRay;
    candidate.distance = newLength;
    candidate.value = candidate.radiance * diffuse * (Pi / probability);
    return true;
}

void ResampleIndirect(Surface s, float3 view, uint3 path, float probability, float3 weight,
    float3 firstEmission, float3 connectionNormal, inout RestirRecord output, inout Plane sample, inout float3 direction)
{
    // Sky, first-hit emission and non-reconnectible paths keep their original
    // estimator. They represent a zero trial in the separate indirect integral.
    Reservoir gi = (Reservoir)0;
    IndirectSample selected = (IndirectSample)0;
    if (any(connectionNormal != 0))
    {
        selected.position = sample.position;
        selected.normal = connectionNormal;
        selected.direction = direction;
        selected.distance = sample.hitDistance;
        selected.radiance = sample.color;
        selected.value = sample.color * weight;
        sample.color = firstEmission;
    }
    StreamCandidate(gi, _NRD_Luminance(selected.value), 1, 1, 0);
    bool reused = false;
    float2 random = PathSample(path, 0, 20).xy;
    RestirRecord source;
    uint age = 1;
    if (PreviousReservoir(s, path, random.y < .5, source))
    {
        uint previousAge = source.normalMaterial >> 24;
        // Bound both the age and effective population of correlated samples.
        // A reused path has one third of the confidence of a fresh trace.
        if (previousAge > 0 && previousAge < 5)
        {
            age = previousAge + 1;
            const float confidence = 1.0 / 3;
            IndirectSample candidate;
            if (source.indirect.x == 0 && (source.indirect.y & 65535) == 0)
                gi.count += confidence;
            else if (Reconnect(s, view, probability, source, candidate))
            {
                if (StreamCandidate(gi, _NRD_Luminance(candidate.value), 1, confidence, random.x))
                {
                    selected = candidate;
                    reused = true;
                }
            }
        }
    }
    output.normalMaterial |= age << 24;
    output.bounce = selected.position;
    // Fold the normalized weight into incident radiance, before the receiver
    // BSDF, to allow reuse across different albedos.
    uint3 rgb = f32tof16(clamp(selected.radiance * ReservoirWeight(gi), 0, NRD_FP16_MAX));
    uint normal = PackRestirNormal(gi.sum > 0 ? selected.normal : s.n);
    output.indirect = uint2(rgb.x | (rgb.y << 16), rgb.z | (normal << 16));
    if (gi.sum <= 0) return;
    if (reused)
    {
        float3 origin = Offset(s, selected.direction);
        float3 ray = selected.position - origin;
        float distance = length(ray);
        if (Occluded(origin, ray / distance, distance - Epsilon * 2)) return;
        direction = selected.direction;
        sample.hitDistance = selected.distance;
    }
    sample.color = min(sample.color + selected.value * ReservoirWeight(gi), 320);
}
