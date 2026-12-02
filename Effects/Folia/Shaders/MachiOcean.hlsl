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

float BandLimit(float wavelength, float pitch)
{
    return 1 - smoothstep(.18, .48, pitch / wavelength);
}

float3 Swell(float2 p, float4 band, float pitch)
{
    return band.z * BandLimit(Tau / length(band.xy), pitch)
        * Crest(dot(band.xy, p) + band.w, band.xy);
}

float4 WindSea(float2 p, float2 dir, float wavelength, float amplitude, float seed, float pitch)
{
    float weight = BandLimit(wavelength, pitch);
    float k = Tau / wavelength;
    // Preserve filtered slope energy in the optical roughness. The mean of
    // envelope^2 * crestDerivative^2 over the two phases is about .264.
    float slope = amplitude*SeaState*k;
    float variance = .264*slope*slope*(1 - weight*weight);
    if (weight <= 0) return float4(0,0,0,variance);
    float omega = sqrt(Gravity*k);
    float2 across = float2(-dir.y, dir.x);
    float along = k * dot(p, dir), lateral = k * dot(p, across);
    // Bend finite crests across wind and let packets travel at group velocity.
    float bend, dBend, group, dGroup;
    sincos(.24*lateral + .12*along - .09*omega*Time + seed, bend, dBend);
    sincos(.23*along - .115*omega*Time + .19*lateral + 1.7*seed, group, dGroup);
    float phase = along - omega*Time + seed + .85*bend;
    float2 gradient = k*(dir + .85*dBend*(.24*across + .12*dir));
    float3 wave = Crest(phase, gradient);
    float envelope = .67 + .33*group;
    float3 resolved = amplitude * SeaState * weight * float3(wave.x*envelope,
        wave.yz*envelope + wave.x*(.33*dGroup*k)*(.23*dir + .19*across));
    return float4(resolved,variance);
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

float Wake(float2 p, float pitch)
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
    float aft = max(0,-11.7-p.x);
    if (aft <= 0) return bow + bowFan;
    float gate = smoothstep(0,2.0,aft)*exp(-.034*aft);
    float fans = .20*KelvinBand(aft,beam-1.05,float2(.82,.572),pitch)
        + .105*KelvinBand(aft,beam-.78,float2(.966,.259),pitch);
    // Twin screws shed diverging, travelling packets inside the stern fan.
    float track = (beam - (1.05 + .075*aft)) / (.56 + .085*aft);
    float phase = 2.72*(aft - 1.16*ShipSpeed*Time) + .48*track*track;
    float wash = .145*exp(-track*track)*sin(phase + .53*sin(.53*phase + p.y))
        * BandLimit(Tau/2.72,pitch);
    return bow + bowFan + gate*(fans + wash);
}

[numthreads(64, 1, 1)]
void Displace(uint id : SV_DispatchThreadID)
{
    if (id >= VertexCount) return;
    Vertex v = Vertices[id];
    float2 p = v.positionMaterial.xz;
    float pitch = 64*v.normalU.w;
    float2 sea = p + float2(ShipSpeed*Time, 0);
    float4 wind = WindSea(sea,float2(-.74,-.673),8.1,.145,1.7,pitch)
        + WindSea(sea,float2(-.957,-.290),4.65,.104,4.1,pitch)
        + WindSea(sea,float2(-.57,-.822),2.68,.073,2.2,pitch)
        + WindSea(sea,float2(-.982,.189),1.59,.044,5.3,pitch)
        + WindSea(sea,float2(-.848,-.530),1.04,.029,.52,pitch)
        + WindSea(sea,float2(-.48,-.877),.76,.018,3.2,pitch);
    float3 wave = Swell(p,PrimarySwell,pitch) + Swell(p,SecondarySwell,pitch) + wind.xyz;
    if (p.x < 13.9 && abs(p.y) < 5.4 + .52*(12.75-p.x) && ShipSpeed > 0)
    {
        const float h = .035;
        float wake = Wake(p,pitch);
        float dx = (Wake(p+float2(h,0),pitch) - Wake(p-float2(h,0),pitch))/(2*h);
        float dz = (Wake(p+float2(0,h),pitch) - Wake(p-float2(0,h),pitch))/(2*h);
        wave += saturate(ShipSpeed/3)*float3(wake,dx,dz);
    }
    float3 n = normalize(float3(-wave.y, 1, -wave.z));
    v.v.xyz = FirstFrame ? float3(wave.x,n.xz) : float3(v.positionMaterial.y,v.normalU.xz);
    v.v.w = wind.w;
    v.positionMaterial.y = wave.x;
    v.normalU.xyz = n;
    Vertices[id] = v;
}
