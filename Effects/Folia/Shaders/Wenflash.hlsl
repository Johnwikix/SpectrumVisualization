// Zilux2 Wenflash: wenflashLetterbox.ts and the screen-space print chain in
// temperaOverlapPrint.ts / sonnetLensFilter.ts / sonnetPrintFilters.ts.
// Premultiplied ink blends over the sRGB backdrop before Stage.CopyPS.
// NativeLyric.yzw stores RGB shift, contrast and vignette. NativeComposition
// stores matte angle, normalized matte thickness, lens distortion and grain.

float2 WenflashCssSize() {
    return max(Screen.zw / max(Options.z, .01), 1);
}

float4 WenflashLetterbox(float2 uv, out float2 inkUv, out float visibleInk) {
    inkUv = uv + Jitter.xy / Screen.xy;
    visibleInk = 0;
    if (any(uv < 0) || any(uv > 1)) return 0;
    visibleInk = 1;
    // The source Pixi filter reads a UNorm render texture. Constrain additive
    // glow overlap before it enters the premultiplied matte or page composite.
    float4 ink = saturate(LayerTexture.SampleLevel(LinearClamp, inkUv, 0));
    if (NativeComposition.y <= 0) return ink;

    float2 css = WenflashCssSize();
    float angle = NativeComposition.x;
    float edge = css.y * .5 - abs(dot((uv - .5) * css, float2(-sin(angle), cos(angle))));
    float thickness = css.y * NativeComposition.y;
    float coverage = smoothstep(0, max(min(3, thickness), .001), thickness - edge);
    float3 matteInk = max(0, ink.a - ink.rgb);
    // A light matte lays opposite ink over the black paper. The output pass flips both.
    if (PostProcess.y > .5)
        matteInk += 1 - ink.a;
    ink.rgb = lerp(ink.rgb, matteInk, coverage);
    ink.a += coverage * (1 - ink.a);
    visibleInk *= 1 - coverage;
    return ink;
}

float4 WenflashPrintSample(float2 uv, float2 fragment, out float2 inkUv, out float visibleInk) {
    float aspect = Screen.z / max(Screen.w, 1);
    float2 centered = (uv - .5) * float2(aspect, 1);
    float radiusSquared = dot(centered, centered);
    float curvature = NativeComposition.z * .32;
    float radialScale = 1 - curvature * radiusSquared + curvature * .16 * radiusSquared * radiusSquared;
    float2 lens = centered * radialScale / float2(aspect, 1) + .5;
    float4 print = WenflashLetterbox(lens, inkUv, visibleInk);

    // Pixi NoiseFilter adds noise in straight color before returning to premultiplied alpha.
    if (NativeComposition.w > 0) {
        float2 coords = float2(fragment.x, Screen.y - fragment.y) * PostProcess.x;
        float noise = frac(sin(dot(coords, float2(12.9898, 78.233))) * 43758.5453) - .5;
        print.rgb += noise * NativeComposition.w * .35 * print.a;
    }
    if (NativeLyric.z > 0)
        print.rgb = (print.rgb - .5 * print.a) * (1 + NativeLyric.z * .5) + .5 * print.a;
    return print;
}

float4 WenflashPrint(float2 uv, float2 fragment, out float2 inkUv, out float visibleInk) {
    float4 ink = WenflashPrintSample(uv, fragment, inkUv, visibleInk);
    if (NativeLyric.y > 0 && PostProcess.y < .5) {
        float2 shift = float2(.9063, .4226) * NativeLyric.y * 3 / WenflashCssSize();
        float2 shiftedUv;
        float shiftedVisibility;
        float4 red = WenflashPrintSample(uv + shift, fragment + shift * Screen.xy, shiftedUv, shiftedVisibility);
        float4 blue = WenflashPrintSample(uv - shift, fragment - shift * Screen.xy, shiftedUv, shiftedVisibility);
        ink.a = max(ink.a, max(red.a, blue.a));
        ink.rgb = max(ink.rgb * (.84 - saturate(NativeLyric.y) * .18), float3(red.r, ink.g, blue.b));
    }
    if (NativeLyric.w > 0) {
        float2 centered = (uv - .5) * float2(Screen.z / max(Screen.w, 1), 1);
        float vignette = saturate(smoothstep(.52, 1.08, length(centered)) * NativeLyric.w * .6);
        ink = lerp(ink, float4(0, 0, 0, 1), vignette);
        visibleInk *= 1 - vignette;
    }
    return ink;
}

float4 WenflashPrintPS(float4 p : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    uv -= Jitter.xy / Screen.xy;
    float2 inkUv;
    float visibleInk;
    float4 print = WenflashPrint(uv, p.xy, inkUv, visibleInk);
    if (FoliaHdr()) {
        print.rgb *= min(1, print.a / max(.0001, PeakChannel(print.rgb)));
        [branch] if (HdrLighting.z > .5 && visibleInk > 0 && print.a > 0) {
            // Table 1 binds the glyph coverage in the auxiliary texture slot.
            float2 mask = BackgroundHistoryTexture.SampleLevel(LinearClamp, inkUv, 0).rg;
            float flash = saturate(mask.g / max(.0001, mask.r));
            float fraction = LyricPaperWhiteWeight(mask.r * visibleInk);
            if (PostProcess.y > .5) {
                flash *= saturate(1 - 2 * PostProcess.z);
                fraction *= smoothstep(0, .12, flash);
            }
            [branch] if (fraction > 0)
                print.rgb = ToSrgb(LiftFoliaLight(ToLinear(max(print.rgb / print.a, 0)), fraction, 1 + .5 * flash)) * print.a;
        }
    }
    return print;
}
