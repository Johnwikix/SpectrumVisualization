// Displace the water in ship coordinates before refitting its acceleration structure.
struct Vertex { float4 positionMaterial, color, normalU, v; };
RWStructuredBuffer<Vertex> Vertices : register(u0);
cbuffer Sea : register(b0)
{
    uint VertexCount;
    float Time, ShipSpeed, SeaState;
    float4 PrimarySwell, SecondarySwell;
    uint FirstFrame;
    float Gravity;
}

static const float Tau = 6.2831853;

// Return height and its two spatial derivatives. The second harmonic narrows
// the crests and broadens the troughs of each gravity wave.
float3 Crest(float phase, float2 gradient)
{
    float s, c;
    sincos(phase, s, c);
    return float3(s + .22*s*s - .11, c*(1 + .44*s)*gradient);
}

float BandLimit(float period, float spacing)
{
    return 1 - smoothstep(.18, .48, spacing / period);
}

struct Packet
{
    float2 value;
    float2 phaseGradient;
    float2 envelopeGradient;
};

float2 PacketCorner(int2 cell, uint seed)
{
    uint hash = asuint(cell.x)*0x9e3779b9u + asuint(cell.y)*0x85ebca6bu + seed*0xc2b2ae35u;
    hash = (hash ^ (hash >> 16))*0x7feb352du;
    hash = (hash ^ (hash >> 15))*0x846ca68bu;
    hash ^= hash >> 16;
    return float2(hash >> 16, hash & 0xffffu)*(2.0/65535.0) - 1;
}

Packet MovingPacket(float2 sea, float2 dir, float k, float omega, uint seed)
{
    // Local variations in phase and amplitude travel with the group, which
    // moves at half the crest speed in deep water.
    float2 across = float2(-dir.y, dir.x);
    float2 alongAxis = (dir + .23*across)*(k/Tau*.48);
    float2 crossAxis = (across - .17*dir)*(k/Tau*.88);
    float2 groupPosition = sea - (.5*omega*Time/k)*dir;
    float2 uv = float2(dot(groupPosition, alongAxis), dot(groupPosition, crossAxis));
    int2 cell = int2(floor(uv));
    float2 f = uv - cell;
    // Quintic interpolation keeps wave slopes continuous across packet cells.
    float2 blend = f*f*f*(10 + f*(-15 + 6*f));
    float2 slope = 30*f*f*(f-1)*(f-1);
    float2 a = PacketCorner(cell, seed);
    float2 b = PacketCorner(cell + int2(1,0), seed);
    float2 c = PacketCorner(cell + int2(0,1), seed);
    float2 d = PacketCorner(cell + 1, seed);
    float2 bottom = lerp(a, b, blend.x);
    float2 top = lerp(c, d, blend.x);
    float2 dx = lerp(b-a, d-c, blend.y)*slope.x;
    float2 dy = (top-bottom)*slope.y;
    Packet packet;
    packet.value = lerp(bottom, top, blend.y);
    packet.phaseGradient = dx.x*alongAxis + dy.x*crossAxis;
    packet.envelopeGradient = dx.y*alongAxis + dy.y*crossAxis;
    return packet;
}

float3 PacketCrest(float phase, float2 k, Packet packet, float phaseSpread, float envelopeBase,
    float envelopeSpread, float3 offshore)
{
    float3 wave = Crest(phase + phaseSpread*offshore.x*packet.value.x,
        k + phaseSpread*(offshore.x*packet.phaseGradient + packet.value.x*offshore.yz));
    float envelope = envelopeBase + envelopeSpread*offshore.x*packet.value.y;
    float2 envelopeSlope = envelopeSpread*(offshore.x*packet.envelopeGradient + packet.value.y*offshore.yz);
    return float3(wave.x*envelope, wave.yz*envelope + wave.x*envelopeSlope);
}

float3 Swell(float2 p, float2 sea, float4 band, float pitch, float3 offshore, uint seed)
{
    float k = length(band.xy);
    float wavelength = Tau/k;
    float weight = BandLimit(wavelength*(1-.12*offshore.x), pitch)*band.z;
    float phase = dot(band.xy, p) + band.w;
    // The CPU fits the hull to these exact two swell bands. Preserve the
    // modeled waterline and add directional spread only outside the hull area.
    if (offshore.x <= 0) return weight*Crest(phase, band.xy);
    Packet packet = MovingPacket(sea, band.xy/k, k, sqrt(Gravity*k), seed);
    return weight*PacketCrest(phase, band.xy, packet, 4.2, 1, .22, offshore);
}

float4 WindSea(float2 sea, float2 dir, float wavelength, float amplitude, float phaseOffset, uint seed, float pitch)
{
    const float phaseSpread = 3.6;
    float weight = BandLimit(.86*wavelength, pitch);
    float k = Tau / wavelength;
    float slope = amplitude*SeaState*k;
    float slopeVariance = .29*slope*slope;
    if (weight <= 0) return float4(0,0,0,slopeVariance);
    float omega = sqrt(Gravity*k);
    float2 waveVector = k*dir;
    float phase = dot(sea, waveVector) - omega*Time + phaseOffset;
    Packet packet = MovingPacket(sea, dir, k, omega, seed);
    float3 wave = amplitude*SeaState*weight
        * PacketCrest(phase, waveVector, packet, phaseSpread, .68, .28, float3(1,0,0));
    // Packet modulation can compress a crest below the mesh's sampling limit.
    // Keep the displacement and shade the unresolved slope through water roughness.
    float phaseStep = pitch*length(waveVector + phaseSpread*packet.phaseGradient);
    float normalWeight = min(weight, BandLimit(Tau, phaseStep));
    wave.yz *= normalWeight/weight;
    return float4(wave, slopeVariance*(1 - normalWeight*normalWeight));
}

float KelvinBand(float aft, float beam, float2 direction, float pitch)
{
    // For a steady source, omega = U*k.x. The group velocity relative to
    // the hull places the envelope on the Kelvin fan behind the source.
    float k = Gravity / max(.01, ShipSpeed*ShipSpeed*direction.x*direction.x);
    float raySlope = direction.x*direction.y / (1 + direction.y*direction.y);
    float across = (beam - raySlope*aft) / (1.05 + .060*aft);
    return BandLimit(Tau/k, pitch) * exp(-across*across)
        * cos(k*(beam*direction.y - aft*direction.x));
}

// Displacement and foam coverage share the same wave packets.
float2 Wake(float2 p, float pitch)
{
    float behindBow = 12.75 - p.x;
    float beam = abs(p.y);
    if (behindBow <= -1 || beam > 5 + .52*behindBow) return 0;
    float a = max(0, behindBow);
    // A crest wraps the fine entry and separates from each shoulder.
    float shoulder = beam - (.34 + 1.70*(1-exp(-.31*a)) + .24*a);
    float width = .42 + .036*a;
    float u = shoulder/width;
    float bow = .40*(1-1.6*u*u)*exp(-u*u - .081*a)*smoothstep(-1,.7,behindBow)
        * BandLimit(2.8*width,pitch);
    float bowFan = .16*KelvinBand(a,beam-.40,float2(.69,.724),pitch)
        * smoothstep(.5,4,a)*exp(-.036*a);
    float foam = saturate(2.4 * bow + 1.35 * bowFan);
    float aft = max(0,-11.7-p.x);
    if (aft <= 0) return float2(bow + bowFan, foam);
    float gate = smoothstep(0,2.0,aft)*exp(-.034*aft);
    float fans = .20*KelvinBand(aft,beam-1.05,float2(.82,.572),pitch)
        + .105*KelvinBand(aft,beam-.78,float2(.966,.259),pitch);
    // Twin screws shed diverging, travelling packets inside the stern fan.
    float track = (beam - (1.05 + .075*aft)) / (.56 + .085*aft);
    float phase = 2.72*(aft - 1.16*ShipSpeed*Time) + .48*track*track;
    float envelope = exp(-track*track);
    float wash = .145*envelope*sin(phase + .53*sin(.53*phase + p.y))
        * BandLimit(Tau/2.72,pitch);
    foam += gate * (.46 * envelope + 1.3 * max(0, fans) + 1.5 * wash);
    return float2(bow + bowFan + gate*(fans + wash), foam);
}

[numthreads(64, 1, 1)]
void Displace(uint id : SV_DispatchThreadID)
{
    if (id >= VertexCount) return;
    Vertex v = Vertices[id];
    float2 p = v.positionMaterial.xz;
    float pitch = 64*v.normalU.w;
    float2 sea = p + float2(ShipSpeed*Time, 0);
    float4 wind = WindSea(sea,float2(-.74,-.673),8.1,.145,1.7,1,pitch)
        + WindSea(sea,float2(-.957,-.290),4.65,.104,4.1,2,pitch)
        + WindSea(sea,float2(-.57,-.822),2.68,.073,2.2,3,pitch)
        + WindSea(sea,float2(-.982,.189),1.59,.044,5.3,4,pitch)
        + WindSea(sea,float2(-.848,-.530),1.04,.029,.52,5,pitch)
        + WindSea(sea,float2(-.48,-.877),.76,.018,3.2,6,pitch);
    float radius = length(p);
    float edge = saturate((radius - 14)/24);
    // Carry the blend and its spatial gradient into the swell normal.
    float3 offshore = float3(edge*edge*(3-2*edge), (6.0/24.0)*edge*(1-edge)*p/max(1,radius));
    float3 wave = Swell(p,sea,PrimarySwell,pitch,offshore,7) + Swell(p,sea,SecondarySwell,pitch,offshore,8) + wind.xyz;
    // Reuse the displaced crest and propeller envelopes. Color alpha is free
    // on the ocean mesh, so the ray passes only need to interpolate coverage.
    v.color.w = 0;
    if (p.x < 13.9 && abs(p.y) < 5.4 + .52*(12.75-p.x) && ShipSpeed > 0)
    {
        const float h = .035;
        float2 wake = Wake(p,pitch);
        float dx = (Wake(p+float2(h,0),pitch).x - Wake(p-float2(h,0),pitch).x)/(2*h);
        float dz = (Wake(p+float2(0,h),pitch).x - Wake(p-float2(0,h),pitch).x)/(2*h);
        float strength = saturate(ShipSpeed/3);
        v.color.w = saturate(wake.y * (.72 + 2.5 * wind.x)) * strength;
        wave += strength*float3(wake.x,dx,dz);
    }
    // Finish the fixed mesh on the same curved surface the distant rays see.
    // Include the blend gradient so the reflected normal follows the joined surface.
    float blend = OceanDistanceBlend(radius);
    float longHeight = OceanCurvedHeight(p);
    float x = saturate((radius - OceanDetailStart) / (OceanDetailEnd - OceanDetailStart));
    float2 gradient = (6*x*(1-x) / (OceanDetailEnd - OceanDetailStart)) * p/max(1,radius);
    wave.yz = lerp(wave.yz, -OceanCurvature*p, blend) + (longHeight-wave.x)*gradient;
    wave.x = lerp(wave.x, longHeight, blend);
    float3 n = normalize(float3(-wave.y, 1, -wave.z));
    v.v.xyz = FirstFrame ? float3(wave.x,n.xz) : float3(v.positionMaterial.y,v.normalU.xz);
    // Broadening the lobe preserves unresolved wind energy as the mesh flattens.
    v.v.w = lerp(OceanWindSlopeVariance(SeaState), wind.w, (1 - blend) * (1 - blend));
    v.positionMaterial.y = wave.x;
    v.normalU.xyz = n;
    Vertices[id] = v;
}
