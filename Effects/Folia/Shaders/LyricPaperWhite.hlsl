// Lift display luminance by a scalar without changing the RGB proportions.
float3 LiftFoliaLight(float3 ink, float fraction, float whiteMultiple) {
    float inkPeak = PeakChannel(ink);
    if (inkPeak <= .0001 || fraction <= 0) return ink;

    float3 tint = ink / inkPeak;
    float3 displayTint = ToRec2020(tint);
    float displayPeak = PeakChannel(displayTint);
    float luminance = dot(displayTint, float3(.2627, .6780, .0593));
    float headroom = max(0, HdrLighting.y - 1);
    float available = min(HdrLighting.y / displayPeak, 1 + headroom / displayPeak);
    float desired = min(whiteMultiple / luminance, available);
    float scale = inkPeak;
    if (inkPeak > 1) {
        float t = saturate((inkPeak - 1) / HdrHighlightSceneRange);
        scale = min(available, 1 + headroom * t * (2 - t) / displayPeak);
    }
    if (scale >= desired) return ink;
    scale = lerp(scale, desired, fraction);
    if (scale > 1) {
        // Invert the shared HDR shoulder so the display scales all channels together.
        float highlight = saturate((scale - 1) * displayPeak / max(headroom, .0001));
        scale = 1 + HdrHighlightSceneRange * (1 - sqrt(1 - highlight));
    }
    return tint * scale;
}

float3 LiftLyricInk(float3 ink, float fraction) {
    return PeakChannel(ink) > 1 ? ink : LiftFoliaLight(ink, fraction, 1);
}

float LyricPaperWhiteWeight(float coverage) { return smoothstep(.55, .95, coverage); }

float LumierePaperWhiteCoverage(float strength) { return strength > 0 ? lerp(.48, .78, saturate(strength)) : 0; }

float2 TemperaLensUv(float2 uv, out float2 centered) {
    float aspect = Screen.x / Screen.y;
    centered = (uv - Jitter.xy / Screen.xy - .5) * float2(aspect, 1);
    float radius = dot(centered, centered), curvature = SceneTuning.x * .32;
    float radial = 1 - curvature * radius + curvature * .16 * radius * radius;
    return centered * radial / float2(aspect, 1) + .5;
}

float2 SonnetLensUv(float2 uv, out float2 centered) {
    float2 stableUv = uv - Jitter.xy / Screen.xy;
    centered = (stableUv - .5) * float2(Screen.x / Screen.y, 1);
    float2 sampleUv = uv;
    if (SonnetOptions.x > .5) {
        float radius = dot(centered, centered);
        float radial = 1 - .3 * .32 * radius + .3 * .32 * .16 * radius * radius;
        sampleUv = .5 + centered * radial / float2(Screen.x / Screen.y, 1) + Jitter.xy / Screen.xy;
    }
    float strip = floor((uv.y * Screen.y - Jitter.y) / 12);
    float noise = Hash(float2(strip, floor(PostProcess.w * 24)));
    sampleUv.x += (noise - .5) * PostProcess.y * .075 * step(.64, noise);
    return sampleUv;
}
