// Folia Tempera's default lens -> noise -> vignette chain, composed before linear output conversion.
float4 SampleScene(float2 uv) {
    if(any(uv<0)||any(uv>1))return 0;
    return LayerTexture.SampleLevel(LinearClamp,uv+Jitter.xy/Screen.xy,0);
}
float4 PS(float4 p:SV_Position,float2 uv:TEXCOORD0):SV_Target {
    // Evaluate the lens in scene coordinates, then sample its already jittered source.
    p.xy-=Jitter.xy;
    float2 centered;
    float2 lens=TemperaLensUv(uv,centered);
    float4 c=SampleScene(lens);
    float2 shift=float2(TemperaTuning.z*.0035,0);
    c.r=SampleScene(lens+shift).r;
    c.b=SampleScene(lens-shift).b;
    float3 transmittedLight=0;
    if(FoliaHdr() && PeakChannel(c.rgb)>1) {
        // The scratch texture already includes foreground occlusion and lens distortion.
        // Isolate light that arrived above paper white before changing contrast or grain.
        float3 diffuse=FoliaDiffuse(c.rgb);
        transmittedLight=ToLinear(c.rgb)-ToLinear(diffuse);
        c.rgb=diffuse;
    }
    c.rgb=(c.rgb-.5*c.a)*(1+TemperaTuning.y*.7)+.5*c.a;
    float2 noiseCoordinate=float2(p.x,Screen.y-p.y)*PostProcess.x;
    float noise=frac(sin(dot(noiseCoordinate,float2(12.9898,78.233)))*43758.5453)-.5;
    c.rgb+=noise*TemperaTuning.x*.35*c.a;
    float vignette=saturate(smoothstep(.52,1.08,length(centered))*TemperaTuning.w*.6);
    c=lerp(c,float4(0,0,0,1),vignette);
    float3 color=c.rgb+Palette[0].rgb*(1-c.a);
    // Film contrast and grain must not turn the print's white paper into a light source.
    if(FoliaHdr()) {
        color=FoliaDiffuse(color);
        if(PeakChannel(transmittedLight)>0)
            color=ToSrgb(ToLinear(max(0,color))+transmittedLight*(1-vignette));
    }
    return float4(color,1);
}
