// Perspective atmosphere, steam, lens and weather in the Machi post passes.
struct SteamEmitter {
    float4 PositionHeight;
    float4 Profile; // base radius, tip radius, extinction per metre, weather response
    float4 Flow; // horizontal drift, turbulence, sunlight visibility
    float4 LightPosition, LightRadiance;
};
struct BoardFace {
    float4 Plane, U, V;
};
cbuffer MachiPost : register(b1) {
    row_major float4x4 Camera, RayBasis;
    float4 HorizonMist, Weather;
    float4 Scene; // Vertical view tangent, weather time, lightning, HDR neon coverage enabled.
    float3 SkyTop;
    float FocusDistance;
    float4 Precipitation, RoofY, Roofs[4], Glints[3], Drips[192];
    float2 DepthUvOffset;
    float ChromaticAberrationEnabled, DepthOfFieldEnabled;
    SteamEmitter Steam[2];
    float3 SteamAmbient;
    float ShipSpeed;
    float4 SteamSunDirection, SteamSunRadiance;
    row_major float4x4 HullToWorld;
    float4 SteamMoonDirection, SteamMoonRadiance;
    float4 BoardLighting; // white radiance, diffuse limit, face count
    BoardFace BoardFaces[3];
};
float Noise2(float2 p) {
    float2 cell=floor(p), t=frac(p);
    t=t*t*(3-2*t);
    return lerp(lerp(Hash(cell), Hash(cell+float2(1,0)),t.x),
                lerp(Hash(cell+float2(0,1)),Hash(cell+1),t.x), t.y);
}
float Fbm(float2 p) {
    return .56*Noise2(p)+.28*Noise2(p*2.07+4.3)+.16*Noise2(p*4.13-1.8);
}
float SampleDeviceDepth(float2 uv) {
    return BackgroundHistoryTexture.SampleLevel(LinearClamp,uv+DepthUvOffset,0).x;
}
float ViewDistance(float depth) {
    // Perspective device Z is -projection.M33 + projection.M43 / view distance.
    return RayBasis[1].w / (depth + RayBasis[0].w);
}
float3 CameraRay(float2 uv) {
    float2 ndc=uv*float2(2,-2)+float2(-1,1);
    return mul(float3(ndc,1),(float3x3)RayBasis);
}
float SurfaceDepth(float2 position) {
    uint width,height;
    BackgroundHistoryTexture.GetDimensions(width,height);
    uint2 size=uint2(width,height);
    int2 texel=int2(floor((position/Screen.xy+DepthUvOffset)*size));
    return BackgroundHistoryTexture.Load(int3(clamp(texel,0,int2(size)-1),0)).x;
}
float3 SkyAtmosphere(float3 rgb,float2 uv) {
    // DXR supplies the sky gradient and the finite solar and lunar disks.
    float2 p=float2(uv.x*Screen.x/Screen.y,1-uv.y)*2.4+float2(Scene.y*.012,0);
    float overcast=max(Weather.x,max(Weather.y,Weather.z));
    float cloud=smoothstep(lerp(.62,.38,overcast),.85,Fbm(p))*smoothstep(0,.55,1-uv.y)*(.35+.65*overcast);
    float wisp=smoothstep(.55,.9,Fbm(p*2.3+float2(Scene.y*.02,3.1)))*(.5+.5*overcast);
    rgb+=HorizonMist.rgb*(cloud*.55+wisp*.18)+float3(.58,.69,1)*Scene.z*(.18+1.1*cloud+.4*wisp);
    return lerp(rgb,HorizonMist.rgb,Weather.z*.7);
}
float CloudHash(uint2 cell) {
    uint bits = cell.x * 0x6d2b79f5u + cell.y * 0x9e3779b9u;
    bits ^= bits >> 16;
    bits *= 0x7feb352du;
    bits ^= bits >> 15;
    return (bits >> 8) * (1.0 / 16777216.0);
}
float CloudNoise(float2 p, uint mask) {
    uint2 cell = (uint2)(int2)floor(p);
    float2 t = frac(p);
    t = t * t * (3 - 2 * t);
    return lerp(lerp(CloudHash(cell & mask), CloudHash((cell + uint2(1,0)) & mask), t.x),
                lerp(CloudHash((cell + uint2(0,1)) & mask), CloudHash((cell + 1) & mask), t.x), t.y);
}
float3 CruiseSkyAtmosphere(float3 eye, float3 direction) {
    float haze = smoothstep(.08,.42,Weather.z);
    float daylight = Weather.w;
    float3 horizon = HorizonMist.rgb;
    float3 sky = MachiSkyGradient(direction, horizon, SkyTop);

    // Use an angular footprint for the small sun and moon disks at the output resolution.
    float halfPixel = Scene.x / Screen.y;
    float nearEdge = max(0, MachiCelestialRadius - halfPixel);
    float farEdge = MachiCelestialRadius + halfPixel;
    float2 cosineDistance = 1 - float2(dot(direction, SteamSunDirection.xyz), dot(direction, SteamMoonDirection.xyz));
    float2 disk = 1 - smoothstep(.5 * nearEdge * nearEdge, .5 * farEdge * farEdge, cosineDistance);
    sky += MachiVisibleCelestialDisks(SteamSunRadiance.rgb,SteamMoonRadiance.rgb,disk);

    float cloud = 0;
    float cloudHeight = smoothstep(0,.125,direction.y);
    [branch] if (cloudHeight > 0) {
        // A distant layer in world directions. The bounded denominator limits
        // the grazing-angle footprint and avoids an azimuth seam.
        float2 p = direction.xz * float2(2.15,3.8) / (.24 + .76 * direction.y);
        p += eye.xz * .001 + float2(Scene.y * (64.0 / 3600.0),11);
        // Every octave repeats after the same 64-cell wind cycle.
        float density = .60 * CloudNoise(p,63)
                      + .28 * CloudNoise(p * 2 + float2(3.4,7.7),127)
                      + .12 * CloudNoise(p * 4 + float2(9.2,4.6),255);
        float overcast = max(max(Weather.x,Weather.y * .78),haze);
        float edge = lerp(.50,.34,overcast);
        float body = smoothstep(edge,edge + .22,density);
        cloud = body * cloudHeight * lerp(.75,.95,overcast);
        float lit = smoothstep(edge + .04,edge + .25,density);
        float3 nightCloud = horizon * lerp(.42,1.12,lit);
        float3 dayCloud = lerp(horizon * .55, horizon * .98 + .18,lit);
        float3 silver = SteamSunRadiance.rgb * pow(saturate(dot(direction, SteamSunDirection.xyz)), 10)
            + SteamMoonRadiance.rgb * pow(saturate(dot(direction, SteamMoonDirection.xyz)), 10);
        float3 radiance = lerp(nightCloud,dayCloud,daylight) + silver * (.018 * lit);
        sky = lerp(sky,radiance,cloud);
    }

    float stars = (1 - max(max(Weather.x,Weather.y),haze)) * (1 - smoothstep(.05,.35,daylight)) * (1 - cloud);
    [branch] if (stars > .001 && direction.y > .08) {
        float2 grid = direction.xz * 221;
        float2 cell = floor(grid);
        float seed = Hash(cell);
        float2 starAt = .25 + .5 * float2(Hash(cell + 3.7),Hash(cell + 9.1));
        float star = step(.992,seed) * (1 - smoothstep(0,.21,length(frac(grid) - starAt)));
        sky += float3(.85,.9,1) * star * stars * smoothstep(.08,.32,direction.y) * .7;
    }

    float3 mist = horizon * (1.35 - .4 * daylight);
    sky = lerp(sky,mist,haze * lerp(1,.50,smoothstep(0,.30,direction.y)));
    return sky + float3(.58,.69,1) * Scene.z * (.18 + 1.1 * cloud);
}
float4 AtmospherePS(float4 pos:SV_Position,float2 uv:TEXCOORD0):SV_Target {
    float depth=SampleDeviceDepth(uv);
    float3 eye=RayBasis[3].xyz, ray=CameraRay(uv);
    bool isCruise=SteamSunRadiance.w>.5;
    float3 direction=0;
    if (isCruise) {
        direction=normalize(ray);
        float horizonMargin=OceanHorizonMargin(eye,direction);
        float horizonWidth=max(1e-6,fwidth(horizonMargin));
        // Where the pixel spans the tangent, retain the coverage from jittered rays.
        [branch] if (depth>=1 && (horizonMargin<=-.5*horizonWidth || eye.y<=0))
            return float4(CruiseSkyAtmosphere(eye,direction),1);
    }
    float3 background=BackdropTexture.SampleLevel(LinearClamp,uv,0).rgb;
    if (depth>=1) {
        if (!isCruise) return float4(SkyAtmosphere(background,uv),1);
        float3 horizon=OceanAirRadiance(HorizonMist.rgb,Weather.z,Weather.w);
        return float4(background+horizon-HorizonMist.rgb,1);
    }

    float distance=ViewDistance(depth);
    float3 world=eye+ray*distance;

    float fogDistance=distance;
    float3 fogPoint=world;
    float seaMistFootprint=0;
    if (isCruise && (Weather.x>0 || Weather.z>.08)) {
        // Distant water stores a depth just below the far plane for reconstruction.
        // Rain has its own near-surface extinction even when the haze setting is zero.
        float proxyWeight=smoothstep(.96,.99,distance/ViewDistance(1));
        float nearWaterWeight=(1-smoothstep(.65,1.65,world.y))*smoothstep(.08,.34,Weather.z)*step(1.65,eye.y);
        float seaLevelWeight=max(proxyWeight,nearWaterWeight);
        float oceanDistance;
        if (seaLevelWeight>0 && IntersectDistantOcean(eye,direction,oceanDistance)) {
            float rayLength=length(ray);
            fogDistance=lerp(distance,oceanDistance/rayLength,seaLevelWeight);
            fogPoint=eye+ray*fogDistance;
            // Adjacent rays separate rapidly at grazing angles. Average mist
            // noise once that footprint spans multiple noise cells.
            float3 meanNormal=normalize(float3(OceanCurvature*fogPoint.x,1,OceanCurvature*fogPoint.z));
            seaMistFootprint=seaLevelWeight*oceanDistance*(2*Scene.x/Screen.y)/max(.0001,dot(meanNormal,-direction));
        }
    }
    float2 wind=float2(.04,.024)*Scene.y;
    float lowNoise=1-smoothstep(.25,1,seaMistFootprint*.32);
    float highNoise=1-smoothstep(.25,1,seaMistFootprint*.9);
    float drift=.5;
    if (lowNoise>0) drift+=.65*lowNoise*(Fbm(fogPoint.xz*.32+wind)-.5);
    if (highNoise>0) drift+=.35*highNoise*(Fbm(fogPoint.xz*.9-wind*1.7)-.5);
    float h=max(fogPoint.y-(isCruise?OceanCurvedHeight(fogPoint.xz):0),0);
    float3 mist=isCruise ? OceanAirRadiance(HorizonMist.rgb,Weather.z,Weather.w) : HorizonMist.rgb*(1.35-.4*Weather.w);
    float weatherFog=isCruise?saturate((Weather.z-.28)*2.5):1;
    float groundFog=saturate((.65*Weather.z+.025*Weather.x)*exp(-h/.55)*(.35+.9*drift));
    if (isCruise) {
        // Integrate the exponential height profile along the fog ray.
        float eyeHeight=max(eye.y-OceanCurvedHeight(eye.xz),0), scaleHeight=2.8;
        float altitude=(eyeHeight-h)/scaleHeight;
        float meanDensity=abs(altitude)<.01 ? exp(-.5*(eyeHeight+h)/scaleHeight)
            : (exp(-h/scaleHeight)-exp(-eyeHeight/scaleHeight))/altitude;
        float extinction=(.18*weatherFog+.008*Weather.x)*(.65+.55*drift);
        groundFog=1-exp(-extinction*meanDensity*length(fogPoint-eye));
    }
    float offset=fogDistance-FocusDistance;
    float farRange=isCruise
        ? lerp(smoothstep(18,155,offset),smoothstep(-10,10,offset),weatherFog)
        : (.3+.7*smoothstep(-10,10,offset));
    float distanceFog=Weather.z*farRange;
    float3 rgb=lerp(lerp(background,mist,groundFog),mist,distanceFog);
    rgb*=1+.18*Scene.z;
    float layerAlpha=1;
    [branch] if (Scene.w>.5 || NativeLyric.y>0) {
        float transmittance=(1-groundFog)*(1-distanceFog);
        float2 lighting=PreviousStageTexture.SampleLevel(LinearClamp,uv+DepthUvOffset,0).xy;
        // Steam blends both values towards one. Below one is fixture peak coverage.
        // Above one carries the fog transmittance for the board's deferred light.
        if (lighting.x>0)
            layerAlpha-=lighting.x*smoothstep(.15,.70,transmittance);
        else if (NativeLyric.y>0 && lighting.y>0)
            layerAlpha+=transmittance*(1+.18*Scene.z);
    }
    return float4(rgb,layerAlpha);
}
// Keep the foreground and backdrop apertures continuous as tilt crosses the focus plane.
float2 BlurRadii(float2 uv) {
    float distance=ViewDistance(SampleDeviceDepth(uv));
    float offset=distance-FocusDistance;
    if (SteamSunRadiance.w>.5) {
        // Defocus scales with the change in inverse distance on the wide ocean set.
        float defocus=sign(offset)*smoothstep(.35,.95,abs(offset)/max(.01,distance));
        return float2(max(defocus,0),max(-defocus,0))*(.006*Screen.y);
    }
    float depth=sign(offset)*smoothstep(3.4,10.9,abs(offset));
    float tilt=.3*smoothstep(.2,.55,abs(uv.y-.5));
    return float2(max(depth,tilt*(1-saturate(-depth))),max(-depth,0))*(.006*Screen.y);
}
float3 BoardRadiance(float2 uv) {
    float diffuser=PreviousStageTexture.SampleLevel(LinearClamp,uv+DepthUvOffset,0).y;
    if (diffuser<=0) return 0;
    float3 eye=RayBasis[3].xyz;
    float3 ray=CameraRay(uv);
    float sceneDistance=ViewDistance(SampleDeviceDepth(uv));
    float tolerance=max(.035,.004*sceneDistance);
    float4 ink=0;
    [loop] for (uint i=0;i<(uint)BoardLighting.z;i++) {
        BoardFace face=BoardFaces[i];
        float denominator=dot(ray,face.Plane.xyz);
        if (denominator>=-1e-5) continue;
        float distance=-dot(float4(eye,1),face.Plane)/denominator;
        // Use trace depth to reject an occluding object and the exact face UV to keep
        // thin strokes and their counters independent of the reconstruction scale.
        if (distance<=0 || abs(sceneDistance-distance)>tolerance) continue;
        float4 worldPosition=float4(eye+ray*distance,1);
        float2 boardUV=float2(dot(worldPosition,face.U),dot(worldPosition,face.V));
        if (any(boardUV<0) || boardUV.x>1 || boardUV.y>320.0/560) continue;
        ink=ModeAtlasTexture.SampleLevel(LinearClamp,boardUV,0);
        break;
    }
    float3 lit=ink.rgb*BoardLighting.x;
    float high=max(lit.r,max(lit.g,lit.b));
    float fraction=1-min(1,BoardLighting.y/max(high,1e-6));
    return lit*(fraction*diffuser*smoothstep(.16,.80,ink.a));
}
float4 LensPS(float4 pos:SV_Position,float2 uv:TEXCOORD0):SV_Target {
    float2 centered=uv-.5;
    float4 atmosphere=LayerTexture.SampleLevel(LinearClamp,uv,0);
    float3 color=atmosphere.rgb;
    float neonPeak=saturate(1-atmosphere.a);
    float boardVisibility=max(0,atmosphere.a-1);
    [branch] if (ChromaticAberrationEnabled>.5) {
        float2 shift=centered*dot(centered,centered)*.003;
        color.r=LayerTexture.SampleLevel(LinearClamp,uv+shift,0).r;
        color.b=LayerTexture.SampleLevel(LinearClamp,uv-shift,0).b;
    }
    [branch] if (DepthOfFieldEnabled>.5) {
        float radius=.006*Screen.y;
        float2 mid=BlurRadii(uv);
        float coreFocus=1-.65*saturate(max(mid.x,mid.y));
        neonPeak*=coreFocus;
        boardVisibility*=coreFocus;
        float2 dir=float2(1,0);
        // The center anchors a barely defocused edge. Opposite taps enter the aperture
        // together so changing focus cannot translate a straight pole sideways.
        float4 nearSum=0,farSum=float4(color,1);
        [unroll] for(int i=0;i<8;i++) {
            float ring=(i+.5)/8;
            float r=ring*radius;
            float area=2*ring;
            float2 delta=dir*r/Screen.xy;
            dir=float2(-.73736888*dir.x-.67549029*dir.y,.67549029*dir.x-.73736888*dir.y);
            float2 plus=BlurRadii(uv+delta),minus=BlurRadii(uv-delta);
            float4 a=float4(LayerTexture.SampleLevel(LinearClamp,uv+delta,0).rgb,1);
            float4 b=float4(LayerTexture.SampleLevel(LinearClamp,uv-delta,0).rgb,1);
            float farRadius=min(mid.x,min(plus.x,minus.x));
            farSum+=(a+b)*(area*saturate((farRadius-r+1.2)/1.2));
            float2 nearRadius=float2(plus.y,minus.y);
            float2 weight=saturate((nearRadius-r+1.2)/1.2)*smoothstep(0,1,nearRadius);
            // Within a foreground surface preserve its centroid. At a silhouette
            // the near tap alone can still spread over the background.
            float inside=smoothstep(0,1,min(mid.y,min(plus.y,minus.y)));
            weight=lerp(weight,min(weight.x,weight.y),inside);
            nearSum+=area*(a*weight.x+b*weight.y);
        }
        color=lerp(color,farSum.rgb/farSum.a,saturate(mid.x));
        color=lerp(color,nearSum.rgb/max(nearSum.a,.0001),saturate(nearSum.a*3.14159/16));
    }
    [branch] if (boardVisibility>0)
        color+=BoardRadiance(uv)*boardVisibility;
    float2 v=centered*float2(Screen.x/Screen.y,1);
    float sky=SampleDeviceDepth(uv)>=1;
    float stars=(1-Weather.w)*(1-max(Weather.x,max(Weather.y,saturate(Weather.z/.42))))*(1-smoothstep(.05,.35,Weather.w));
    if (stars>.001 && sky && SteamSunRadiance.w<=.5) {
        float2 grid=float2(uv.x*Screen.x/Screen.y,1-uv.y)*140;
        float2 cell=floor(grid);
        float seed=Hash(cell);
        float2 starAt=.2+.6*float2(Hash(cell+3.7),Hash(cell+9.1));
        float star=step(.984,seed)*(1-smoothstep(0,.24,length(frac(grid)-starAt)))*(.55+.45*sin(Scene.y*(.8+seed*3)+seed*60));
        color+=float3(.85,.9,1)*star*stars*1.3*smoothstep(.1,.55,1-uv.y);
    }
    color*=1-.18*smoothstep(.35,1.15,length(v)*1.15);
    // Expose for the street after dusk. Keep the toe linear so low-reflectance
    // asphalt and dark lacquer retain detail under indirect illumination.
    color=max(color,0)*lerp(1.65,1,Weather.w);
    return float4(color,1-neonPeak);
}

float4 MachiSdrOutputPS(float4 pos:SV_Position,float2 uv:TEXCOORD0):SV_Target {
    // Apply the SDR shoulder to the composited scene. Subtitles are drawn at display white afterwards.
    float3 color=max(BackdropTexture.SampleLevel(LinearClamp,uv,0).rgb,0);
    float peak=max(color.r,max(color.g,color.b));
    const float shoulder=.76;
    if(peak>shoulder) {
        const float range=1-shoulder;
        float mapped=1-range*range/(peak-shoulder+range);
        color=lerp(color*(mapped/peak),mapped,1-1/(1+.15*(peak-mapped)));
    }
    return float4(color,1);
}
// Roof bounds and downspout cycles are baked from the corresponding upstream set.
float GroundHeight(float2 xz) {
    float y=Precipitation.x;
    [unroll] for(int i=0;i<4;++i) {
        float4 r=Roofs[i];
        if(i<Precipitation.w && all(xz>r.xy) && all(xz<r.zw)) y=max(y,RoofY[i]);
    }
    return y;
}
struct Particle {float4 pos:SV_Position;float2 uv:TEXCOORD0;nointerpolation uint kind:TEXCOORD1;float strength:TEXCOORD2;float glint:TEXCOORD3;};
// Paired with the instance count in RayscapeGpuEffect.RecordMachiWeather.
static const uint RainParticles = 3072, SnowParticles = 6144, DripStart = RainParticles + SnowParticles;
cbuffer WeatherDraw : register(b2) { uint FirstSkippedParticle; };
float2 ApparentWind() {
    // The layout gives wind slant at the nominal rain terminal speed.
    // In the camera's translating frame every airborne particle loses the ship velocity.
    return 11*Precipitation.yz - float2(ShipSpeed,0);
}
float3 HullSpace(float3 world) {
    return mul((float3x3)HullToWorld, world-HullToWorld[3].xyz);
}
float3 WeatherPosition(float3 seed, float3 motion, out float opacity) {
    const float centerDepth = 8;
    // Lens parameters keep the wrap periods independent of camera rotation.
    float diagonalSlope = length(Scene.x * float2(Screen.z / Screen.w, 1));
    float depthRadius = clamp(10 * diagonalSlope, 1.5, 4);
    float farDepth = centerDepth + depthRadius;
    // Enclose the foreground frustum at any camera orientation, with room for the edge fade.
    // The camera's right vector is horizontal, so the horizontal FOV contributes no height.
    float horizontalRadius = length(float2(farDepth * diagonalSlope, depthRadius));
    float verticalRadius = length(float2(farDepth * Scene.x, depthRadius));
    float3 halfSize = float3(horizontalRadius, verticalRadius, horizontalRadius) + .7;
    float3 center = RayBasis[3].xyz + RayBasis[2].xyz * centerDepth;
    float3 period = 2 * halfSize;
    // The camera selects a repeat of each world-space trajectory as the volume moves.
    float3 local = (frac(seed + (motion - center) / period + .5) - .5) * period;
    float3 margin = halfSize - abs(local);
    opacity = smoothstep(0, .65, min(margin.x, min(margin.y, margin.z)));
    return center + local;
}
Particle WeatherVS(uint vertex:SV_VertexID,uint id:SV_InstanceID) {
    // Keep the original particle seeds and drip indices when either layer is absent.
    if (id >= FirstSkippedParticle) id += FirstSkippedParticle == 0 ? RainParticles : SnowParticles;
    Particle o=(Particle)0;
    float2 q=float2(vertex<2,vertex&1);
    o.uv=q;
    if (id>=DripStart) {
        uint drip=(id-DripStart)*2;
        float4 d=Drips[drip], timing=Drips[drip+1];
        float t=fmod(Scene.y+timing.y*timing.x,timing.x);
        float falling=sqrt(2*max(0,d.z-d.w)/9.8);
        float3 p=float3(d.x,d.z-.5*9.8*t*t,d.y);
        if (SteamSunRadiance.w>.5) {
            p=mul(float4(p,1),HullToWorld).xyz;
            // A drop leaving the scupper initially shares the ship's velocity.
            const float dragTime=.32;
            p.xz+=ApparentWind()*(t-dragTime*(1-exp(-t/dragTime)));
        }
        p.xz+=(q-.5)*.025;
        p.y+=(q.y-.5)*(.03+.05*t/max(falling,.001));
        o.kind=2;
        o.strength=t<falling ? Weather.x : 0;
        o.pos=mul(float4(p,1),Camera);
        return o;
    }
    bool snow=id>=RainParticles;
    bool cruise=SteamSunRadiance.w>.5;
    float seed=Hash(float2(id,41)), phase=Hash(float2(id,27));
    float speed=snow?.75+.45*seed:11*(.85+.3*seed);
    float2 velocity=cruise ? ApparentWind() : speed*Precipitation.yz*(snow?.6:1);
    float3 motion=float3(velocity.x,-speed,velocity.y)*Scene.y;
    if(snow) {
        float2 sway=Scene.y*float2(1.1,2.3)+float2(phase*40,seed*23);
        motion.xz+=float2(1,.6)*dot(float2(.22,.08),sin(sway));
        velocity+=float2(1,.6)*dot(float2(.242,.184),cos(sway));
    }
    float opacity;
    float3 head=WeatherPosition(float3(Hash(float2(id,3)),phase,Hash(float2(id,8))),motion,opacity);
    float4 clipPos=mul(float4(head,1),Camera);
    // Allow for the projected quad beyond the viewport before rejecting off-screen particles.
    float padding=snow ? 4 : .07*Screen.y+1;
    [branch] if (clipPos.w<=2.5 || any((abs(clipPos.xy)-clipPos.w)*Screen.xy > 2*padding*clipPos.w)) return o;
    opacity*=smoothstep(2.5,4,clipPos.w);

    float3 lightingPosition=head;
    float clearance;
    if (cruise) {
        lightingPosition=HullSpace(head);
        float roof=GroundHeight(lightingPosition.xz);
        // The depth-tested sea can intercept drops even in a wave trough.
        clearance=roof>Precipitation.x ? lightingPosition.y-roof : head.y-(Precipitation.x-1.5);
    } else {
        clearance=head.y-GroundHeight(head.xz);
    }
    o.strength=(snow?Weather.y:Weather.x)*smoothstep(0,.6,clearance)*opacity;
    if (o.strength<=0) return o;

    float3 upstream=float3(-velocity.x,speed,-velocity.y);
    float3 trail=snow ? upstream*.025 : normalize(upstream)*(.42*(.75+.5*seed));
    float4 tail=mul(float4(head+trail,1),Camera);
    float2 delta=(tail.xy/tail.w-clipPos.xy/clipPos.w)*Screen.xy*.5;
    float span=length(delta);
    float2 along=span>.001 ? delta/span : float2(0,1);
    float2 across=float2(along.y,-along.x);
    float2 offset=(q.x-.5)*across*(snow?2.4:.75);
    // Limit projected streak length as drops approach the lens.
    o.pos=snow ? clipPos : lerp(clipPos,tail,q.y*min(1,.05*Screen.y/max(span,.001)));
    if(snow)offset+=(q.y-.5)*along*(2.4+min(5.0,span));
    o.pos.xy+=offset*2*o.pos.w/Screen.xy;
    o.kind=snow?1:0;
    if (!snow) {
        [unroll]for(int i=0;i<3;i++){
            float3 d=lightingPosition-Glints[i].xyz;
            o.glint+=exp(-dot(d,d)/max(.001,Glints[i].w*Glints[i].w));
        }
    }
    return o;
}
float4 WeatherPS(Particle p):SV_Target {
    float depth=SurfaceDepth(p.pos.xy);
    clip(depth-p.pos.z);
    float edge=length(2*p.uv-1);
    float3 color=lerp(float3(.11,.18,.29),float3(.68,.76,.93),saturate(p.glint)*(1-.9*Weather.w));
    float a;
    if(p.kind==0) a=.24*(1-.85*p.uv.y);
    else if(p.kind==1){a=.72*saturate(1-edge);color=float3(.78,.86,.96);}
    else a=.18;
    a*=p.strength;
    return float4(color*a,a);
}

struct SteamVertex {
    float4 pos:SV_Position;
    nointerpolation uint emitter:TEXCOORD0;
};

static const float ExhaustLifetime = 3.2;
float2 SteamDrift(SteamEmitter source) {
    return source.Flow.xy + (SteamSunRadiance.w>.5 ? ApparentWind()*ExhaustLifetime : Precipitation.yz*.6);
}
float3x3 ExhaustBasis(float2 drift, float height) {
    float3 downwind=normalize(float3(drift.x,height,drift.y));
    float3 across=normalize(float3(-drift.y,0,drift.x));
    return float3x3(downwind,across,cross(across,downwind));
}

struct SteamVolume {
    float3x3 basis;
    float3 lower, upper, settled;
    float2 drift;
    float extent;
};
SteamVolume SteamBounds(SteamEmitter source) {
    SteamVolume v;
    v.drift = SteamDrift(source);
    float radius = max(source.Profile.x, source.Profile.y) + source.Flow.z;
    if (SteamSunRadiance.w>.5) {
        // A tight volume aligned with the exhaust axis serves both the screen
        // quad and the raymarch. Allow for the rising bend and the funnel heave.
        v.basis=ExhaustBasis(v.drift,source.PositionHeight.w);
        v.extent=length(float3(v.drift,source.PositionHeight.w));
        v.settled=mul(v.basis,HullSpace(source.PositionHeight.xyz)-source.PositionHeight.xyz);
        v.lower=float3(0,-radius,-radius)+min(0,v.settled);
        v.upper=float3(v.extent,radius,.5*source.PositionHeight.w+radius)+max(0,v.settled);
    } else {
        v.basis=float3x3(1,0,0,0,1,0,0,0,1);
        v.extent=1;
        v.settled=0;
        v.lower=float3(min(v.drift.x,0)-radius,0,min(v.drift.y,0)-radius);
        v.upper=float3(max(v.drift.x,0)+radius,source.PositionHeight.w,max(v.drift.y,0)+radius);
    }
    return v;
}

SteamVertex SteamVS(uint vertex:SV_VertexID,uint id:SV_InstanceID) {
    SteamEmitter source=Steam[id];
    SteamVolume volume=SteamBounds(source);
    float2 minimum = 1, maximum = -1;
    // The projected bounds keep the ray integration off the rest of the target.
    [unroll] for (uint corner = 0; corner < 8; ++corner) {
        float3 cornerBits = float3(corner & 1, (corner >> 1) & 1, (corner >> 2) & 1);
        float3 local=lerp(volume.lower,volume.upper,cornerBits);
        float3 world=source.PositionHeight.xyz+mul(local,volume.basis);
        float4 clipPos = mul(float4(world,1),Camera);
        float2 ndc = clipPos.xy / max(clipPos.w, .0001);
        minimum = min(minimum, ndc);
        maximum = max(maximum, ndc);
    }
    float2 quad = float2(vertex == 1 || vertex == 2 || vertex == 4, vertex >= 2 && vertex <= 4);
    SteamVertex o;
    o.pos = float4(clamp(lerp(minimum, maximum, quad), -1, 1), 0, 1);
    o.emitter = id;
    return o;
}

float SteamHash(float3 p) {
    p = frac(p * .1031);
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

float SteamNoise(float3 p) {
    float3 cell = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    float4 lower = float4(SteamHash(cell), SteamHash(cell + float3(1, 0, 0)),
                          SteamHash(cell + float3(0, 1, 0)), SteamHash(cell + float3(1, 1, 0)));
    cell.z++;
    float4 upper = float4(SteamHash(cell), SteamHash(cell + float3(1, 0, 0)),
                          SteamHash(cell + float3(0, 1, 0)), SteamHash(cell + float3(1, 1, 0)));
    float4 z = lerp(lower, upper, f.z);
    float2 x = lerp(z.xz, z.yw, f.x);
    return lerp(x.x, x.y, f.y);
}

float CruiseSteamDensity(SteamEmitter source, float3 local, float3 settled, float extent, float seed) {
    // In this frame x is distance along the exhaust axis; y and z span a puff.
    // Recently emitted smoke follows the funnel. Older puffs mix into the moving air.
    local -= settled*smoothstep(0,.55,local.x/extent);
    float age=local.x/extent;
    if (age<=0 || age>=1) return 0;
    float height=source.PositionHeight.w;
    local.z-=height*((1-exp(-4*age))/(1-exp(-4.0))-age);

    float born=Scene.y-age*ExhaustLifetime;
    float pulse=.5+.5*sin(5.7*born+seed+.78*sin(2.1*born+seed));
    float2 meander=sin(born*float2(2.8,3.6)+float2(seed,seed+1.8));
    float2 crossSection=local.yz-meander*(source.Flow.z*smoothstep(0,.55,age));
    float radius=lerp(source.Profile.x,source.Profile.y,age)*lerp(.78,1,pulse);
    float core=saturate(1-dot(crossSection,crossSection)/(radius*radius));
    if (core<=0) return 0;
    // Texture and emission pulses share a birth time, so features travel aft
    // together and remain recognisable across successive frames.
    float3 field=float3(crossSection*(1.6/radius),1.8*born+seed);
    float eddies=.68*SteamNoise(field)+.32*SteamNoise(field*2.07+float3(7,3,11));
    float opacity=lerp(.24,1,pulse)*lerp(.24,1,smoothstep(.27,.75,eddies));
    // As the cross section expands the same exhaust mixes into more air.
    // This also keeps overlapping plumes from forming a bright cap downwind.
    float expansion=lerp(source.Profile.x,source.Profile.y,age)/source.Profile.x;
    float dilution=smoothstep(0,.018,age)*(1-smoothstep(.53,1,age))/expansion;
    return source.Profile.z*dilution*core*core*opacity;
}

float SteamDensity(SteamEmitter source, float3 world, float2 drift) {
    float3 local = world - source.PositionHeight.xyz;
    float h = saturate(local.y / source.PositionHeight.w);
    float time = Scene.y;
    float seed = dot(source.PositionHeight.xz, float2(1.82, .71));
    float2 twist = sin(h * float2(7.7, 5.9) + time * float2(-1.4, -1.12) + float2(seed, seed + 1.9));
    float2 plume = local.xz - drift * (h * (2 - h)) - twist * (source.Flow.z * h);
    float radius = lerp(source.Profile.x, source.Profile.y, h);
    float core = saturate(1 - dot(plume, plume) / (radius * radius));
    float density = 0;
    [branch] if (core > 0) {
        // Noise advects through the plume in world space as the steam rises and dilutes.
        float3 field = float3(plume.x * 7.3, local.y * 4.4, plume.y * 7.3) + seed;
        field.y -= time * .86;
        float noise = .68 * SteamNoise(field) + .32 * SteamNoise(field * 2.31 + float3(7, 3, 11));
        float strands = lerp(.13, 1, smoothstep(.27, .77, noise));
        float dilution = smoothstep(0, .07, h) * (1 - smoothstep(.59, 1, h));
        density = source.Profile.z * dilution * core * core * strands;
    }
    return density;
}

float4 SteamPS(SteamVertex i):SV_Target {
    SteamEmitter source = Steam[i.emitter];
    float3 eyeRay = CameraRay(i.pos.xy / Screen.xy);
    float nearDistance = RayBasis[2].w;
    float rayLength = length(eyeRay);
    float3 origin = RayBasis[3].xyz + eyeRay * nearDistance;
    float3 ray = eyeRay / rayLength;
    SteamVolume volume=SteamBounds(source);
    float3 densityOrigin=mul(volume.basis,origin-source.PositionHeight.xyz);
    float3 densityRay=mul(volume.basis,ray);
    bool cruise=SteamSunRadiance.w>.5;
    float3 inverseRay = (2 * step(0, densityRay) - 1) / max(abs(densityRay), .00001);
    float3 a = (volume.lower - densityOrigin) * inverseRay, b = (volume.upper - densityOrigin) * inverseRay;
    float3 first = min(a, b), last = max(a, b);
    float start = max(0, max(first.x, max(first.y, first.z)));
    float end = min(last.x, min(last.y, last.z));
    [branch] if (end <= start) return 0;

    float depth = SurfaceDepth(i.pos.xy);
    // DXR depth is device Z. Clip the ray segment at the first surface
    // before sampling density so thin roofs and rails occlude the whole volume behind them.
    [branch] if (depth < 1) {
        end = min(end, (ViewDistance(depth) - nearDistance) * rayLength - .008);
    }
    [branch] if (end <= start) return 0;

    const int sampleCount = 16;
    float stepLength = (end - start) / sampleCount;
    float3 samplePosition = origin + ray * (start + .5 * stepLength);
    float3 densityPosition=densityOrigin+densityRay*(start+.5*stepLength);
    float moisture = max(Weather.x, max(Weather.y, Weather.z));
    float strength = 1 + source.Profile.w * moisture;
    // Single scattering uses both celestial sources and one nearby practical light per emitter.
    const float g = .38;
    float2 angle = 1 + g*g - 2*g*float2(dot(ray, SteamSunDirection.xyz), dot(ray, SteamMoonDirection.xyz));
    float2 phase = ((1 - g*g) / 12.56637) * rsqrt(angle * angle * angle);
    float3 sky = SteamAmbient.rgb * lerp(.48, 1, source.Flow.w)
               + (SteamSunRadiance.rgb * phase.x + SteamMoonRadiance.rgb * phase.y) * source.Flow.w
               + float3(.070, .086, .12) * Scene.z;
    float3 scattering = 0;
    float transmission = 1;
    [loop] for (int stepIndex = 0; stepIndex < sampleCount; ++stepIndex) {
        float density;
        [branch] if (cruise)
            density=CruiseSteamDensity(source,densityPosition,volume.settled,volume.extent,5.31*i.emitter);
        else
            density=SteamDensity(source,samplePosition,volume.drift);
        [branch] if (density > .0001) {
            float3 toLight = source.LightPosition.xyz - samplePosition;
            float3 light = sky + source.LightRadiance.rgb / (.24 + 3 * dot(toLight, toLight));
            float segmentTransmission = exp(-density * strength * stepLength);
            scattering += transmission * (1 - segmentTransmission) * light;
            transmission *= segmentTransmission;
        }
        samplePosition += ray * stepLength;
        densityPosition += densityRay*stepLength;
    }
    return float4(scattering, 1 - transmission);
}
