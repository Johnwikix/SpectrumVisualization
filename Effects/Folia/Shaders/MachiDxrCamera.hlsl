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
    float4 CruiseNeonColorShift; // Bass, mid, treble and landmark color envelopes.
    float HeadlightIntensity;
    float2 ShadingSize;
    float KowloonWindowLoudness;
    float4 OceanParams; // Haze, sea strength, ship speed (zero on land), continuous wave time.
    float4 CruiseEndSpectrum; // Four ordered peak heights for the bow and stern.
    float4 Spectrum[5]; // Nineteen column heights followed by the display activity.
    float4 MoonDirection;
    float3 MoonRadiance;
    float SteadyBoardDiffuseLimit;
    uint ShadowLight; // 0 = combined lighting, 1 = sun, 2 = moon
    uint DirectionalNrd;
    uint RestirMode; // 0 = classic path tracing, 1 = seed reservoirs, 2 = reuse history
    uint LightSampleCount; // Samples per frame in the tail of PrimaryHits, zero when unused.
    float2 PreviousRayJitter;
}

// MachiDxrBackend.TraceGuides also controls which UAVs are allocated and transitioned.
static const uint NrdGuides = 0, RawMotionGuides = 2, RayReconstructionGuides = 3, NrdSuperResolutionGuides = 4;

float3 WorldEyeRay(uint2 pixel)
{
    float2 ndc = (float2(pixel) + .5 + SizeJitter.zw) / SizeJitter.xy * float2(2, -2) + float2(-1, 1);
    return mul(float3(ndc, 1), (float3x3)RayBasis);
}
